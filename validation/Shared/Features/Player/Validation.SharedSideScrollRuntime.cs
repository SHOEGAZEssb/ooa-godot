
namespace Oracles;

public sealed partial class ValidationRoot
{
    private static void CheckSharedSideScrollRuntime(FrontendValidationRoot root, bool batched)
    {
        var rooms = root._gameplaySession!.Rooms;
        var entities = root._gameplaySession!.Entities;
        var player = root._scene.Player;
        var inventory = player.Inventory;
        var memory = rooms.RuntimeState;
        var game = rooms.SaveData.Game;
        var initialRandom = entities.Random.CaptureState();
        OracleRandomState seed = default;
        var app = new ApplicationValidationFixture(root);
        int originalGroup = rooms.ActiveGroup, originalRoom = rooms.CurrentRoom.Id;
        var transitions = root._gameplaySession.Transitions;
        var disabled = transitions.ScreenTransitionsDisabledSource;
        BraceletRom native = null!;
        string context = "";
        int updates = 0;
        bool compareAirPresentation = false, comparePlanarRegisters = false, compareDryCollisionRegisters = false;
        void Load(int group, int room)
        {
            if (game == OracleGame.Ages) root.LoadDebugRoom(group, room);
            else root._seasonsGameplay!.DebugTravel(group, room);
            entities.Clear();
        }
        void Prepare(string scenario, bool ladder = false, bool water = false, bool comparePlanar = false, bool ice = false)
        {
            Load(game == OracleGame.Ages ? 7 : 6, game == OracleGame.Ages ? 0x07 : 0x01);
            var room = rooms.CurrentRoom;
            FailIf(!player.World.SideScrolling || room.Width != 240 || room.Height != 176 ||
                room.AssetRoot != rooms.AssetRoot || game == OracleGame.Seasons && rooms.CurrentDungeonIndex != 0,
                $"{game}: native side-view group aliases must bind large geometry and dungeon metadata through the live room owner.");
            inventory.EquipA(0); inventory.EquipB(0); inventory.SetScriptedActiveRing(0xff);
            for (int y = 0; y < room.HeightInTiles; y++)
            for (int x = 0; x < room.WidthInTiles; x++)
                room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8),
                    (byte)(water ? 0x1b : ladder && x == 5 ? 0x16 : y == 6 ? ice ? (game == OracleGame.Ages ? 0x20 : 0x22) : 0x26 : 0),
                    (byte)(!water && !ladder && y == 6 ? 15 : 0), 0);
            player.WarpTo(new(88.25f, ladder ? 72.5f : 89.5f)); player.Face(Vector2I.Down);
            native = new BraceletRom(room, player.PrecisePosition, 2, 0xff, game: game);
            native.LoadSave(rooms.SaveData); native.InitializeWalkingAnimation();
            native[0xd009] = unchecked((byte)player.SideScrollAngle);
            seed = entities.Random.CaptureState(); native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
            native[0xcc2d] = (byte)rooms.ActiveGroup; native[0xcc2e] = 1;
            native[0xcd00] = 1; native[0xcc91] = 1;
            native[0xcd0c] = (byte)(room.Width - 6); native[0xcd0d] = (byte)(room.Height - 7);
            context = $"{game}: side-view {scenario}, batch={batched}"; updates = 0;
            comparePlanarRegisters = comparePlanar;
            compareDryCollisionRegisters = comparePlanar && !water;
            if (comparePlanar && !water)
            {
                // Both handlers receive the same established physical bytes;
                // dry side-view movement must retain c3 and source state00's
                // collision geometry rather than republish guessed defaults.
                player.InitializeNativeLinkCollisionProperties();
                player.PublishNativeLinkVisibility(0xc3);
                native[0xd01a] = 0xc3;
                native[0xd024] = 0x80;
            }
        }
        void Step(int count, Vector2 movement, bool jump = false, bool burst = false)
        {
            int keys = movement == Vector2.Up ? 0x40 : movement == Vector2.Right ? 0x10 :
                movement == Vector2.Down ? 0x80 : movement == Vector2.Left ? 0x20 : 0;
            app.Step(count, movement, held: burst ? ["attack"] : jump ? ["item"] : [],
                pressed: burst ? ["attack"] : jump ? ["item"] : [],
                batched: batched, afterUpdate: () =>
                {
                    int priorSwimmingState = native[0xcc5d] & 15;
                    native.UpdateLinkItems(entities.FrameCounter, keys | (burst ? 1 : jump ? 2 : 0), interactions: true);
                    if (priorSwimmingState == 0 && (native[0xcc5d] & 15) == 2 ||
                        comparePlanarRegisters && native[0xd004] == 1 && player.NativeDispatchState == 1)
                        FailIf(!player.NativeLinkVisibilityPublished || memory.ReadWramByte(0xd01a) != native[0xd01a],
                            context + ": side-view dry, airborne and swimming visits must retain or publish the actual visibility byte.");
                    if (compareDryCollisionRegisters && native[0xd004] == 1 && player.NativeDispatchState == 1 ||
                        priorSwimmingState == 2 && native[0xd004] == 1 && player.NativeDispatchState == 1 &&
                        (native[0xcc5d] & 15) == 2)
                        FailIf(!player.NativeLinkCollisionTypePublished || memory.ReadWramByte(0xd024) != native[0xd024],
                            context + ": side-view normal movement must retain or publish the actual native collision byte.");
                    if (native[0xd004] == 1 && player.NativeDispatchState == 1 &&
                        (native[0xcc5d] & 15) == 2 && !player.SideScrollAirborne &&
                        !(game == OracleGame.Ages && inventory.HasTreasure(TreasureId.MermaidSuit)))
                    {
                        var swimmingSlot = TasObjectSlots.Capture(root._gameplaySession!, player, true).Slots["special"][0];
                        FailIf(swimmingSlot.fields["var35"] is not int stroke || stroke != native[0xd035] ||
                            memory.ReadWramByte(0xd035) != native[0xd035],
                            context + ": side-view flipper stroke handler must match the native byte.");
                        foreach (var (field, offset) in new[] { ("speed_tmp", 0x11), ("var12", 0x12), ("var13", 0x13) })
                            FailIf(swimmingSlot.fields[field] is not int observed || observed != native[0xd000 + offset],
                                context + $": native side-view swim convergence {field} differs.");
                        if (player.NativeSwimmingCounter2 is int bubbleCounter)
                            FailIf(swimmingSlot.fields["counter2"] is not int timer2 ||
                                timer2 != bubbleCounter || timer2 != native[0xd007],
                                context + ": actual side-view bubble scheduling counter differs.");
                        if (player.SideScrollSwimBurstState != 0)
                            FailIf(swimmingSlot.fields["counter1"] is not int timer || timer != native[0xd006],
                                context + ": side-view active flipper stroke countdown must match the native byte.");
                    }
                    if (player.NativeSideScrollTarget is { } sideTarget)
                    {
                        var physical = TasObjectSlots.Capture(root._gameplaySession!, player, true).Slots["special"][0];
                        FailIf(physical.fields["speed_tmp"] is not int target || target != native[0xd011] ||
                            physical.fields["var36"] is not int mode || mode != native[0xd036],
                            context + $": actual side-view target/mode {sideTarget.TargetSpeed}/{native[0xd011]}, {sideTarget.TerrainMode}/{native[0xd036]} differ.");
                        if (player.NativeSideScrollGroundConvergence is { } phase)
                            FailIf(physical.fields["var12"] is not int timer || timer != native[0xd012] ||
                                physical.fields["var13"] is not int interval || interval != native[0xd013],
                                context + $": icy side-view convergence {phase.Phase}/{native[0xd012]}, {phase.Interval}/{native[0xd013]} differs.");
                    }
                    if (native[0xcd00] != 0) native.AdvanceScreenBoundary();
                    updates++;
                    if (compareAirPresentation)
                    {
                        foreach (int address in new[] { 0xd020, 0xd021, 0xd022, 0xd023, 0xd030, 0xd031 })
                            FailIf(memory.ReadWramByte(address) != native[address],
                                $"{context}: update {updates}: live air animation ${address:x4} differs from the ROM.");
                        var body = player.NativeLinkBodyFrame;
                        FailIf(!TextureHasOpaquePixel(body.Texture),
                            $"{context}: update {updates}: live air graphics must remain renderable across native stream boundaries.");
                    }
                    FailIf(player.PrecisePosition != new Vector2(native.Word(0xd00c) / 256f, native.Word(0xd00a) / 256f) ||
                        player.SideScrollAirborne != (native[0xcc5c] != 0) ||
                        player.SideScrollSwimmingState != (native[0xcc5d] & 15) ||
                        player.SideScrollSpeedZ != (short)native.Word(0xd014) ||
                        memory.ReadField("wActiveTileIndex") != native[0xcc9a] ||
                        memory.ReadField("wActiveTileType") != native[0xcc9c] ||
                        memory.ReadField("wLastActiveTileType") != native[0xcc9d],
                        context + $": update {updates}: native XY/air/retained tile publication differs; " +
                        $"runtime={player.PrecisePosition}/{player.SideScrollAirborne}/${(ushort)player.SideScrollSpeedZ:x4}, " +
                        $"native={native.Word(0xd00c):x4},{native.Word(0xd00a):x4}/{native[0xcc5c]}/${native.Word(0xd014):x4}.");
                    if (native[0xd004] == 1 && player.NativeDispatchState == 1 && player.SideScrollAirborne)
                        FailIf(player.NativeDispatchSpeedZ(1) != unchecked((short)native.Word(0xd014)),
                            $"{context}: update {updates}: live native side-view airborne speedZ differs.");
                    if (comparePlanarRegisters && native[0xd004] == 1 && player.NativeDispatchState == 1)
                        FailIf(player.NativeDispatchAngle(1) != native[0xd009] || player.NativeDispatchSpeed(1) != native[0xd010],
                            $"{context}: update {updates}: angle/speed {player.NativeDispatchAngle(1)}/{native[0xd009]}, " +
                            $"{player.NativeDispatchSpeed(1)}/{native[0xd010]}.");
                    if (comparePlanarRegisters && native[0xd004] == 1 && player.NativeDispatchState == 1)
                        FailIf(!player.NativeWallProbePublished || memory.ReadWramByte(0xd033) != native[0xd033],
                            $"{context}: update {updates}: actual wall register ${memory.ReadWramByte(0xd033):x2}/${native[0xd033]:x2}.");
                    var rng = entities.Random.CaptureState();
                    FailIf(rng.Rng1 != native[0xff94] || rng.Rng2 != native[0xff95] || rng.Calls != seed.Calls + native.RandomCalls,
                        context + $": update {updates}: shared swimming/effect RNG differs.");
                });
        }
        try
        {
            transitions.ScreenTransitionsDisabledSource = static () => true;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                Prepare($"walk/jump repeat={repeat}", comparePlanar: true);
                Step(5, Vector2.Right); Step(3, Vector2.Left);
                inventory.GiveTreasure(TreasureId.Feather, 1); inventory.EquipB(TreasureId.Feather);
                native.LoadSave(rooms.SaveData);
                Step(1, Vector2.Right, jump: true); Step(40, Vector2.Zero);
                FailIf(player.SideScrollAirborne, context + ": a completed jump must return to the shared floor before repeating.");
                Prepare($"ice repeat={repeat}", comparePlanar: true, ice: true);
                Step(8, Vector2.Right);
                FailIf(player.NativeSideScrollTarget is not { } iceTarget || iceTarget.TerrainMode != 0x88 || native[0xd036] != 0x88,
                    context + ": real ice handler must publish its raw $88 mode.");
                Step(8, Vector2.Zero); Step(8, Vector2.Left);
                Prepare($"ladder repeat={repeat}", ladder: true, comparePlanar: true);
                Step(8, Vector2.Up); Step(12, Vector2.Down); Step(2, Vector2.Zero);
                FailIf(!player.SideScrollClimbing, context + ": the native ladder must use the shared climbing path.");
                byte published = memory.ReadField("wActiveTileType");
                rooms.CurrentRoom.SetPositionTileAndCollision(player.PrecisePosition, 0, 0, 0);
                FailIf((byte)player.World.SideScrollActiveTiles.ActiveType != published,
                    context + ": later tile writes must not recompute the Link pass's retained active type.");
                Prepare($"swimming repeat={repeat}", water: true, comparePlanar: true);
                inventory.GiveTreasure(TreasureId.Flippers, 1); native.LoadSave(rooms.SaveData);
                Step(2, Vector2.Zero); Step(4, Vector2.Right); Step(1, Vector2.Right, burst: true);
                Step(12, Vector2.Zero); Step(8, Vector2.Up);
                FailIf(player.SideScrollSwimmingState != 2 || player.NativeSwimmingCounter2 != native[0xd007],
                    context + ": Flippers must enter the shared side-view swimming path and publish the live bubble timer.");
            }
            foreach (bool ladder in new[] { false, true })
            {
                Prepare($"bottom boundary ladder={ladder}");
                var room = rooms.CurrentRoom;
                for (int y = 0; y < room.HeightInTiles; y++)
                for (int x = 0; x < room.WidthInTiles; x++)
                    room.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), 0, 0, 0);
                player.WarpTo(new(88.25f, 160.25f));
                native.CopyRoom(room); native.Word(0xd00a, 0xa040); native.Word(0xd00c, 0x5840);
                // isolate this producer: mode $00 retains the request for the
                // already separately proven object-tail transition consumer.
                memory.SetField("wScrollMode", 0); native[0xcd00] = 0;
                Step(1, Vector2.Zero);
                if (ladder)
                {
                    room.SetPositionTileAndCollision(new(88, 168), 0x16, 0, 0);
                    native.CopyRoom(room);
                }
                Step(14, Vector2.Zero);
                int expected = game == OracleGame.Seasons && ladder ? 0x82 : 0;
                FailIf(memory.ReadField("wScreenTransitionDirection") != expected || native[0xcd02] != expected,
                    context + ": only Seasons' exact LADDER type publishes the native downward forced request.");
            }
            Prepare("long fall presentation");
            var empty = rooms.CurrentRoom;
            for (int y = 0; y < empty.HeightInTiles; y++)
            for (int x = 0; x < empty.WidthInTiles; x++)
                empty.SetPositionTileAndCollision(new(x * 16 + 8, y * 16 + 8), 0, 0, 0);
            player.WarpTo(new(88.25f, 16.5f));
            native.CopyRoom(empty); native.Word(0xd00a, 0x1080); native.Word(0xd00c, 0x5840);
            // isolate Link's source fall and presentation from the room exit consumer.
            memory.SetField("wScrollMode", 0); native[0xcd00] = 0;
            compareAirPresentation = true;
            Step(151, Vector2.Zero);
            if (game == OracleGame.Seasons)
                FailIf(!player.SideScrollAirborne || memory.ReadWramByte(0xd030) != 0x18 ||
                    (memory.ReadWramByte(0xd022) | memory.ReadWramByte(0xd023) << 8) != 0x5ce5 ||
                    memory.ReadWramByte(0xd031) != 0xe4 || player.CapeGliding,
                    "Seasons' 151st unsupported-bottom fall visit must reach cursor $5ce5/graphics $e4 while retaining JUMP mode $18 and ordinary gravity.");
            Step(64, Vector2.Zero);
            player.WarpTo(new(88, 89));
            FailIf(player.SideScrollAirborne || player.CapeGliding || memory.ReadWramByte(0xd030) != 0x10,
                "Cancelling the long fall must restore ordinary grounded Link animation.");
            compareAirPresentation = false;
            CheckSharedSideScrollDrowning(root, batched);
        }
        finally
        {
            transitions.ScreenTransitionsDisabledSource = disabled;
            Load(originalGroup, originalRoom);
            entities.Random.RestoreState(initialRandom);
        }
    }
}
