namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedTasRawSlotCache()
    {
        // A grouped observation must not add unknown fields, change boxed
        // numeric types used by deduplication, or reorder serialized keys.
        void CheckProjection(Action<TasObjectSlot> project, params (string Key, object Value)[] fields)
        {
            var actual = new TasObjectSlot(0xd240, "");
            var expected = new TasObjectSlot(0xd240, "");
            project(actual);
            foreach (var (key, value) in fields) expected.fields[key] = value;
            FailIf(!actual.SameSnapshot(expected) || !actual.fields.Keys.SequenceEqual(expected.fields.Keys) ||
                System.Text.Json.JsonSerializer.Serialize(actual) != System.Text.Json.JsonSerializer.Serialize(expected),
                "Grouped TAS projection changed field presence, representation or order.");
        }
        CheckProjection(slot => slot.SetIdentity((byte)1, 2), ("id", (byte)1), ("subid", 2));
        CheckProjection(slot => slot.SetIdentityAndState(1, (byte)2, 0), ("id", 1), ("subid", (byte)2), ("state", 0));
        CheckProjection(slot => slot.SetAllocatedIdentity((byte)0x81, 1, 2), ("enabled", (byte)0x81), ("id", 1), ("subid", 2));
        CheckProjection(slot => slot.SetAllocatedState(2, 1, (byte)2, 3), ("enabled", 2), ("id", 1), ("subid", (byte)2), ("state", 3));
        CheckProjection(slot => slot.SetAnimation((byte)5, 6), ("anim_counter", (byte)5), ("anim_parameter", 6));
        CheckProjection(slot => slot.SetVisibility(false, (byte)0), ("visible", false), ("visible_flags", (byte)0));
        CheckProjection(slot => slot.SetPlanarMotion(0x10, (byte)0x1e), ("angle", 0x10), ("speed", (byte)0x1e));
        CheckProjection(slot => slot.SetCollisionRadii(6f, (byte)4), ("collision_radius_y", 6f), ("collision_radius_x", (byte)4));
        CheckProjection(slot => slot.SetCounters((byte)1, (short)2), ("counter1", (byte)1), ("counter2", (short)2));
        CheckProjection(slot => slot.SetFixedXY((ushort)0x80f0, 0x7f01), ("x_fixed", (ushort)0x80f0), ("y_fixed", 0x7f01));
        CheckProjection(slot => slot.SetRenderFlags((byte)0x83, 5), ("visible_flags", (byte)0x83), ("oam_flags", 5));
        CheckProjection(slot => slot.TryAddUninitializedAllocation((byte)2, 0x12, (byte)3),
            ("enabled", (byte)2), ("id", 0x12), ("subid", (byte)3), ("state", 0));
        CheckProjection(slot =>
        {
            slot.fields["state"] = (byte)4;
            slot.fields["id"] = 0x29;
            slot.TryAddUninitializedAllocation((byte)2, 0x12, (byte)3);
        }, ("state", (byte)4), ("id", 0x29), ("enabled", (byte)2), ("subid", (byte)3));


        var npc = new NpcCharacter { Visible = false };
        try
        {
            CheckProjection(slot => slot.SetNpcVisibility(npc), ("visible", false));
            npc.SetFixedDrawPriority(ObjectDrawPriority.FixedLowPriorityZIndex, withTerrainEffects: true);
            CheckProjection(slot => slot.SetNpcVisibility(npc), ("visible", true), ("visible_flags", 0xc3));
            npc.ClearNativeScrollVisibility();
            CheckProjection(slot => slot.SetNpcVisibility(npc), ("visible", false), ("visible_flags", 0));
        }
        finally { npc.Free(); }

        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            string root = OracleAssetPack.ForGame(game);
            var memory = new OracleRuntimeState(game);
            var graphics = new ObjectGraphicsLoadState(memory);
            int headerAddress = memory.FieldAddress("wLoadedObjectGfx");
            var invisible = new ItemPhaseValidationEntity(() => { });
            var visible = new ItemPhaseValidationEntity(() => { });
            try
            {
                memory.SetWramByte(headerAddress, 0x40);
                graphics.DeclareRoomObject(invisible, 0x6b, 0x10, 0);
                graphics.DeclareRoomObject(visible, 0x84, 0x01, 0x40);
                graphics.RefreshRoomOwners([invisible, visible], scanDeclared: true);
                FailIf(graphics.DeclaredIdentityOf(invisible) != (0x6b, 0x10) ||
                    graphics.DeclaredIdentityOf(visible) != (0x84, 1) ||
                    memory.ReadWramByte(headerAddress + 1) != 1,
                    $"{game}: source identity and nonzero declaration lease must share the original metadata.");
                graphics.RefreshRoomOwners([], scanDeclared: true);
                FailIf(memory.ReadWramByte(headerAddress + 1) != 0 ||
                    graphics.DeclaredIdentityOf(invisible) != (0x6b, 0x10) ||
                    graphics.DeclaredIdentityOf(visible) != (0x84, 1),
                    $"{game}: retiring a graphics lease must not lose the actor's still-live source declaration.");
            }
            finally { invisible.Node.Free(); visible.Node.Free(); }

            var interactions = InteractionGraphicsHeaders.For(root);
            var parts = PartGraphicsHeaders.For(root);
            foreach (int palette in Enumerable.Range(0, 8))
            {
                foreach (int id in new[] { 0x56, 0x84, 0x91 })
                    FailIf(interactions.GetRenderOamFlags(id, 0, palette) != ((interactions.GetInitialOamFlags(id, 0) & 0xf8) | palette),
                        $"{game}: native interaction header {id:x2} lost non-palette bits.");
                foreach (int id in new[] { 0x04, 0x1c, 0x45 })
                    FailIf(parts.GetRenderOamFlags(id, palette) != ((parts.GetInitialOamFlags(id) & 0xf8) | palette),
                        $"{game}: native part header {id:x2} lost non-palette bits.");
            }
        }

        var cache = new TasRawSlotCache();
        var bank = new byte[0x1000];
        var random = new Random(585);
        for (int pass = 0; pass < 128; pass++)
        {
            int offset = (pass % 64) * 0x40;
            var bytes = bank.AsSpan(offset, 0x40);
            if (pass < 64) random.NextBytes(bytes);
            else bytes.Clear();
            for (int slot = 0; slot < 64; slot++)
            {
                var raw = bank.AsSpan(slot * 0x40, 0x40);
                int address = 0xd000 + slot * 0x40;
                string result = cache.Get(raw, address);
                FailIf(result != Convert.ToHexStringLower(raw) ||
                    !ReferenceEquals(result, cache.Get(raw, address)),
                    $"Raw cache changed slot ${address:x4} at pass {pass}.");
            }
        }

        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0x70);
                else root._seasonsGameplay!.DebugTravel(4, 0x38);
                var session = root._gameplaySession!;
                var player = root._scene.Player;
                var app = new ApplicationValidationFixture(root);
                var snapshots = new TasRawSlotCache();
                if (!batched)
                foreach (var (badPool, badIndex) in new[] { ("special", -1), ("special", 6), ("item", 10),
                    ("interaction", 16), ("enemy", 16), ("part", 16), ("unknown", 0) })
                {
                    bool rejected = false;
                    try { TasObjectSlots.CaptureSlot(session, player, player.NativeObjectSlotAllocated, badPool, badIndex); }
                    catch (ArgumentOutOfRangeException) { rejected = true; }
                    FailIf(!rejected, $"{game}: focused capture accepted invalid address {badPool}/{badIndex}.");
                }
                TasObjectSlots? first = null;
                string?[]? firstRaw = null;
                void Compare()
                {
                    bool? occupied = player.NativeObjectSlotAllocated;
                    var expected = TasObjectSlots.Capture(session, player, occupied);
                    var actual = TasObjectSlots.Capture(session, player, occupied, snapshots);
                    var projected = first is null || session.Entities.FrameCounter % 30 == 0
                        ? TasObjectSlots.Capture(session, player, occupied, includeRaw: false) : null;
                    foreach (var (pool, slots) in expected.Slots)
                        for (int i = 0; i < slots.Length; i++)
                        {
                            FailIf(!slots[i].SameSnapshot(actual.Slots[pool][i]),
                                $"{game}: cached full slot snapshot differs at {pool}/{i}.");
                            if (projected is null) continue;
                            var fieldOnly = projected.Slots[pool][i];
                            FailIf(fieldOnly.raw is not null || !(slots[i] with { raw = null }).SameSnapshot(fieldOnly)
                                || !slots[i].fields.Keys.SequenceEqual(fieldOnly.fields.Keys)
                                || !batched && first is null && pool == "special" && i == 0 &&
                                    System.Text.Json.JsonSerializer.Serialize(fieldOnly).Contains("\"raw\"", StringComparison.Ordinal),
                                $"{game}: opt-in projection-only capture changed compared fields at {pool}/{i}.");
                            var single = TasObjectSlots.CaptureSlot(session, player, occupied, pool, i);
                            FailIf(!slots[i].SameSnapshot(single) || !slots[i].fields.Keys.SequenceEqual(single.fields.Keys),
                                $"{game}: focused slot projection differs at {pool}/{i}.");
                        }
                    first ??= actual;
                    firstRaw ??= actual.Slots.Values.SelectMany(slots => slots).Select(slot => slot.raw).ToArray();
                    FailIf(!first.Slots.Values.SelectMany(slots => slots).Select(slot => slot.raw).SequenceEqual(firstRaw),
                        $"{game}: cached snapshot mutated after a later capture.");
                }
                Compare();
                app.StepLogicalUpdates(120, Vector2.Zero, batched: batched, afterUpdate: Compare);
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedRoomPackGraphics()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            WithGameplayCheckpoint(game, CheckRoomPackGraphics);
            WithGameplayCheckpoint(game, CheckRoomPackSwordRetention);
        }
        WithGameplayCheckpoint(OracleGame.Seasons, CheckOutgoingHoronNpcPackFade);
    }

    [Godot.IgnoreMember]
    private void ValidateSharedOrdinaryWarpItemRetentionRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (var (kind, direct) in new[] { (WarpSourceTransition.FadeOut, false),
            (WarpSourceTransition.Instant, false), (WarpSourceTransition.FadeOut, true) })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                int group = 4, roomId = ages ? 0x35 : 0x34;
                if (ages) root.LoadDebugRoom(group, roomId);
                else root._seasonsGameplay!.DebugTravel(group, roomId);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var room = rooms.CurrentRoom;
                session.Entities.Clear();
                var position = Enumerable.Range(2, room.HeightInTiles-4)
                    .SelectMany(y => Enumerable.Range(2, room.WidthInTiles-4)
                        .Select(x => new Vector2(x*16+8,y*16+8)))
                    .First(point => room.GetTerrainInfo(point) is { Collision: 0, Hazard: HazardType.None });
                player.WarpTo(position);
                player.Face(Vector2I.Down);
                player.Inventory.GiveTreasure(TreasureId.Sword, 1);
                player.Inventory.EquipA(0); player.Inventory.EquipB(TreasureId.Sword);
                var app = new ApplicationValidationFixture(root);
                app.Step(1, Vector2.Zero, held:["item"], pressed:["item"], batched:batched);
                for (int i = 0; i < 80 && player.NativeSwordParentState != 3; i++)
                    app.Step(1, Vector2.Zero, held:["item"], batched:batched);
                FailIf(player.NativeSwordParentState != 3 || player.NativeSwordChildState != 3,
                    $"{game}: source-warp fixture requires a live charged sword.");

                var native = new FrontendRom(game);
                native[0xd200] = 0xe1; native[0xd201] = 5; native[0xd204] = 3;
                native[0xd600] = 3; native[0xd601] = 5; native[0xd604] = 3;
                native[ages ? 0xcc49 : 0xcc65] = (byte)kind;
                native.Call(ages ? 0x6163 : 0x5ffe, bank: 1); // initiateWarp
                int sourceHandler = kind == WarpSourceTransition.FadeOut
                    ? ages ? 0x4a9b : 0x4a54
                    : ages ? 0x4b68 : 0x4b21;
                native.Call(sourceHandler, bank: 5);
                FailIf(native[0xd200] != 0xe1 || native[0xd600] != 3,
                    $"{game}: native source transition {kind} must retain the parent and blade.");

                // Execute original initiateWarp and linkSetState (which
                // dispatches warpTransition2/4 immediately). The direct
                // object fade is a different native owner.
                var nativeLink = new LinkCollisionRom(game:game);
                nativeLink[0xd000]=3; nativeLink[0xd004]=1;
                nativeLink[ages ? 0xcc49 : 0xcc65]=(byte)kind;
                nativeLink.Call(ages ? 0x6163 : 0x5ffe,bank:1);
                int packed = room.GetPackedPosition(position);
                int visits = 0;
                bool destinationLoading = false;
                void RequireSourceSlots()
                {
                    var slots = TasObjectSlots.Capture(session, player, true).Slots;
                    FailIf(slots["special"][2].occupied != true || slots["item"][0].occupied != true ||
                        player.NativeSwordParentState != native[0xd204] || player.NativeSwordChildState != native[0xd604],
                        $"{game}: source transition {kind} direct={direct} visit {visits} cleared or advanced the frozen sword before destination reload.");
                }
                void AtReload()
                {
                    RequireSourceSlots();
                    destinationLoading = true;
                }
                // Instant room loads may reveal columns rather than entering
                // FadeIn. Observe the actual common reload boundary.
                session.Transitions.WarpDestinationLoading += AtReload;
                try
                {
                    session.Transitions.ApplyWarp(player, new Warp(group, roomId, packed, 0,
                        kind, group, roomId, packed, 0, WarpDestinationTransition.Basic, DirectFadeOut: direct));
                    while (session.Transitions.IsTransitioning && !destinationLoading && visits < 50)
                    {
                        RequireSourceSlots();
                        if (!direct)
                        {
                            if (visits==1)
                                nativeLink.Call(ages ? 0x54c9 : 0x5471,bank:5,accumulator:Player.WarpingState);
                            var fields=TasObjectSlots.CaptureSlot(session,player,true, "special", 0).fields;
                            foreach (var (field,offset) in new (string,int)[] { ("state",4),("substate",5) })
                                FailIf(!fields.TryGetValue(field,out var value) || Convert.ToInt32(value)!=nativeLink[0xd000+offset],
                                    $"{game}: source warp {kind} visit {visits} actual {field} {value}/{nativeLink[0xd000+offset]:x2}.");
                        }
                        app.StepHostUpdates(1, Vector2.Zero, batched: batched);
                        visits++;
                    }
                }
                finally { session.Transitions.WarpDestinationLoading -= AtReload; }
                FailIf(!destinationLoading || visits == 0 || visits == 50,
                    $"{game}: source transition {kind} must dispatch a real full-room reload.");
                native.Call(ages ? 0x35e3 : 0x3566, bank:0); // clearItems
                native.Call(ages ? 0x2c10 : 0x2b57, bank:0); // clearAllParentItems
                var loaded = TasObjectSlots.Capture(session, player, true).Slots;
                FailIf(loaded["special"][2].occupied != (native[0xd200] != 0) ||
                    loaded["item"][0].occupied != (native[0xd600] != 0),
                    $"{game}: source transition {kind} must clear weapon slots at the native reload boundary.");
            });
    }

    private static void CheckRoomPackSwordRetention(FrontendValidationRoot root, bool batched)
    {
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var player = root._scene.Player;
        var save = rooms.SaveData;
        bool ages = save.Game == OracleGame.Ages;
        int source = ages ? 0x38 : 0xb6, destination = ages ? 0x39 : 0xc6;
        Vector2 input = ages ? Vector2.Right : Vector2.Down;
        save.SetGlobalFlag(GlobalFlag.IntroDone);
        if (ages)
        {
            save.SetMakuTreeState(3);
            save.SetGlobalFlag(AgesGlobalFlag.MakuTreeDisappeared);
            save.SetGlobalFlag(AgesGlobalFlag.MakuTreeSaved);
            save.SetGlobalFlag(AgesGlobalFlag.RalphEnteredPortal, false);
            root.LoadDebugRoom(0, source);
        }
        else
        {
            save.SetGlobalFlag(SeasonsGlobalFlag.ImpaAskedToSaveZelda);
            root._seasonsGameplay!.LoadRoom(source, 2);
        }
        var start = ages ? new Vector2(150, 48) : new Vector2(76, 115);
        player.WarpTo(start);
        player.Face((Vector2I)(-input));
        player.Inventory.GiveTreasure(TreasureId.Sword, 1);
        player.Inventory.EquipA(0); player.Inventory.EquipB(TreasureId.Sword);
        var app = new ApplicationValidationFixture(root);
        app.Step(1, Vector2.Zero, held:["item"], pressed:["item"], batched:batched);
        for (int i = 0; i < 80 && player.NativeSwordParentState != 3; i++)
            app.Step(1, Vector2.Zero, held:["item"], batched:batched);
        FailIf(player.NativeSwordParentState != 3 || player.NativeSwordChildState != 3,
            $"{save.Game}: fixture needs an actual charged sword.");
        var native = new FrontendRom(save.Game);
        native[0xd200] = 0xe1; native[0xd201] = 5; native[0xd204] = 3;
        native[0xd600] = 3; native[0xd601] = 5; native[0xd604] = 3;
        native.Call(ages ? 0x49d7 : 0x4964, bank: 1); // setObjectsEnabledTo2
        native.SelectRoomPackFade();
        for (int i = 0; i < 16 && !session.Transitions.IsTransitioning; i++)
            app.StepHostUpdates(1, input, held:["item"], batched:batched);
        FailIf(!session.Transitions.RoomPackTransitionActive || rooms.CurrentRoom.Id != source,
            $"{save.Game}: charged sword must cross the actual room-pack edge.");
        void CompareSlots()
        {
            var slots = TasObjectSlots.Capture(session, player, true).Slots;
            FailIf(slots["special"][2].occupied != (native[0xd200] != 0) ||
                slots["item"][0].occupied != (native[0xd600] != 0) ||
                native[0xd200] != 0 && (player.NativeSwordParentState != native[0xd204] ||
                    player.NativeSwordChildState != native[0xd604]),
                $"{save.Game}: room-pack fade must preserve native sword parent/child slots until reload.");
        }
        // Release the physical button during the fade. No native parent
        // or weapon dispatch may consume it before cutscene05 reloads.
        for (int i=0; i<40 && rooms.CurrentRoom.Id==source; i++)
        {
            CompareSlots();
            app.StepHostUpdates(1, Vector2.Zero, batched:batched);
        }
        FailIf(rooms.CurrentRoom.Id!=destination,$"{save.Game}: pack loader did not reach the destination.");
        native.Call(ages ? 0x35e3 : 0x3566, bank:0); // clearItems
        native.Call(ages ? 0x2c10 : 0x2b57, bank:0); // clearAllParentItems
        CompareSlots();
    }

    private static void CheckOutgoingHoronNpcPackFade(FrontendValidationRoot root, bool batched)
    {
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        rooms.SaveData.SetGlobalFlag(GlobalFlag.IntroDone);
        rooms.SaveData.SetGlobalFlag(SeasonsGlobalFlag.ImpaAskedToSaveZelda);
        root._seasonsGameplay!.LoadRoom(0xc5, 2);
        var player = root._scene.Player;
        player.WarpTo(new(12, 52));
        var app = new ApplicationValidationFixture(root);
        app.Step(3, Vector2.Zero, batched: batched);
        var sourceNpcs = session.Entities.InteractionSlots.OccupiedSlots()
            .Where(slot => slot.Entity is NativeNpcRoomEntity)
            .Select(slot => 0xd040 + slot.Index * 0x100)
            .Where(address => (rooms.RuntimeState.ReadWramByte(address) & 3) == 1).ToArray();
        FailIf(sourceNpcs.Length == 0, "Horon $c5 must have a live native source NPC before leaving its room pack.");
        var native = new LinkCollisionRom(bankedStack: true, game: OracleGame.Seasons);
        foreach (int address in sourceNpcs) native[address] = rooms.RuntimeState.ReadWramByte(address);
        native.Call(0x4964, bank: 1);
        for (int i = 0; i < 16 && !session.Transitions.IsTransitioning; i++)
            app.StepHostUpdates(1, Vector2.Left, batched: batched);
        FailIf(!session.Transitions.RoomPackTransitionActive || rooms.CurrentRoom.Id != 0xc5,
            "Horon $c5 must enter a faded pack edge before replacing its source room.");
        foreach (int address in sourceNpcs)
            FailIf(rooms.RuntimeState.ReadWramByte(address) != native[address],
                $"Horon outgoing NPC ${address:x4} enabled {rooms.RuntimeState.ReadWramByte(address):x2}/{native[address]:x2}.");
    }

    private static void CheckRoomPackGraphics(FrontendValidationRoot root, bool batched)
    {
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var save = rooms.SaveData;
        bool ages = save.Game == OracleGame.Ages;
        int source = ages ? 0x38 : 0xb6, destination = ages ? 0x39 : 0xc6;
        var input = ages ? Vector2.Right : Vector2.Down;
        if (ages)
        {
            save.SetMakuTreeState(3);
            save.SetGlobalFlag(GlobalFlag.IntroDone);
            save.SetGlobalFlag(AgesGlobalFlag.MakuTreeDisappeared);
            save.SetGlobalFlag(AgesGlobalFlag.RalphEnteredPortal, false);
            root.LoadDebugRoom(0, source);
        }
        else
        {
            save.SetGlobalFlag(GlobalFlag.IntroDone);
            save.SetGlobalFlag(SeasonsGlobalFlag.SeasonAlwaysSpring, false);
            save.SetGlobalFlag(SeasonsGlobalFlag.ImpaAskedToSaveZelda);
            root._seasonsGameplay!.LoadRoom(source, 2);
            // Fixture only: clean Seasons ROM hRng1/hRng2 before Horon's
            // checkRoomPack draw at game update 8839, yielding autumn.
            var random = session.Entities.Random;
            random.RestoreState(random.CaptureState() with { Rng1 = 0x5d, Rng2 = 0xac });
        }
        save.SetGlobalFlag(ages ? 0x16 : 0x2f, false); // native banner suppression
        root._scene.Player.WarpTo(ages ? new(150, 48) : new(76, 115));
        var fixture = new ApplicationValidationFixture(root);
        for (int i = 0; i < 16 && !session.Transitions.IsTransitioning; i++)
            fixture.StepHostUpdates(1, input, batched: batched);
        FailIf(!session.Transitions.RoomPackTransitionActive,
            $"{save.Game}: fixture did not cross the room pack boundary through ordinary movement.");
        FailIf(session.Transitions.NativeSelectedRoomId != destination || rooms.CurrentRoom.Id != source,
            $"{save.Game}: cutscene05 must select the destination before it replaces the source layout.");
        // Both normal and room-pack edge admissions execute bank1.setObjectsEnabledTo2
        // before the destination is loaded. At this boundary no represented outgoing
        // ordinary object may still have the incoming/active low bits $01.
        for (int page = 0xd0; page < 0xe0; page++)
        foreach (int offset in new[] { 0x00, 0x40, 0x80, 0xc0 })
        {
            if (offset == 0 && page is >= 0xd2 and < 0xd6) continue;
            int address = page * 256 + offset;
            FailIf((rooms.RuntimeState.ReadWramByte(address) & 3) == 1,
                $"{save.Game}: outgoing slot ${address:x4} was not marked at room-pack edge admission.");
        }
        // ROM cutscene05 retains w1Link, including a noninitial frame counter.
        // Set a representative live counter to distinguish preservation from reset.
        int[] animationFields = [0xd020, 0xd021, 0xd022, 0xd023, 0xd030, 0xd031];
        rooms.RuntimeState.SetWramByte(0xd020, 5);
        var animation = animationFields.Select(rooms.RuntimeState.ReadWramByte).ToArray();
        // state04 completes by writing state01 without clearing substate $01.
        // Stage that retained register on both live slots and execute the ROM's
        // actual cutscene05 screen-reload clear routine (both US builds).
        var native = new LinkCollisionRom(game: save.Game);
        native[0xd000] = 1; native[0xd004] = 1; native[0xd005] = 1;
        native[ages ? 0xcc2c : 0xcc48] = 0xd0;
        rooms.RuntimeState.SetWramByte(0xd005, native[0xd005]);
        // The preceding genuine boundary movement supplies these values;
        // the independent native screen-reload routine must retain them.
        var retainedSpeed = root._scene.Player.NativePlanarSpeed;
        native[0xd009] = (byte)root._scene.Player.NativePlanarAngle;
        native[0xd010] = (byte)retainedSpeed;
        // The ordinary edge approach already supplied actual physical
        // draw/collision/wall registers, not a synthetic target pose.
        var link = root._scene.Player;
        var retainedRegisterSlots = new[] { (Address: 0xd01a, Known: link.NativeLinkVisibilityPublished),
            (Address: 0xd024, Known: link.NativeLinkCollisionTypePublished),
            (Address: 0xd033, Known: link.NativeWallProbeComparable) };
        foreach (var register in retainedRegisterSlots)
            native[register.Address] = rooms.RuntimeState.ReadWramByte(register.Address);
        native.Call(ages ? 0x49af : 0x493c, bank: 1);
        FailIf(native[0xd005] != 1, $"{save.Game}: ROM screen reload cleared Link's retained substate.");
        var retainedAngle = root._scene.Player.CaptureNativeItemChildPose().Angle;
        FailIf(retainedAngle != (ages ? ObjectAngle.Right : ObjectAngle.Down),
            $"{save.Game}: ordinary boundary movement must publish the physical angle before reload.");
        void CheckRetainedAnimation()
        {
            FailIf(!animation.SequenceEqual(animationFields.Select(rooms.RuntimeState.ReadWramByte)),
                $"{save.Game}: room-pack graphics reload or fade reset Link's retained animation.");
            FailIf(rooms.RuntimeState.ReadWramByte(0xd005) != native[0xd005],
                $"{save.Game}: cutscene05 reload must retain normal Link's physical substate.");
            FailIf(root._scene.Player.CaptureNativeItemChildPose().Angle != retainedAngle ||
                root._scene.Player.NativePlanarSpeed != native[0xd010] || retainedAngle != native[0xd009],
                $"{save.Game}: cutscene05 must retain the native physical angle and speed for the next movement or child visit.");
            // The source-specific room-pack scheduler retains the live D0
            // field ownership as well as the physical register value.
            var fields = TasObjectSlots.CaptureSlot(session,link,true, "special", 0).fields;
            foreach (var (field,offset) in new (string,int)[] { ("angle",9),("speed",0x10) })
                FailIf(!fields.TryGetValue(field,out var value) || Convert.ToInt32(value)!=native[0xd000+offset],
                    $"{save.Game}: source room-pack fade retained {field} {value}/{native[0xd000+offset]:x2}.");
            foreach (var (field,address) in new (string,int)[] { ("visible_flags",0xd01a),("collision_type",0xd024),("var33",0xd033) })
                if (retainedRegisterSlots.Single(register=>register.Address==address).Known)
                    FailIf(!fields.TryGetValue(field,out var value) || Convert.ToInt32(value)!=native[address],
                        $"{save.Game}: source room-pack fade lost known {field} {value}/{native[address]:x2}.");
        }
        for (int i = 0; i < 40 && rooms.CurrentRoom.Id != destination; i++)
            fixture.StepHostUpdates(1, input, batched: batched);
        FailIf(rooms.CurrentRoom.Id != destination || session.ObjectPassSuspended,
            $"{save.Game}: destination interactions ran before the loader returned.");
        CheckRetainedAnimation();
        foreach (var register in retainedRegisterSlots)
            FailIf(rooms.RuntimeState.ReadWramByte(register.Address) != native[register.Address],
                $"{save.Game}: cutscene05 must retain physical {register.Address:x4} at reload.");
        FailIf(retainedRegisterSlots[0].Known && !link.NativeLinkVisibilityPublished ||
            retainedRegisterSlots[1].Known && !link.NativeLinkCollisionTypePublished ||
            retainedRegisterSlots[2].Known && !link.NativeWallProbeComparable,
            $"{save.Game}: room-pack reload lost a known retained normal Link register.");
        FailIf(!ages && rooms.RuntimeState.ReadField("wRoomStateModifier") != 2,
            "The staged Horon approach must select the ROM's autumn actor set.");
        fixture.StepHostUpdates(1, input, batched: batched);
        byte playtime = save.ReadField("wPlaytimeCounter");
        Vector2 position = root._scene.Player.PrecisePosition;
        // Independently traced clean ROM cutscene00 first destination updates:
        // Ages $39 and Seasons $c6 each have four cold graphics requests.
        int waits = 0;
        for (; waits < 8 && session.ObjectPassSuspended; waits++)
        {
            fixture.StepHostUpdates(1, input, batched: batched);
            FailIf(save.ReadField("wPlaytimeCounter") != playtime ||
                root._scene.Player.PrecisePosition != position,
                $"{save.Game}: a VBlank continuation dispatched new game input or Link movement.");
        }
        FailIf(waits != 4 || session.ObjectPassSuspended,
            $"{save.Game}: destination object pass yielded {waits} times; native cold request count is 4.");
        fixture.StepHostUpdates(1, Vector2.Zero, batched: batched);
        FailIf(save.ReadField("wPlaytimeCounter") != unchecked((byte)(playtime + 1)),
            $"{save.Game}: the main thread did not resume after the last graphics transfer.");
        // Cold-boot ROM traces: Ages 17422 -> 17450, Seasons 8686 -> 8714.
        // The first pass sees offset $1f; four VBlank continuations consume
        // offsets, but do not count as main updates.
        const int firstMainPassWithClearedPalette = 28;
        for (int visit = 2; visit <= firstMainPassWithClearedPalette; visit++)
        {
            FailIf(!session.Transitions.RoomPackTransitionActive,
                $"{save.Game}: room-pack fade released before native main update {visit}.");
            CheckRetainedAnimation();
            fixture.StepHostUpdates(1, Vector2.Zero, batched: batched);
        }
        FailIf(session.Transitions.RoomPackTransitionActive,
            $"{save.Game}: room-pack fade did not release on native main update {firstMainPassWithClearedPalette}.");
        FailIf(rooms.RuntimeState.ReadWramByte(0xd005) != native[0xd005],
            $"{save.Game}: fade completion must not reset the retained Link substate.");
    }

    [Godot.IgnoreMember]
    private void ValidateSharedOctorokArrivalGraphics()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                bool ages = game == OracleGame.Ages;
                // Staged faded arrival (not a TAS): each selected ROM room admits an Octorok.
                int target = ages ? 0xca : 0xc4;
                var rom = new LinkCollisionRom(game: game);
                rom.Call(0x433a, bank: 0x3f, accumulator: EnemyId.Octorok);
                byte header = rom[0xc200];
                FailIf(header == 0 || EnemyDefinitionDatabase.For(rooms.AssetRoot).GraphicsHeader(EnemyId.Octorok) != header,
                    $"{game}: Octorok graphics must come from the selected ROM enemyData.");
                var fixture = new ApplicationValidationFixture(root);
                var player = root._scene.Player;
                rooms.SaveData.SetGlobalFlag(GlobalFlag.IntroDone);
                for (int visit = 0; visit < 2; visit++)
                {
                    rooms.SaveData.SetGlobalFlag(ages ? AgesGlobalFlag.SuppressEraInfoOnce : 0x2f, true);
                    session.Transitions.ApplyWarpWithDelayedFadeOut(player,
                        new Warp(rooms.ActiveGroup, rooms.CurrentRoom.Id, -1, 0, 0, 0, target, 0x44, 0,
                            WarpDestinationTransition.Basic));
                    fixture.StepHostUpdates((int)RoomTransitionController.DelayedWarpFadeFrames, Vector2.Zero, batched: batched);
                    FailIf(rooms.CurrentRoom.Id != target || session.ObjectPassSuspended,
                        $"{game}: fade load must return before creating an object graphics wait.");
                    fixture.StepHostUpdates(1, Vector2.Zero, batched: batched);
                    FailIf(session.ObjectPassSuspended != (visit == 0),
                        $"{game}: only the first cold Octorok header may suspend the arrival pass.");
                    if (visit == 0)
                    {
                        byte playtime = rooms.SaveData.ReadField("wPlaytimeCounter");
                        var position = player.PrecisePosition;
                        fixture.StepHostUpdates(1, Vector2.Zero, batched: batched);
                        FailIf(session.ObjectPassSuspended || rooms.SaveData.ReadField("wPlaytimeCounter") != playtime ||
                            player.PrecisePosition != position,
                            $"{game}: Octorok transfer must resume its original slot without consuming another update.");
                    }
                    FailIf(!session.Entities.Entities<OctorokCharacter>().Any(actor => actor.Visible),
                        $"{game}: the Octorok did not initialize after its transfer.");
                    fixture.StepHostUpdates(40, Vector2.Zero, batched: batched);
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedZolArrivalGraphics()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        foreach (bool gelFirst in new[] { false, true })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                bool ages = game == OracleGame.Ages;
                // imported red Zols in both rooms; stage the scripted fade independently of portal selection
                int zolRoom = ages ? 0x25 : 0x15, gelRoom = ages ? zolRoom : 0x08;
                var rom = new LinkCollisionRom(game: game);
                rom.Call(0x433a, bank: 0x3f, accumulator: EnemyId.Zol);
                byte header = rom[0xc200];
                rom.Call(0x433a, bank: 0x3f, accumulator: EnemyId.Gel);
                var definitions = EnemyDefinitionDatabase.For(rooms.AssetRoot);
                FailIf(header == 0 || rom[0xc200] != header ||
                    definitions.GraphicsHeader(EnemyId.Zol) != header || definitions.GraphicsHeader(EnemyId.Gel) != header,
                    $"{game}: Gel and Zol must share the original ROM graphics header.");
                var fixture = new ApplicationValidationFixture(root);
                var player = root._scene.Player;
                rooms.SaveData.SetGlobalFlag(GlobalFlag.IntroDone);
                for (int visit = 0; visit < 2; visit++)
                {
                    bool gels = gelFirst && visit == 0;
                    int target = gels ? gelRoom : zolRoom;
                    IEnumerable<EnemyCharacter> Actors() => gels
                        ? session.Entities.Entities<GelCharacter>() : session.Entities.Entities<ZolCharacter>();
                    rooms.SaveData.SetGlobalFlag(ages ? AgesGlobalFlag.SuppressEraInfoOnce : 0x2f, true);
                    session.Transitions.ApplyWarp(player,
                        new Warp(rooms.ActiveGroup, rooms.CurrentRoom.Id, -1, 0, 0, 4, target, 0x58, 0,
                            WarpDestinationTransition.Basic, DirectFadeOut: true));
                    fixture.StepHostUpdates((int)RoomTransitionController.WarpFadeFrames, Vector2.Zero, batched: batched);
                    if (ages && gels)
                    {
                        // Ages produces Gels as split children rather than using the unused placed-Gel data
                        session.Entities.Clear();
                        FailIf(!session.Entities.TryCreateEnemy(new GelSpawn(new(72, 72))),
                            "Ages: could not stage a real split Gel at the first enemy visit.");
                    }
                    FailIf(rooms.ActiveGroup != 4 || rooms.CurrentRoom.Id != target || session.ObjectPassSuspended ||
                        !Actors().Any(actor => actor.InitializationPending),
                        $"{game}: the scripted load must return before any initial enemy dispatch.");
                    FailIf(Actors().Any(actor => actor.Health != 0 || actor.NativeStandardRandom is not null),
                        $"{game}: allocating a Zol or Gel must leave native health and RNG pending until its first update.");
                    fixture.StepHostUpdates(1, Vector2.Zero, batched: batched);
                    FailIf(session.ObjectPassSuspended != (visit == 0),
                        $"{game}: an ordinary scripted fade must wait for a cold header and reuse the graphics when warm.");
                    if (visit == 0)
                    {
                        byte playtime = rooms.SaveData.ReadField("wPlaytimeCounter");
                        var position = player.PrecisePosition;
                        fixture.StepHostUpdates(1, Vector2.Zero, batched: batched);
                        FailIf(session.ObjectPassSuspended || rooms.SaveData.ReadField("wPlaytimeCounter") != playtime ||
                            player.PrecisePosition != position,
                            $"{game}: the transfer resumes the original enemy pass, not another Link update.");
                    }
                    FailIf(!Actors().Any() || Actors().Any(actor => actor.InitializationPending),
                        $"{game}: the destination enemies must finish their first visit.");
                    fixture.StepHostUpdates(40, Vector2.Zero, batched: batched);
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedZolSplitPositionRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var world = session.Entities;
                var room = session.Rooms.CurrentRoom;
                var player = root._scene.Player;
                foreach (Vector2 position in new[] { new Vector2(80.25f, 72.5f), new Vector2(2.75f, 100.125f) })
                {
                    world.Clear();
                    player.WarpTo(new(120, 120));
                    var definition = EnemyDefinitionDatabase.For(room.AssetRoot).Get(EnemyId.Zol, 1);
                    var zol = new ZolCharacter();
                    zol.Initialize(definition, room, position, world.Random);
                    zol.InitializeState();
                    F1Set(zol, "_state", ZolState.RedSplitDelay);
                    F1Set(zol, "_counter2", 1);
                    var source = new EnemyCombatSourceDescriptor(room.AssetRoot, EnemyId.Zol, 1,
                        ObjectCollisionDatabase.For(room.AssetRoot).EnemyMode(EnemyId.Zol), 0, 1, "Native Zol split fixture");
                    var adapter = new ZolRoomEntity(zol, source, world.OnSoundRequested, world);
                    world.EnemySlots.Bind(adapter, 15);
                    world.EnemySlots.PublishPlacedEnabled(15, 1);
                    world.AddEntity(adapter);
                    var native = SharedNativeEnemyReference(session.Rooms, player, EnemyId.Zol);
                    const int parent = 0xdf80;
                    native[parent] = 0x11;
                    native[parent + 1] = EnemyId.Zol;
                    native[parent + 2] = 1;
                    native[parent + 4] = 0x0d;
                    native[parent + 7] = 1;
                    native[parent + 0x29] = (byte)zol.Health;
                    native.Word(parent + 0x0a, (int)(position.Y * 256));
                    native.Word(parent + 0x0c, (int)(position.X * 256));
                    native[0xcdd1] = 1;
                    native[0xcd00] = 1;
                    new ApplicationValidationFixture(root).Step(1, Vector2.Zero, batched: batched,
                        afterUpdate: () => native.AdvanceEnemies(world.FrameCounter));
                    FailIf(native[parent] != 0 || world.EnemySlots.Resolve(15) is ZolRoomEntity ||
                        world.EnemySlots.NativeEnabledKnown(15) || session.Rooms.RuntimeState.ReadWramByte(parent) != native[parent],
                        $"{game}: native split must retire the original parent.");
                    for (int slot = 0; slot < 2; slot++)
                    {
                        int address = 0xd080 + slot * 256;
                        var gel = world.EnemySlots.Resolve(slot)?.Node as GelCharacter;
                        var expected = new Vector2(native.Word(address + 0x0c), native.Word(address + 0x0a)) / 256;
                        FailIf(native[address + 1] != EnemyId.Gel || gel is null || gel.Position != expected,
                            $"{game}: split from {position}, slot {slot} high-byte copy differs, native {expected}, clone {gel?.Position}.");
                        FailIf(!world.EnemySlots.NativeEnabledKnown(slot) ||
                            session.Rooms.RuntimeState.ReadWramByte(address) != native[address] || native[address] != 0x11,
                            $"{game}: child Gel must inherit the parent's actual enabled byte.");
                    }
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedZolAllocationRom()
    {
        ValidateSharedRedZolBodyContactRom();
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, root =>
            {
                var room = root._gameplaySession!.Rooms.CurrentRoom;
                var definitions = EnemyDefinitionDatabase.For(room.AssetRoot);
                bool ages = game == OracleGame.Ages;
                var seed = new OracleRandom().CaptureState() with { Rng1 = 0xca, Rng2 = 0x42 };
                var random = new OracleRandom();
                random.RestoreState(seed);
                var native = new LinkCollisionRom(game: game);
                var properties = ages ? 0xfdd4b : 0xfdd71;
                var graphics = ages ? 0xcc08 : 0xcc07;
                native[graphics] = ValidationRom.LoadCleanUs(game).Span[properties + EnemyId.Zol * 4];
                native[graphics + 1] = 1;
                native[0xff94] = seed.Rng1;
                native[0xff95] = seed.Rng2;
                native[0xcd00] = 8; // native scrolling only admits state zero.
                var actors = new ZolCharacter[2];
                for (int subId = 0; subId < actors.Length; subId++)
                {
                    var position = new Vector2(72 + 16 * subId, 56);
                    int slot = 0xd080 + subId * 256;
                    native[slot] = 1;
                    native[slot + 1] = EnemyId.Zol;
                    native[slot + 2] = (byte)subId;
                    native.Word(slot + 10, (int)position.Y * 256);
                    native.Word(slot + 12, (int)position.X * 256);
                    var actor = actors[subId] = new ZolCharacter();
                    root.AddChild(actor);
                    actor.Initialize(definitions.Get(EnemyId.Zol, subId), room, position, random);
                    FailIf(!actor.InitializationPending || actor.Visible || actor.Health != native[slot + 0x29] ||
                        actor.NativeStandardRandom is not null || random.Calls != seed.Calls,
                        $"{game}: Zol variant {subId} must remain a zero-health pending allocation.");
                }
                native.Call(ages ? 0x2ea5 : 0x2e86, bank: 0, restoresBank: false);
                foreach (var actor in actors) actor.InitializeState();
                var result = random.CaptureState();
                FailIf(result.Rng1 != native[0xff94] || result.Rng2 != native[0xff95] ||
                    result.Calls - seed.Calls != native.RandomUpdates,
                    $"{game}: Zol state-zero common RNG order differs.");
                for (int subId = 0; subId < actors.Length; subId++)
                {
                    int slot = 0xd080 + subId * 256;
                    var actor = actors[subId];
                    FailIf(actor.InitializationPending || actor.Health != native[slot + 0x29] ||
                        actor.NativeStandardRandom != native[slot + 0x3d] ||
                        actor.Visible != ((native[slot + 0x1a] & 0x80) != 0) ||
                        actor.Counter1 != native[slot + 6] ||
                        actor.NativeSpeed != native[slot + 0x10],
                        $"{game}: Zol variant {subId} first native dispatch differs.");
                    actor.InitializeState();
                    actor.Free();
                }
                FailIf(random.Calls != result.Calls,
                    $"{game}: repeating presentation must not rerun native Zol properties.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedRedZolBodyContactRom()
    {
        foreach(var game in new[]{OracleGame.Ages,OracleGame.Seasons})
            WithGameplayCheckpoint(game, (root,batched) =>
            {
                bool ages=game==OracleGame.Ages;
                if(ages) root.LoadDebugRoom(4,0x70);
                else root._seasonsGameplay!.DebugTravel(4,0x38);
                var session=root._gameplaySession!;
                var world=session.Entities;
                var rooms=session.Rooms;
                var room=rooms.CurrentRoom;
                var player=root._scene.Player;
                world.Clear(); player.ClearNativeItemParents();
                for(int y=2;y<=6;y++)
                for(int x=2;x<=8;x++) room.SetPositionTileAndCollision(new(x*16+8,y*16+8),0xa0,0,0);
                player.WarpTo(new(40,72)); player.Face(Vector2I.Right);
                var native=SharedNativeEnemyReference(rooms,player,EnemyId.Zol);
                native[0xcbca]=0; native[0xcd00]=native[0xcdd1]=1;
                native[0xd008]=ObjectDirection.Right; native.InitializeWalkingAnimation();
                native.SetNativeByte(ages?0xcc1b:0xcc1a,0x1a);
                var at=new Vector2(80,72);
                var zol=new ZolCharacter();
                zol.Initialize(EnemyDefinitionDatabase.For(rooms.AssetRoot).Get(EnemyId.Zol,1),room,at,world.Random,session.Sound.PlaySound);
                var source=new EnemyHandlerRegistry(rooms.AssetRoot).ResolveHandler(EnemyId.Zol,1,"zol.s").CombatSource(0,0,"zol.s");
                var adapter=new ZolRoomEntity(zol,source,session.Sound.PlaySound,world);
                world.EnemySlots.Bind(adapter,0); world.AddEntity(adapter);
                const int slot=0xd080;
                native[slot]=1;native[slot+1]=EnemyId.Zol;native[slot+2]=1;
                native.Word(slot+10,(int)at.Y*256);native.Word(slot+12,(int)at.X*256);
                var rng=world.Random.CaptureState();native[0xff94]=rng.Rng1;native[0xff95]=rng.Rng2;
                var app=new ApplicationValidationFixture(root);
                bool hit=false,consumed=false;
                int hpAddress=ages?0xc6aa:0xc6a2;
                for(int update=0;update<70&&!consumed;update++)
                {
                    app.StepLogicalUpdates(1,Vector2.Right,batched:batched);
                    native.UpdateCombatFrame(world.FrameCounter,0x10);
                    bool pending=(native[slot+0x2a]&0x80)!=0;
                    // Managed red states start at $10 to distinguish them from green;
                    // both native variant handlers use $08 as their first active state.
                    int nativeState=(int)zol.State-8;
                    FailIf(zol.NativeHitPending!=pending || nativeState!=native[slot+4] ||
                        zol.Position!=new Vector2(native.Word(slot+12)/256f,native.Word(slot+10)/256f) ||
                        zol.Counter1!=native[slot+6] || player.HealthQuarters!=native.ReadNativeByte(hpAddress),
                        $"{game}: red Zol body contact update {update}: hit {zol.NativeHitPending}/{pending}, state {nativeState}/{native[slot+4]}, position {zol.Position}/{new Vector2(native.Word(slot+12)/256f,native.Word(slot+10)/256f)}, counter {zol.Counter1}/{native[slot+6]}.");
                    consumed=hit&&!pending; hit|=pending;
                }
                FailIf(!hit||!consumed,$"{game}: original red Zol must publish Link contact and continue its native AI on the next visit.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedScrollTreasureGraphicsRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, root =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                var player = root._scene.Player;
                bool ages = game == OracleGame.Ages;
                int group = ages ? 1 : 0, room = ages ? 0x86 : 0xd8;
                int cursor = ages ? 0xcc06 : 0xcc05;
                byte expectedHeader = ages ? (byte)0x79 : (byte)0x5d;
                var destination = rooms.GetRoom(group, room);
                for (int visit = 0; visit < 2; visit++)
                {
                    bool warm = visit != 0;
                    // both fixtures start with no outgoing dynamic slots.
                    world.Clear();
                    world.BeginScreenTransition(group, destination, Vector2.Right * destination.Width, player);
                    rooms.RuntimeState.SetField("wScrollMode", 8);
                    var native = new BraceletRom(destination, player.PrecisePosition, ObjectDirection.Right,
                        session.Inventory.ActiveRing, game: game);
                    native.LoadSave(rooms.SaveData);
                    native.SetNativeByte(ages ? 0xcc2d : 0xcc49, (byte)group);
                    native.SetNativeByte(ages ? 0xcc30 : 0xcc4c, (byte)room);
                    native[0xcd00] = 8;
                    native.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(group, room));

                    // stage a cold cache or the same header already present but unleased.
                    int headers = cursor + 2;
                    for (int address = cursor; address < headers + 16; address++)
                    {
                        byte value = warm && address == headers + 14 ? expectedHeader : (byte)0;
                        native.SetNativeByte(address, value);
                        rooms.RuntimeState.SetWramByte(address, value);
                    }
                    native.AdvanceInteractions(world.FrameCounter);
                    var transfers = new List<byte>();
                    int updatesBefore = world.FrameCounter;
                    using (var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player))
                    {
                        while (pass.MoveNext())
                            transfers.Add(pass.Current);
                    }

                    bool Leased(Func<int, byte> read) => Enumerable.Range(0, 8).Any(slot =>
                        read(headers + slot * 2) == expectedHeader && read(headers + slot * 2 + 1) == 1);
                    bool nativeLeased = Leased(native.ReadNativeByte), cloneLeased = Leased(rooms.RuntimeState.ReadWramByte);
                    var pickup = world.Entities<GroundTreasurePickup>().SingleOrDefault();
                    FailIf(!nativeLeased || !cloneLeased ||
                        transfers.Count(header => header == expectedHeader) != (warm ? 0 : 1) ||
                        world.FrameCounter != updatesBefore || pickup?.State != PickupState.Spawning,
                        $"{game}: {(warm ? "resident" : "cold")} scroll treasure header ${expectedHeader:x2}. " +
                        $"Leased ROM/clone: {nativeLeased}/{cloneLeased}; clone transfers: " +
                        $"{string.Join(",", transfers.Select(header => header.ToString("x2")))}; pickup: {pickup?.State}, " +
                        $"game clock {world.FrameCounter}/{updatesBefore}.");
                    world.FinishScreenTransition();
                }
            });
    }


    [Godot.IgnoreMember]
    private void ValidateSharedSidePlatformGraphicsRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, root =>
            {
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(7, 0x11);
                else root._seasonsGameplay!.DebugTravel(4, 0x3a);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var world = session.Entities;
                var memory = rooms.RuntimeState;
                var player = root._scene.Player;
                var sub = ages ? 0x0e : 0x03;
                var initial = new Vector2(ages ? 0x78 : 0xa0, ages ? 0x58 : 0x98);
                var record = DungeonInteractionDatabase.LoadPlatforms(rooms.AssetRoot)[sub];
                var visual = ages ? new DungeonInteractionVisualDatabase(rooms.AssetRoot).Visual("moving-side-platform")
                    : DungeonInteractionVisual.LoadStandalone(rooms.AssetRoot, "side_platform");
                byte expected = InteractionGraphicsHeaders.For(rooms.AssetRoot).Get(InteractionId.MovingSideScrollPlatform, sub);
                int cursor = ages ? 0xcc06 : 0xcc05, headers = cursor + 2;
                foreach (bool warm in new[] { false, true })
                {
                    world.Clear(); world.RefreshRoomObjectGraphicsOwners();
                    player.WarpTo(new(24, 24));
                    var platform = new MovingSideScrollPlatformRoomEntity(initial, record, visual, memory, world.PlatformRiding);
                    world.AddEntity(platform);
                    var native = new BraceletRom(rooms.CurrentRoom, player.PrecisePosition, 0, 0xff, game: game);
                    int slot = 0xd000 + world.InteractionSlot(platform) * 256 + 0x40;
                    native[slot] = 1;
                    native[slot + 1] = InteractionId.MovingSideScrollPlatform;
                    native[slot + 2] = (byte)sub;
                    native.Word(slot + 0x0a, (int)initial.Y * 256);
                    native.Word(slot + 0x0c, (int)initial.X * 256);
                    for (int address = cursor; address < headers + 16; address++)
                    {
                        byte value = warm && address == headers + 14 ? expected : (byte)0;
                        native.SetNativeByte(address, value);
                        memory.SetWramByte(address, value);
                    }
                    native.AdvanceInteractions(world.FrameCounter);
                    var transfers = new List<byte>();
                    using (var pass = world.RunObjectPass(FixedUpdateClock.UpdateDelta, player, interactionsOnly: true))
                        while (pass.MoveNext()) transfers.Add(pass.Current);
                    FailIf(native[slot + 4] < 8 || platform.UpdatesDuringDialogue ||
                        transfers.Count(header => header == expected) != (warm ? 0 : 1),
                        $"{game}: moving side platform native state zero must transfer only cold graphics.");
                    foreach (int address in new[] { cursor }.Concat(Enumerable.Range(headers, 16)))
                        FailIf(memory.ReadWramByte(address) != native.ReadNativeByte(address),
                            $"{game}: moving side platform {(warm ? "warm" : "cold")} residency byte ${address:x4} differs: " +
                            $"{memory.ReadWramByte(address):x2}/{native.ReadNativeByte(address):x2}.");
                }
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedDynamicEnemyGraphicsRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var memory = rooms.RuntimeState;
                var player = root._scene.Player;
                session.Entities.Clear();
                session.Entities.RefreshRoomObjectGraphicsOwners();
                int cursor = game == OracleGame.Ages ? 0xcc06 : 0xcc05;
                int headers = cursor + 2;
                var native = new BraceletRom(rooms.CurrentRoom, player.PrecisePosition, 0, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                memory.SetWramByte(cursor, 0);
                native.SetNativeByte(cursor, 0);
                for (int i = 0; i < 16; i++)
                {
                    memory.SetWramByte(headers + i, 0);
                    native.SetNativeByte(headers + i, 0);
                }
                // both originals execute the common enemy state-zero loader,
                // using their own ROM enemy data and VRAM slots.
                int[] ids = [EnemyId.Octorok, EnemyId.ArrowMoblin];
                for (int i = 0; i < ids.Length; i++)
                {
                    int slot = 0xd080 + i * 0x100;
                    native[slot] = 3;
                    native[slot + 1] = (byte)ids[i];
                    native[slot + 2] = (byte)(game == OracleGame.Seasons && i == 0 ? 3 : 0);
                    native.Word(slot + 0x0a, 72 * 256);
                    native.Word(slot + 0x0c, (72 + i * 16) * 256);
                }
                native.AdvanceEnemies(session.Entities.FrameCounter);
                byte first = native.ReadNativeByte(headers), second = native.ReadNativeByte(headers + 2);
                var definitions = EnemyDefinitionDatabase.For(rooms.AssetRoot);
                FailIf(first == 0 || second == 0 || first == second ||
                    first != definitions.GraphicsHeader(ids[0]) || second != definitions.GraphicsHeader(ids[1]),
                    $"{game}: native dynamic enemy graphics differed from imported headers.");
                string stream = game == OracleGame.Ages ? "group0Map94ObjectData" : "objectData7e4a";
                var fixture = new ApplicationValidationFixture(root);
                for (int visit = 0; visit < 2; visit++)
                {
                    session.Entities.ParseNativeObjectStream(stream, EnemyPlacementContext.Unrestricted);
                    fixture.StepHostUpdates(1, Vector2.Zero, batched: batched);
                    if (visit == 0)
                    {
                        FailIf(!session.ObjectPassSuspended || memory.ReadWramByte(headers) != first,
                            $"{game}: cold Octorok must suspend its ordinary state-zero visit.");
                        byte playtime = rooms.SaveData.ReadField("wPlaytimeCounter");
                        fixture.StepHostUpdates(1, Vector2.Zero, batched: batched);
                        FailIf(!session.ObjectPassSuspended || memory.ReadWramByte(headers + 2) != second ||
                            rooms.SaveData.ReadField("wPlaytimeCounter") != playtime,
                            $"{game}: cold Moblin must suspend the same visit after Octorok.");
                        fixture.StepHostUpdates(1, Vector2.Zero, batched: batched);
                        FailIf(session.ObjectPassSuspended || rooms.SaveData.ReadField("wPlaytimeCounter") != playtime,
                            $"{game}: both transfers must finish one logical visit.");
                    }
                    else FailIf(session.ObjectPassSuspended,
                        $"{game}: resident dynamic enemies must not repeat transfers.");
                    FailIf(!session.Entities.Entities<OctorokCharacter>().Any(actor => actor.Visible) ||
                        !session.Entities.Entities<ArrowMoblinCharacter>().Any(actor => actor.Visible),
                        $"{game}: dynamically placed enemies must initialize after transfers.");
                    session.Entities.Clear();
                    session.Entities.RefreshRoomObjectGraphicsOwners();
                }

                // A gameplay fixture consumes the two VBlanks without sampling
                // a new input or calling its logical observer an extra time.
                session.Entities.ObjectGraphics.ClearResidentHeaders();
                memory.SetWramByte(cursor, 0);
                session.Entities.ParseNativeObjectStream(stream, EnemyPlacementContext.Unrestricted);
                long hostStart = fixture.UpdateCount;
                int completed = 0;
                fixture.Step(1, Vector2.Zero, batched: batched, afterUpdate: () => completed++);
                FailIf(completed != 1 || fixture.UpdateCount - hostStart != 3 || session.ObjectPassSuspended,
                    $"{game}: one fixture game update must finish its two native graphics continuations.");
            });
    }

    [Godot.IgnoreMember]
    private void ValidateSharedDynamicSparkleGraphicsRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var memory = rooms.RuntimeState;
                var player = root._scene.Player;
                session.Entities.Clear();
                // Stage an isolated state-zero sparkle in the live object
                // pass; the visual and subtype are the imported owl effect.
                var record = new OwlStatueDatabase(rooms.AssetRoot).Record(game == OracleGame.Ages ? 0 : 0x0d);
                const int interaction = 0x84;
                int cursor = game == OracleGame.Ages ? 0xcc06 : 0xcc05;
                int headers = cursor + 2;
                var native = new BraceletRom(rooms.CurrentRoom, player.PrecisePosition, 0, 0xff, game: game);
                native.LoadSave(rooms.SaveData);
                memory.SetWramByte(cursor, 0);
                native.SetNativeByte(cursor, 0);
                for (int i = 0; i < 16; i++)
                {
                    memory.SetWramByte(headers + i, 0);
                    native.SetNativeByte(headers + i, 0);
                }
                const int slot = 0xd240;
                native[slot] = 1;
                native[slot + 1] = interaction;
                native[slot + 2] = checked((byte)record.SparkleSubId);
                native[slot + 0x0b] = native[slot + 0x0d] = 72;
                native.AdvanceInteractions(session.Entities.FrameCounter);
                byte expected = native.ReadNativeByte(headers);
                FailIf(expected == 0 || native.ReadNativeByte(headers + 1) != 1 ||
                    expected != InteractionGraphicsHeaders.For(rooms.AssetRoot).Get(interaction, record.SparkleSubId),
                    $"{game}: native sparkle state zero did not request the imported header.");
                Node2D Spawn() => session.Entities.TryCreateInteraction(new InteractionSparkleSpawn(new(72, 72), 0,
                    record.Sparkle, record.SparkleSubId)) ?? throw new InvalidOperationException("Sparkle allocation failed.");
                var fixture = new ApplicationValidationFixture(root);
                var first = Spawn();
                fixture.StepHostUpdates(1, Vector2.Zero, batched: batched);
                FailIf(!session.ObjectPassSuspended || first.Visible || memory.ReadWramByte(headers) != expected,
                    $"{game}: cold dynamic sparkle must suspend before its state-zero presentation.");
                byte playtime = rooms.SaveData.ReadField("wPlaytimeCounter");
                fixture.StepHostUpdates(1, Vector2.Zero, batched: batched);
                FailIf(session.ObjectPassSuspended || !first.Visible || memory.ReadWramByte(headers + 1) != 1 ||
                    rooms.SaveData.ReadField("wPlaytimeCounter") != playtime,
                    $"{game}: resume must complete the original object pass without new input.");
                if (game == OracleGame.Ages && record.SparkleSubId == 0)
                {
                    var captured = TasObjectSlots.CaptureSlot(session, player, true, "interaction", session.Entities.InteractionSlot(first));
                    foreach (var (field, offset) in new (string, int)[]
                    {
                        ("enabled",0), ("id",1), ("subid",2), ("state",4), ("var03",3),
                        ("visible_flags",0x1a), ("anim_counter",0x20), ("anim_parameter",0x21), ("oam_flags",0x1c)
                    })
                        FailIf(!captured.fields.TryGetValue(field, out var value) || Convert.ToInt32(value) != native[slot + offset],
                            $"Ages owl sparkle actual {field} {value}/{native[slot + offset]} differs.");
                    FailIf(!captured.fields.TryGetValue("sprite_tile_offset", out var tile) ||
                        Convert.ToInt32(tile) != (native[slot + 0x1d] & 31),
                        "Ages owl sparkle real relative sprite tile selection differs.");
                }
                var second = Spawn();
                fixture.StepHostUpdates(1, Vector2.Zero, batched: batched);
                FailIf(session.ObjectPassSuspended || !second.Visible || memory.ReadWramByte(headers) != expected,
                    $"{game}: resident dynamic sparkle must start without another graphics transfer.");
            });
    }
}
