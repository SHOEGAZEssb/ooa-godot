
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedShovelFeatherAnimationRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                world.Clear(); player.ClearNativeItemParents();
                byte floor = game == OracleGame.Ages ? (byte)0x3a : (byte)0x04;
                for (int y=40; y<=120; y+=16)
                for (int x=40; x<=120; x+=16)
                    rooms.CurrentRoom.SetPositionTileAndCollision(new(x,y), floor, 0, 0);
                player.WarpTo(new(72, 72)); player.Face(Vector2I.Right);
                player.Inventory.GiveTreasure(TreasureId.Shovel, 0);
                player.Inventory.GiveTreasure(TreasureId.Feather, 1);
                player.Inventory.EquipA(TreasureId.Feather);
                player.Inventory.EquipB(TreasureId.Shovel);
                var app = new ApplicationValidationFixture(root);
                app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                var native = new BraceletRom(rooms.CurrentRoom, player.PrecisePosition, 1, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                native.InitializeWalkingAnimation();
                native[0xcd00] = 1;
                int turning = rooms.RuntimeState.FieldAddress("wLinkTurningDisabled");
                for (int update = 0; update < 36; update++)
                {
                    int keys = update == 0 ? 2 : update == 1 ? 1 : 0;
                    string[] actions = keys == 2 ? ["item"] : keys == 1 ? ["attack"] : [];
                    app.StepLogicalUpdates(1, Vector2.Zero, actions, actions, batched);
                    native.UpdateLinkItems(world.FrameCounter, keys);
                    FailIf(rooms.RuntimeState.ReadField("wLinkTurningDisabled") != native[turning] ||
                        rooms.RuntimeState.ReadWramByte(0xd030) != native[0xd030],
                        $"{game} shovel/Feather +{update}: native turning mask or Link animation differs.");
                    if (player.TopDownAirborne && native[0xd004] == 1)
                        FailIf(player.NativeDispatchAngle(1) != native[0xd009] || player.NativeDispatchSpeed(1) != native[0xd010],
                            $"{game} shovel/Feather +{update}: air angle/speed {player.NativeDispatchAngle(1)}/{native[0xd009]}, " +
                            $"{player.NativeDispatchSpeed(1)}/{native[0xd010]}.");
                    if (update == 2)
                        FailIf(!player.TopDownAirborne || native[0xd030] != 0x10,
                            $"{game}: a Feather launch during the shovel parent's lock must retain WALK.");
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedFinalRecoilWallProbeRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, root =>
            {
                if (game == OracleGame.Ages) root.LoadDebugRoom(0, 0x33);
                else root._seasonsGameplay!.DebugTravel(4, 0x80);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var room = rooms.CurrentRoom;
                world.Clear(); player.ClearNativeItemParents();
                player.Inventory.EquipA(0); player.Inventory.EquipB(0);
                byte floor = game == OracleGame.Ages ? (byte)0x3a : (byte)0x04;
                for (int y=0; y<room.HeightInTiles; y++)
                for (int x=0; x<room.WidthInTiles; x++)
                    room.SetPositionTileAndCollision(new(x*16+8,y*16+8), floor, 0, 0);
                room.SetPositionTileAndCollision(new(88,72), floor, 0x0f, 0);

                // Recoil takes Link past one endpoint of an east wall. On
                // the final recoil update, a fresh probe would allow an
                // extra wall-slide; native normal movement reuses the old pair.
                Vector2 start = new Vector2(19537, 35567 - 64*256) / 256;
                player.WarpTo(start); player.Face(Vector2I.Right);
                var native = new BraceletRom(room,start,1,0xff,game:game);
                native.LoadSave(rooms.SaveData); native.InitializeWalkingAnimation();
                native[0xcd00] = 1; native[0xd004] = 1;
                native[0xd02c] = 15; native[0xd02d] = 1;
                player.TransferItemKnockback(1,15);
                var app = new ApplicationValidationFixture(root);
                for (int visit=0; visit<2; visit++)
                {
                    app.StepLogicalUpdates(1, Vector2.Right, ["move_right"], visit == 0 ? ["move_right"] : []);
                    native.UpdateLinkItems(world.FrameCounter,0x10);
                    Vector2 expected = new Vector2(native.Word(0xd00c),native.Word(0xd00a))/256;
                    FailIf(player.KnockbackFrames != native[0xd02d] ||
                        player.PrecisePosition != expected || rooms.RuntimeState.ReadWramByte(0xd033) != native[0xd033],
                        $"{game}: final recoil wall sample visit {visit}: runtime {player.PrecisePosition}/${rooms.RuntimeState.ReadWramByte(0xd033):x2}; " +
                        $"native {expected}/${native[0xd033]:x2}.");
                    var actual = TasObjectSlots.CaptureSlot(session, player, true, "special", 0);
                    FailIf(!actual.fields.TryGetValue("var33", out var wall) || Convert.ToInt32(wall) != native[0xd033],
                        $"{game}: source recoil probe must be published independently of normal velocity.");
                    if (visit == 0)
                        FailIf(native[0xd033] != 3 || expected != start + new Vector2(0,313f/256),
                            $"{game}: native final recoil must keep both old wall bits and move only from recoil.");
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedShovelDuringRecoilRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                world.Clear(); player.ClearNativeItemParents();
                byte floor = game == OracleGame.Ages ? (byte)0x3a : (byte)0x04;
                for (int y=40; y<=120; y+=16)
                for (int x=40; x<=120; x+=16)
                    rooms.CurrentRoom.SetPositionTileAndCollision(new(x,y), floor, 0, 0);
                Vector2 start = new Vector2(18949,36306)/256 - new Vector2(0,64);
                player.WarpTo(start); player.Face(Vector2I.Right);
                player.SetNativeCutsceneAngle(8, updateFacing: false);
                player.Inventory.GiveTreasure(TreasureId.Shovel, 0);
                player.Inventory.EquipA(0); player.Inventory.EquipB(TreasureId.Shovel);
                var native = new BraceletRom(rooms.CurrentRoom,start,1,0xff,game:game);
                native.LoadSave(rooms.SaveData); native.InitializeWalkingAnimation();
                native[0xcd00] = 1; native[0xd009] = 8;
                native.Word(0xd00a,(int)(start.Y*256)); native.Word(0xd00c,(int)(start.X*256));
                var app = new ApplicationValidationFixture(root);
                app.StepLogicalUpdates(1,Vector2.Zero,["item"],["item"],batched);
                native.UpdateLinkItems(world.FrameCounter,2);
                FailIf(native[0xd009] != 0xff || player.NativeDispatchAngle(1) != native[0xd009] || player.NativeDispatchSpeed(1) != native[0xd010],
                    $"{game}: stationary shovel parent must publish the native stopped angle before recoil.");
                const int recoil = 12, recoilAngle = 19;
                player.TransferItemKnockback(recoil,recoilAngle);
                native[0xd02c] = recoilAngle; native[0xd02d] = recoil;
                bool allocated = false;
                for (int visit=0; visit<16 && !allocated; visit++)
                {
                    Vector2 prior = player.PrecisePosition;
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    native.UpdateLinkItems(world.FrameCounter,0);
                    int slot = Enumerable.Range(0xd7,5).Select(page=>page<<8).FirstOrDefault(address=>native[address]!=0 && native[address+1]==ItemId.Shovel);
                    FailIf(player.PrecisePosition != new Vector2(native.Word(0xd00c),native.Word(0xd00a))/256,
                        $"{game}: native recoil position at shovel update {visit} differs.");
                    var actual = TasObjectSlots.CaptureSlot(session, player, true, "special", 0);
                    FailIf(!actual.fields.TryGetValue("var33", out var wall) || Convert.ToInt32(wall) != native[0xd033],
                        $"{game}: source shovel recoil visit {visit} must publish the actual wall probe.");
                    var shovel = ((PlayerWorld)player.World).Shovel;
                    FailIf(shovel.ChildActive != (slot!=0), $"{game}: shovel allocation differs at recoil update {visit}.");
                    if (slot==0) continue;
                    allocated = true;
                    Vector2 expected = new Vector2(native.Word(slot+0x0c),native.Word(slot+0x0a))/256;
                    FailIf(expected != prior + new Vector2(6,4) || shovel.ChildPosition != expected ||
                        world.RuntimeState.ReadWramByte(slot+9) != native[slot+9] || native[slot+9] != 0xff || player.PrecisePosition==prior,
                        $"{game}: shovel must copy Link's pre-recoil pose/angle; expected {expected}, clone {shovel.ChildPosition}.");
                }
                FailIf(!allocated, $"{game}: staged shovel parent did not create its child while moving in recoil.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateBuriedTreasureRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, root =>
            {
                var entities = root._entities;
                var room = root._rooms.CurrentRoom;
                var player = root._scene.Player;
                var inventory = player.Inventory;
                var app = new ApplicationValidationFixture(root);
                entities.Clear();
                // labeled $60:$34/v$02 fixture in both games with an ordinary shovel tile.
                byte floor = (byte)(game == OracleGame.Ages ? 0x3a : 0x04);
                for (int x = 56; x <= 120; x += 16)
                    room.SetPositionTileAndCollision(new(x, 72), floor, 0, 0);
                room.SetPositionTileAndCollision(new(72, 72), 1, 0, 0);
                room.SetUnderlyingMetatile(new(72, 72), floor);
                inventory.GiveTreasure(TreasureId.Shovel, 0);
                inventory.EquipB(TreasureId.Shovel);
                player.WarpTo(new(60, 68));
                player.Face(Vector2I.Right);
                var native = new BraceletRom(room, new(60, 68), 1, 0xff, game: game);
                native.LoadSave(root._rooms.SaveData);
                native.InitializeWalkingAnimation();
                native.SetNativeByte(entities.RuntimeState.FieldAddress("wActiveGroup"), (byte)room.Group);
                native.SetNativeByte(entities.RuntimeState.FieldAddress("wActiveRoom"), (byte)room.Id);
                native[0xcd00] = 1;
                entities.RuntimeState.SetField("wccaa", 0xff);
                native[0xd240] = 1;
                native[0xd241] = 0x60;
                native[0xd242] = 0x34;
                native[0xd243] = 2;
                native[0xd24b] = native[0xd24d] = 72;
                var item = entities.SpawnGroundTreasure(new(room.Group, room.Id, 0, 72, 72, "TREASURE_OBJECT_GASHA_SEED_02", "buried seed fixture")
                {
                    SpawnMode = TreasureSpawnMode.Buried, RoomFlagTiming = GroundTreasureRoomFlagTiming.Never
                });
                int tick = 0;
                int seedSlot = entities.InteractionSlot(item);
                void Step(int count, bool dig = false) => app.Step(count, Vector2.Zero, dig ? ["item"] : [], dig ? ["item"] : [],
                    afterUpdate: () =>
                    {
                        tick++;
                        native.UpdateLinkItems(entities.FrameCounter, dig ? 2 : 0, interactions: true, parts: true);
                        var seedCapture = TasObjectSlots.CaptureSlot(root._gameplaySession!, player, true, "interaction", seedSlot);
                        FailIf(!seedCapture.fields.TryGetValue("enabled", out var enabled) || Convert.ToInt32(enabled) != native[0xd240],
                            $"{game}: buried treasure actual allocation/always-update flag differs at update {tick}.");
                        FailIf(entities.RuntimeState.ReadField("wccaa") != native[0xccaa] ||
                            item.Visible != ((native[0xd25a] & 0x80) != 0) || item.Position != new Vector2(native[0xd24d], native[0xd24b]) ||
                            (ushort)item.ZFixed != native.Word(0xd24e) || (ushort)item.SpeedZ != native.Word(0xd254),
                            $"{game} buried seed update {tick} marker {entities.RuntimeState.ReadField("wccaa"):x2}/{native[0xccaa]:x2}, position {item.Position}/{native[0xd24d]},{native[0xd24b]}, state {item.State}/{native[0xd244]}.");
                    });
                Step(4);
                Step(1, true);
                Step(60);
                FailIf(!item.Visible || item.State != PickupState.Waiting, $"{game} shovel did not uncover the seed.");
            });
    }

    private static void CheckSharedShovel(FrontendValidationRoot root, bool batched)
    {
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = root._gameplaySession!.Entities;
        var player = root._scene.Player;
        var inventory = player.Inventory;
        var shovel = ((PlayerWorld)player.World).Shovel;
        var app = new ApplicationValidationFixture(root);
        OracleGame game = rooms.SaveData.Game;
        byte floor = (byte)(game == OracleGame.Ages ? 0x3a : 0x04);
        CheckSharedShovelOam(game, rooms.AssetRoot);
        byte[] tiles = game == OracleGame.Ages ? [0x01, 0xcb, 0x1c] : [0x01, 0xc9, 0xda, 0xdb, 0x10];
        foreach (byte tile in tiles)
        foreach (int direction in Enumerable.Range(0, 4))
        foreach (bool primary in new[] { true, false })
        {
            entities.Clear(); player.WarpTo(new(72, 80));
            var room = rooms.CurrentRoom;
            for (int y = 16; y < 112; y += 16)
            for (int x = 16; x < 144; x += 16)
                room.SetPositionTileAndCollision(new(x + 8, y + 8), floor, 0, 0);
            Vector2 target = new(72, 72);
            room.SetPositionTileAndCollision(target, tile, 0, 0);
            room.SetUnderlyingMetatile(target, floor);
            // stay on adjacent dry floor when Seasons replaces the target with a hole.
            Vector2 position = direction switch { 0 => new(72, 80), 1 => new(63, 68), 2 => new(72, 57), _ => new(80, 68) };
            player.WarpTo(position); player.Face((Vector2I)OracleObjectMath.StrictCardinalVector(direction * 8));
            inventory.GiveTreasure(TreasureId.Shovel, 0);
            inventory.EquipA(primary ? TreasureId.Shovel : 0); inventory.EquipB(primary ? 0 : TreasureId.Shovel);
            var random = entities.Random.CaptureState();
            var native = new BraceletRom(room, position, direction, 0xff, game: game);
            native.LoadSave(rooms.SaveData);
            // This dispatcher-only fixture does not run Link's walking-state
            // logic; stage the stationary native angle separately from facing.
            native[0xd009] = 0xff;
            var clean = ValidationRom.LoadCleanUs(game);
            int properties = game == OracleGame.Ages ? 0xfdd4b : 0xfdd71;
            native.SetResidentObjectGraphics(2,clean.Span[properties + 0x10 * 4]);
            native.SetResidentObjectGraphics(3,clean.Span[properties + 0x51 * 4]);
            native[0xcc2d] = (byte)rooms.ActiveGroup; native[0xcc2e] = (byte)(room.Width > 160 ? 1 : 0);
            native[0xff94] = random.Rng1; native[0xff95] = random.Rng2;
            var audit = root._sound.AttachPlayRequestAudit();
            string button = primary ? "attack" : "item";
            int updates = 0;
            void Compare()
            {
                FailIf(player.IsUsingShovel != (native[0xd200] != 0),
                    $"{game}: Shovel ${tile:x2}, direction={direction}, A={primary}: native parent lifetime differs at {updates}.");
                int[] children = Enumerable.Range(0xd6, 10).Select(page => page << 8)
                    .Where(slot => native[slot] != 0 && native[slot + 1] == 0x15).ToArray();
                FailIf(shovel.ChildActive != (children.Length == 1), $"{game}: native Shovel child allocation/deletion differs at {updates}.");
                if (children.Length == 1)
                {
                    int child = children[0];
                    var physical = entities.InspectDynamicItemSlot(child >> 8);
                    FailIf(physical is not { Id: ItemId.Shovel, Owner: ShovelItemRoomEntity },
                        $"{game}: native Shovel must occupy the same dynamic item page at {updates}.");
                    foreach (int offset in new[] { 0, 1, 2, 4, 6, 8, 9, 0x0a, 0x0b, 0x0c, 0x0d, 0x24, 0x26, 0x27, 0x28, 0x29 })
                        FailIf(entities.RuntimeState.ReadWramByte(child + offset) != native[child + offset],
                            $"{game}: Shovel child ${child:x4} offset ${offset:x2} differs at {updates}: clone ${entities.RuntimeState.ReadWramByte(child + offset):x2}/ROM ${native[child + offset]:x2}.");
                    FailIf(shovel.ChildCounter != native[child + 6] || shovel.ChildPosition != new Vector2(native.Word(child + 0x0c) / 256f, native.Word(child + 0x0a) / 256f),
                        $"{game}: native Shovel child counter/position differs at {updates}.");
                    if (native[child + 4] != 0)
                    {
                        var center = new Vector2(native.Word(child + 0x0c), native.Word(child + 0x0a)) / 256f;
                        var radius = new Vector2(native[child + 0x27], native[child + 0x26]);
                        FailIf(shovel.ChildHitbox != new Rect2(center - radius, radius * 2),
                            $"{game}: post-object shovel hitbox must consume the native child radii at {updates}.");
                    }
                }
                int packed = room.GetPackedPosition(target);
                int maturity = game == OracleGame.Ages ? 0xc65f : 0xc65c;
                FailIf(room.GetMetatile(target) != native[0xcf00 + packed] || room.GetUnderlyingMetatile(target) != native.Underlying(packed) ||
                    room.GetTerrainInfo(target).Collision != native[0xce00 + packed] || rooms.SaveData.GashaMaturity != native.Word(maturity),
                    $"{game}: native Shovel tile/underlying/collision/maturity side effects differ at {updates}.");
                var chips = entities.Entities<ShovelDebrisEffect>();
                int[] slots = Enumerable.Range(0xd0, 16).Select(page => (page << 8) + 0x40)
                    .Where(slot => native[slot] != 0 && native[slot + 1] == 0x0a).ToArray();
                FailIf(chips.Count != slots.Length, $"{game}: native Shovel debris lifetime differs at {updates}.");
                for (int index = 0; index < slots.Length; index++)
                {
                    var chip = chips[index]; int slot = slots[index];
                    int physicalIndex = (slot - 0xd040) / 256;
                    var physical = TasObjectSlots.CaptureSlot(root._gameplaySession!,player,true, "interaction", physicalIndex);
                    foreach (var (field,offset) in new (string,int)[] { ("enabled",0),("id",1),("state",4),("direction",8),("angle",9),("visible_flags",0x1a) })
                        FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[slot+offset],
                            $"{game}: actual Shovel debris {field} {value}/{native[slot+offset]:x2} at {updates}.");
                    if (chip.Initialized)
                    {
                        if (chip.Visible)
                            FailIf(!physical.fields.TryGetValue("oam_flags", out var flags) || Convert.ToInt32(flags) != native[slot + 0x1c],
                                $"{game}: native Shovel debris actual source palette differs at {updates}.");
                        foreach (var (field,offset) in new (string,int)[] { ("speed",0x10),("anim_parameter",0x21) })
                            FailIf(!physical.fields.TryGetValue(field,out var value) || Convert.ToInt32(value) != native[slot+offset],
                                $"{game}: actual initialized Shovel debris {field} {value}/{native[slot+offset]:x2} at {updates}.");
                    }

                    FailIf(chip.AssetRoot != rooms.AssetRoot || chip.PrecisePosition != new Vector2(native.Word(slot + 0x0c) / 256f, native.Word(slot + 0x0a) / 256f) ||
                        chip.ZFixed != unchecked((short)native.Word(slot + 0x0e)) || chip.SpeedZ != unchecked((short)native.Word(slot + 0x14)),
                        $"{game}: native Shovel debris XYZ/speed differs at {updates}.");
                }
                var snow = entities.Entities<StationaryDebrisEffect>().Where(effect => effect.InteractionId == 9).ToArray();
                int[] snowSlots = Enumerable.Range(0xd0, 16).Select(page => (page << 8) + 0x40)
                    .Where(slot => native[slot] != 0 && native[slot + 1] == 9).ToArray();
                FailIf(snow.Length != snowSlots.Length, $"{game}: native snow debris allocation/deletion differs at {updates}.");
                for (int index = 0; index < snowSlots.Length; index++)
                {
                    int slot = snowSlots[index];
                    FailIf(snow[index].Visible != ((native[slot + 0x1a] & 0x80) != 0) || snow[index].CurrentParameter != native[slot + 0x21],
                        $"{game}: native snow debris slot flicker/animation differs at {updates}.");
                }
                var rng = entities.Random.CaptureState();
                FailIf(rng.Rng1 != native[0xff94] || rng.Rng2 != native[0xff95],
                    $"{game}: native Shovel/drop RNG differs at {updates}, tile ${tile:x2}, direction {direction}, A={primary}: " +
                    $"runtime=${rng.Rng1:x2}/${rng.Rng2:x2}, calls={rng.Calls - random.Calls}; " +
                    $"native=${native[0xff94]:x2}/${native[0xff95]:x2}, calls={native.RandomCalls}; seed=${random.Rng1:x2}/${random.Rng2:x2}.");
            }
            void Step(int count, bool press = false)
            {
                int update = 0;
                app.Step(count, Vector2.Zero, held: press ? [button] : [], pressed: press ? [button] : [], batched: batched,
                    afterUpdate: () =>
                    {
                        native[0xcc00] = (byte)entities.FrameCounter;
                        native.Update(held: press, pressed: press && update++ == 0, primary: primary,
                            updateEnemies: true, updateInteractions: true, item: ItemId.Shovel, updateParts: true);
                        updates++; Compare();
                    });
            }
            Step(1, true); Step(4);
            rooms.RuntimeState.SetField("wDisabledObjects", 0x02);
            native[game == OracleGame.Ages ? 0xcc8a : 0xcca4] = 0x02;
            Step(3);
            rooms.RuntimeState.SetField("wDisabledObjects", 0);
            native[game == OracleGame.Ages ? 0xcc8a : 0xcca4] = 0;
            root._scene.Dialogue.ShowMessage("Shovel pause.", player.Position.Y); native[0xcba0] = 1;
            Step(3); root._scene.Dialogue.Close(); native[0xcba0] = 0;
            Step(30);
            Step(1, true); Step(30);
            int[] relevant = [SoundId.SndDig, SoundId.SndClink, SoundId.SndCutGrass, SoundId.SndSolvePuzzle];
            FailIf(!audit.Requests.Where(relevant.Contains).SequenceEqual(native.Sounds.Where(relevant.Contains)) || shovel.ChildActive || player.IsUsingShovel,
                $"{game}: shared Shovel repeat/completion or native cue order differs for ${tile:x2}.");
        }
        CheckSharedShovelFullPool(root, app, entities, player, shovel, batched);
        CheckSharedShovelCancellation(root, app, entities, player, shovel, batched);
        CheckSharedShovelHits(root, app, entities, player, shovel, batched);
        CheckSharedLinkMovementMasks(root, app, entities, player, batched);
    }

    private static void CheckSharedShovelFullPool(FrontendValidationRoot root, ApplicationValidationFixture app,
        RoomEntityManager entities, Player player, ShovelController shovel, bool batched)
    {
        var rooms = root._gameplaySession!.Rooms;
        var game = rooms.SaveData.Game;
        entities.Clear();
        var room = rooms.CurrentRoom;
        player.WarpTo(new(72, 80));
        player.Face(Vector2I.Up);
        player.Inventory.GiveTreasure(TreasureId.Shovel, 0);
        player.Inventory.EquipA(TreasureId.Shovel);
        player.Inventory.EquipB(0);
        room.SetPositionTileAndCollision(new(72, 72), 1, 0, 0);
        var native = new BraceletRom(room, player.Position, ObjectDirection.Up, 0xff, game: game);
        native.LoadSave(rooms.SaveData);
        native.InitializeWalkingAnimation();
        native[0xcd00] = 1;
        var bombs = BombDatabase.For(rooms.AssetRoot).Data;
        for (int i = 0; i < 5; i++)
        {
            entities.Spawn<BombEffect>(new BombSpawn(player, bombs, rooms.ActiveGroup, _ => { }));
            int at = 0xd700 + i * 0x100;
            native[at] = 1;
            native[at + 1] = ItemId.Bomb;
            native[at + 0x0b] = 64;
            native[at + 0x0d] = 80;
        }
        var audit = root._sound.AttachPlayRequestAudit();
        int update = 0;
        app.Step(12, Vector2.Zero, held: ["attack"], pressed: ["attack"], batched: batched, afterUpdate: () =>
        {
            native.Update(held: true, pressed: update == 0, primary: true,
                updateEnemies: true, updateInteractions: true, item: ItemId.Shovel, updateParts: true);
            update++;
            FailIf(player.IsUsingShovel != (native[0xd200] != 0) || shovel.ChildActive || entities.DynamicItemSlotAvailable ||
                Enumerable.Range(0xd7, 5).Any(page => native[page << 8] == 0 || native[(page << 8) + 1] != ItemId.Bomb),
                $"{game}: full pool Shovel parent/child refusal differs at update {update}.");
        });
        FailIf(player.IsUsingShovel || room.GetMetatile(new(72, 72)) != 1 ||
            audit.Requests.Any(cue => cue is SoundId.SndDig or SoundId.SndClink),
            $"{game}: refused child must clear the parent without digging or playing its sound.");
        entities.Clear();
    }

    private static void CheckSharedShovelCancellation(FrontendValidationRoot root, ApplicationValidationFixture app,
        RoomEntityManager entities, Player player, ShovelController shovel, bool batched)
    {
        var room = root._gameplaySession!.Rooms.CurrentRoom;
        var inventory = player.Inventory;
        inventory.EquipA(TreasureId.Shovel); inventory.EquipB(0);
        foreach (int phase in new[] { 3, 4, 6, 8 })
        foreach (bool physical in new[] { false, true })
        {
            entities.Clear(); player.WarpTo(new(72, 80)); player.Face(Vector2I.Up);
            // isolate child cancellation from random soil rewards/enemy content.
            room.SetPositionTileAndCollision(new(72, 72), 0xa0, 0, 0);
            app.Step(1, Vector2.Zero, held: ["attack"], pressed: ["attack"], batched: batched);
            app.Step(phase, Vector2.Zero, batched: batched);
            bool child = phase is >= 4 and < 8;
            FailIf(shovel.ChildActive != child || child && shovel.ChildCounter != 8 - phase,
                "The shared Shovel child must retain its four-update boundary independently of its parent.");
            root._scene.Dialogue.ShowMessage("Clear Shovel parents.", player.Position.Y);
            app.Step(3, Vector2.Zero, batched: batched);
            player.ClearNativeItemParents();
            if (physical) entities.ClearPhysicalPlayerItems();
            app.Step(2, Vector2.Zero, batched: batched);
            FailIf(player.IsUsingShovel || shovel.ChildActive != (child && !physical) ||
                child && !physical && shovel.ChildCounter != 8 - phase,
                "Parent clearing must retain a frozen Shovel child; physical clearing must retire it through the item owner.");
            root._scene.Dialogue.Close(); app.Step(6, Vector2.Zero, batched: batched);
            FailIf(shovel.ChildActive, "Cancelled Shovel children must finish after their remaining eligible item updates.");
        }
    }

    private static void CheckSharedShovelHits(FrontendValidationRoot root, ApplicationValidationFixture app,
        RoomEntityManager entities, Player player, ShovelController shovel, bool batched)
    {
        var rooms = root._gameplaySession!.Rooms;
        OracleGame game = rooms.SaveData.Game;
        byte floor = (byte)(game == OracleGame.Ages ? 0x3a : 0x04);
        foreach (int side in new[] { -1, 0, 1 })
        {
            entities.Clear(); player.WarpTo(new(72, 80)); player.Face(Vector2I.Up);
            for (int y = 16; y < 112; y += 16)
            for (int x = 16; x < 144; x += 16)
                rooms.CurrentRoom.SetPositionTileAndCollision(new(x + 8, y + 8), floor, 0, 0);
            // isolate contact geometry from random soil rewards/enemy content.
            rooms.CurrentRoom.SetPositionTileAndCollision(new(72,64),0xa0,0,0);
            player.Inventory.EquipA(TreasureId.Shovel); player.Inventory.EquipB(0);
            FailIf(!entities.TrySpawnDebugEnemy(0x32, 0, new(72, 64), out string error), error);
            var target = entities.Entities<KeeseCharacter>().Single();
            app.Step(1, Vector2.Zero, batched: batched);
            target.Position = new(72 + side * ((int)target.CollisionBounds.Size.X / 2 + 3), 68);
            target.Health = 9;
            int health = player.Inventory.HealthQuarters;
            app.Step(1, Vector2.Zero, held: ["attack"], pressed: ["attack"], batched: batched);
            for (int update = 0; !shovel.ChildActive && update < 10; update++) app.Step(1, Vector2.Zero, batched: batched);
            FailIf(!shovel.ChildActive, $"{game}: real Shovel input did not allocate its collision child.");
            var native = new ObjectCollisionRom(game);
            native[0xd080] = 1; native[0xd081] = 0x32; native[0xd0a4] = 0xb2;
            native[0xd0a5] = (byte)(game == OracleGame.Ages ? 0x1f : 0x29);
            native[0xd08b] = (byte)target.Position.Y; native[0xd08d] = (byte)target.Position.X;
            native[0xd0a6] = (byte)(target.CollisionBounds.Size.Y / 2); native[0xd0a7] = (byte)(target.CollisionBounds.Size.X / 2);
            native[0xd0a9] = 9;
            native[0xd600] = 1; native[0xd601] = 0x15;
            native[0xd624] = (byte)(game == OracleGame.Ages ? 0x8c : 0x8d);
            native[0xd626] = native[0xd627] = 3; native[0xd629] = 0xff;
            native[0xd60b] = (byte)shovel.ChildPosition.Y; native[0xd60d] = (byte)shovel.ChildPosition.X;
            native.Call(native.ScanAddress);
            FailIf(native.Dispatches.Count != (side >= 0 ? 1 : 0), $"{game}: clean-ROM Shovel scan must include the negative summed-radius edge and exclude the positive edge.");
            FailIf(target.Health != native[0xd0a9] || target.NativeHitPending != ((native[0xd0aa] & 0x80) != 0) ||
                target.InvincibilityCounter != unchecked((sbyte)native[0xd0ab]) || target.KnockbackCounter != native[0xd0ad] ||
                player.Inventory.HealthQuarters != health,
                $"{game}: real Shovel child contact, side={side}, differs from native scan: health={target.Health}/{native[0xd0a9]}, pending={target.NativeHitPending}/${native[0xd0aa]:x2}, inv={target.InvincibilityCounter}/{unchecked((sbyte)native[0xd0ab])}, recoil={target.KnockbackCounter}/{native[0xd0ad]}, player={player.Inventory.HealthQuarters}/{health}.");
            int rest = target.Counter1;
            bool hit = target.NativeHitPending;
            app.Step(1, Vector2.Zero, batched: batched);
            if (hit) FailIf(target.NativeHitPending || target.InvincibilityCounter != -0x14 || target.KnockbackCounter != 0x0b || target.Counter1 != rest,
                $"{game}: Shovel JUST_HIT must be consumed once before Keese recoil/AI on the following visit.");
        }
        player.WarpTo(new(72, 80)); entities.Clear();
    }

    private static void CheckSharedLinkMovementMasks(FrontendValidationRoot root, ApplicationValidationFixture app,
        RoomEntityManager entities, Player player, bool batched)
    {
        var rooms = root._gameplaySession!.Rooms;
        OracleGame game = rooms.SaveData.Game;
        player.WarpTo(new(72, 80)); player.Face(Vector2I.Right);
        player.Inventory.EquipA(0); player.Inventory.EquipB(0);
        var native = new BraceletRom(rooms.CurrentRoom, player.Position, 1, 0xff, game: game);
        foreach (byte mask in new byte[] { 0, 0x02, 0x04, 0x08, 0x0e, 0x01, 0x80 })
        {
            rooms.RuntimeState.SetField("wDisabledObjects", mask);
            Vector2 before = player.PrecisePosition;
            // link.s:linkState01 returns for $81 before its ordinary movement
            // dispatch; other categories still reach bank5's native wall/move code.
            app.Step(4, Vector2.Right, batched: batched,
                afterUpdate: () => { if ((mask & 0x81) == 0) native.Walk(8); });
            Vector2 expected = new(native.Word(0xd00c) / 256f, native.Word(0xd00a) / 256f);
            FailIf(player.PrecisePosition != expected || (mask & 0x81) == 0 && player.PrecisePosition == before,
                $"{game}: disabled-object mask ${mask:x2} must retain the normal-Link $81 gate and native movement: runtime={player.PrecisePosition}, native={expected}.");
        }
        rooms.RuntimeState.SetField("wDisabledObjects", 0);
    }

    private static void CheckSharedShovelOam(OracleGame game, string root)
    {
        var rom = ValidationRom.LoadCleanUs(game);
        int bank = game == OracleGame.Ages ? 0x16 : 0x14;
        int oamBank = game == OracleGame.Ages ? 0x14 : 0x13;
        int table = bank * 0x4000 + (game == OracleGame.Ages ? 0x1c03 : 0x16d5);
        int pointers = bank * 0x4000 + (game == OracleGame.Ages ? 0x2e68 : 0x2801);
        var imported = GeneratedTable.Load(root + "effects/shovel_debris.tsv",
            new("native debris comparison", GeneratedTableKeySemantics.Unique,
                ["direction", "tile-base", "palette", "speed-raw", "initial-speed-z", "gravity", "animation", "source"],
                ["direction"], headerRequired: true));
        int Word(int at) => rom.Span[at] | rom.Span[at + 1] << 8;
        for (int direction = 0; direction < 4; direction++)
        {
            var frames = OracleGraphicsCache.GetAnimationDefinition(imported.Rows[direction].RequiredString(6)).Frames;
            int animation = bank * 0x4000 + (Word(table + direction * 2) & 0x3fff);
            for (int frame = 0; frame < 2; frame++)
            {
                int at = animation + frame * 3;
                int cells = oamBank * 0x4000 + (Word(pointers + rom.Span[at + 1]) & 0x3fff);
                var expected = new System.Collections.Generic.List<string>();
                for (int cell = 0; cell < rom.Span[cells]; cell++)
                {
                    int offset = cells + 1 + cell * 4;
                    expected.Add($"{rom.Span[offset]},{rom.Span[offset + 1]},{rom.Span[offset + 2]},{rom.Span[offset + 3]}");
                }
                FailIf(frames[frame].Duration != rom.Span[at] || frames[frame].Parameter != rom.Span[at + 2] ||
                    frames[frame].EncodedOam != string.Join(';', expected),
                    $"{game}: Shovel direction ${direction:x2}, frame ${frame:x2} must use its clean-ROM duration/parameter/OAM, including native Y offsets.");
            }
        }
    }
}
