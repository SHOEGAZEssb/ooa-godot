namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedMoldormRom() => CompareDungeonEnemy(EnemyId.Moldorm);
    private void ValidateSharedWhispRom() => CompareDungeonEnemy(EnemyId.Whisp);
    private void ValidateSharedPeahatRom() => CompareDungeonEnemy(EnemyId.Peahat);
    private void ValidateSharedArmMimicRom() => CompareDungeonEnemy(EnemyId.ArmMimic);

    private void ValidateSharedArmMimicScrollRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
            CheckDungeonScroll(root, batched, 4, 0x49, 0x4a, EnemyId.ArmMimic, EnemyId.Whisp, 3, 1, 5));
        WithGameplayCheckpoint(OracleGame.Ages, (root, batched) =>
            CheckDungeonScroll(root, batched, 4, 0x59, 0x58, EnemyId.ArmMimic, EnemyId.Moldorm, 2, 2, 9));
    }

    private void ValidateSharedEnemyScrollOrderRom()
    {
        WithGameplayCheckpoint(OracleGame.Ages, (root, batched) =>
            CheckDungeonScroll(root, batched, 5, 0x22, 0x23, EnemyId.WaterTektite, EnemyId.Whisp, 3, 2, 10));
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
            CheckDungeonScroll(root, batched, 4, 0x57, 0x56, EnemyId.Moldorm, EnemyId.Moldorm, 2, 0, 7));
    }

    private static void CheckDungeonScroll(FrontendValidationRoot root, bool batched, int group, int source,
        int destination, int firstId, int secondId, int firstCount, int secondCount, int firstDraws)
    {
        var game = root._gameplaySession!.Rooms.SaveData.Game;
        bool ages = game == OracleGame.Ages;
        if (ages) root.LoadDebugRoom(group, source);
        else root._seasonsGameplay!.DebugTravel(group, source);
        var session = root._gameplaySession!;
        var rooms = session.Rooms;
        var entities = session.Entities;
        var link = root._scene.Player;
        var direction = source > destination ? Vector2I.Left : Vector2I.Right;
        string context = $"{game} ${group}:{destination:x2} enemy scroll, batched={batched}";
        FailIf(!rooms.TryGetNeighbor(direction, out int neighbor) || neighbor != destination,
            $"{context}: unexpected floor neighbor ${neighbor:x2}.");

        // Isolate incoming slots. Use the actual dungeon object pointers and
        // seed before generating the placement buffer in either implementation.
        entities.Clear();
        link.WarpTo(direction == Vector2I.Left ? new(6, 88) : new(234, 104));
        link.Face(direction);
        var native = SharedNativeEnemyReference(rooms, link, firstId);
        int properties = ages ? 0xfdd4b : 0xfdd71;
        if (secondId != firstId)
            native.SetResidentObjectGraphics(2, ValidationRom.LoadCleanUs(game).Span[properties + secondId * 4]);
        var seed = entities.Random.CaptureState() with { Rng1 = 0x15, Rng2 = 0x13 };
        entities.Random.RestoreState(seed);
        native[0xff94] = seed.Rng1;
        native[0xff95] = seed.Rng2;
        session.Transitions.BeginValidationScroll(link, direction, destination);
        native.BeginScroll();
        native.CopyRoom(rooms.CurrentRoom);
        native[0xcc30] = (byte)destination;
        native[0xcc39] = (byte)rooms.CurrentDungeonIndex;
        if (ages) native[0xcc05] = 2; // Enable ordinary object pointers.
        native[0xcd02] = native[0xd008] = (byte)CarriedObjectMotion.DirectionIndex(direction);
        native.GeneratePlacementBuffer();
        native.ParseObjectAddress(NativeObjectStreamDatabase.For(rooms.AssetRoot).Root(group, destination));
        int beforePreload = native.RandomCalls;
        int tick = 0;
        Compare();
        new ApplicationValidationFixture(root).Step(3, Vector2.Zero, batched: batched, afterUpdate: () =>
        {
            tick++;
            native.AdvanceEnemies(entities.FrameCounter);
            Compare();
        });

        void Compare()
        {
            var rng = entities.Random.CaptureState();
            FailIf(!session.Transitions.ScrollActive || rng.Calls - seed.Calls != native.RandomCalls ||
                rng.Rng1 != native[0xff94] || rng.Rng2 != native[0xff95],
                $"{context} update {tick}: RNG draws {rng.Calls - seed.Calls}/{native.RandomCalls}, " +
                $"bytes ${rng.Rng1:x2},${rng.Rng2:x2}/${native[0xff94]:x2},${native[0xff95]:x2}.");
            int first = 0, second = 0;
            for (int slot = 0; slot < EnemySlotPool.Capacity; slot++)
            {
                int at = 0xd080 + slot * 256;
                var actor = entities.EnemySlots.Resolve(slot)?.Node;
                string where = $"{context} update {tick} slot ${slot:x2}";
                FailIf((actor is null) != (native[at] == 0), $"{where}: allocation differs.");
                if (actor is null) continue;
                int state = native[at + 4];
                var position = new Vector2(native[at + 13], native[at + 11]);
                FailIf(actor.Position != position, $"{where}: position {actor.Position}/{position}.");
                switch (actor)
                {
                    case WaterTektiteCharacter swimmer:
                        first++;
                        FailIf(native[at + 1] != EnemyId.WaterTektite || swimmer.State != state ||
                            swimmer.Angle != native[at + 9] || swimmer.Counter != native[at + 6],
                            $"{where}: swimmer state {swimmer.State}/{state}, angle {swimmer.Angle}/{native[at + 9]}.");
                        break;
                    case ArmMimicCharacter mimic:
                        first++;
                        FailIf(native[at + 1] != EnemyId.ArmMimic || mimic.Initialized != (state == 8) ||
                            mimic.Visible != mimic.Initialized || mimic.Direction != native[at + 0x30],
                            $"{where}: mimic state {state}, direction {mimic.Direction}/{native[at + 0x30]}.");
                        break;
                    case WhispCharacter whisp:
                        // In Seasons the Whisp takes var3d and its angle before
                        // the three mimics. An early mimic draw changes the angle.
                        second++;
                        FailIf(native[at + 1] != EnemyId.Whisp || whisp.Initialized != (state == 8) ||
                            whisp.Angle != native[at + 9], $"{where}: Whisp angle {whisp.Angle}/{native[at + 9]}.");
                        break;
                    case MoldormSpawnerCharacter spawner:
                        if (firstId == EnemyId.Moldorm) first++; else second++;
                        FailIf(native[at + 1] != EnemyId.Moldorm || spawner.State != state, $"{where}: Moldorm spawner state {state}.");
                        break;
                    case MoldormCharacter head:
                        if (firstId == EnemyId.Moldorm) first++; else second++;
                        FailIf(native[at + 1] != EnemyId.Moldorm || native[at + 2] != 1 || head.State != state, $"{where}: Moldorm head state {head.State}/{state}.");
                        break;
                    case MoldormTailCharacter tail:
                        FailIf(tail.SubId != native[at + 2] || tail.State != state, $"{where}: Moldorm tail state {tail.State}/{state}.");
                        break;
                    default: throw new InvalidOperationException($"{where}: unexpected {actor.GetType().Name}.");
                }
            }
            // The second Moldorm head takes a page already visited in this pass.
            int expected = tick == 0 ? 0 : firstDraws + (tick >= 2 && secondId == EnemyId.Moldorm ? 1 : 0);
            FailIf(first != firstCount || second != secondCount ||
                native.RandomCalls - beforePreload != expected,
                $"{context} update {tick}: counts {first}/{second}, expected {expected} initialization draws, " +
                $"got {native.RandomCalls - beforePreload}.");
        }
    }

    private void CompareDungeonEnemy(byte id)
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) => CheckDungeonEnemy(root, game, batched, id));
    }

    private static void CheckDungeonEnemy(FrontendValidationRoot root, OracleGame game, bool batched, byte id)
    {
        if (game == OracleGame.Ages) root.LoadDebugRoom(4, 0x91);
        else root._seasonsGameplay!.DebugTravel(4, id switch
        {
            EnemyId.Moldorm => 0x56, EnemyId.Peahat => 0x57, _ => 0x4a
        });
        var rooms = root._gameplaySession!.Rooms;
        var entities = root._gameplaySession.Entities;
        var room = rooms.CurrentRoom;
        var link = root._scene.Player;
        var app = new ApplicationValidationFixture(root);
        entities.Clear();
        entities.AddEntity(new ProjectileMotionContactSuppression());
        EnemyPlacementReservations.BeginRoomParse(rooms.RuntimeState);
        link.WarpTo(new(120, 136));
        string context = $"{game} ENEMY ${id:x2}:$00 batched={batched}";
        var seed = entities.Random.CaptureState();
        var native = SharedNativeEnemyReference(rooms, link, id);
        native[0xff94] = seed.Rng1;
        native[0xff95] = seed.Rng2;

        // both $4:56 spawners must be live before either runs. The second
        // head can reuse the first spawner's earlier page and miss this pass.
        // Isolate each other species at a fixed placement for motion tests.
        (byte Y, byte X)[] placements = id == EnemyId.Moldorm ? [(0x68, 0x78), (0x58, 0x98)] : [(0x58, 0x78)];
        List<byte> stream = [0xf7, 0];
        foreach (var (y, x) in placements)
        {
            stream.AddRange([id, 0, y, x]);
            var source = new RoomObjectRecord(rooms.ActiveGroup, room.Id, 0, RoomObjectKind.FixedEnemy,
                id, 0, 0, 1, y, x, room.GetPackedPosition(new(x, y)), 0xff) { SourceOverride = context };
            foreach (var actor in entities.PlaceRoomObject(source, room, EnemyPlacementContext.Unrestricted))
                entities.AddEntity(actor);
        }
        stream.Add(0xff);
        native.ParseObjectStream(stream.ToArray());
        const int first = 0xd080, pageSize = 0x100;
        int tick = 0, movingTails = 0, initialAngle = 0;
        bool turned = false, landed = false;
        void CompareSlots()
        {
            var rng = entities.Random.CaptureState();
            FailIf(entities.RoomEnemyCount != native[0xcdd1] || rng.Rng1 != native[0xff94] ||
                rng.Rng2 != native[0xff95] || rng.Calls - seed.Calls != native.RandomCalls,
                $"{context} update {tick}: count {entities.RoomEnemyCount}/{native[0xcdd1]}, " +
                $"RNG calls {rng.Calls - seed.Calls}/{native.RandomCalls}.");
            for (int slot = 0; slot < EnemySlotPool.Capacity; slot++)
            {
                int at = first + slot * pageSize;
                var actor = entities.EnemySlots.Resolve(slot)?.Node;
                string where = $"{context} update {tick} slot ${slot:x2}";
                FailIf((actor is null) != (native[at] == 0), $"{where}: allocation differs.");
                if (actor is null) continue;
                int state = native[at + 4], angle = native[at + 9], counter = native[at + 6];
                var expected = new Vector2(native.Word(at + 12) / 256f, native.Word(at + 10) / 256f);
                var actual = actor.Position;
                int sub = 0;
                if (tick != 0)
                {
                    switch (actor)
                    {
                        case MoldormCharacter head:
                            sub = 1;
                            actual = SomariaPrivate<Vector2>(head, "_preciseHeadPosition");
                            FailIf(head.NativeSlot != slot || head.Record.AssetRoot != rooms.AssetRoot ||
                                head.Tail1Slot != native[at + 0x30] - (first >> 8) ||
                                head.Tail2Slot != native[at + 0x31] - (first >> 8) ||
                                head.State != state || head.TurnCounter != counter || head.Angle != angle ||
                                state == 9 && head.AngularSpeed != unchecked((sbyte)native[at + 0x33]),
                                $"{where}: head links {head.Tail1Slot}/{head.Tail2Slot}, state {head.State}/{state}, " +
                                $"counter {head.TurnCounter}/{counter}, angle {head.Angle}/{angle}.");
                            break;
                        case MoldormTailCharacter tail:
                            sub = tail.SubId;
                            FailIf(tail.NativeSlot != slot || tail.Record.AssetRoot != rooms.AssetRoot ||
                                native.Word(at + 0x16) != first + pageSize * tail.ParentSlot || tail.State != state ||
                                SomariaPrivate<int>(tail, "_index") != native[at + 0x30],
                                $"{where}: tail {sub} parent {tail.ParentSlot}/${native.Word(at + 0x16):x4}, state {tail.State}/{state}.");
                            if (state == 9)
                            {
                                var offsets = SomariaPrivate<byte[]>(tail, "_offsets");
                                for (int i = 0; i < offsets.Length; i++)
                                    FailIf(offsets[i] != native[at + 0x33 + i], $"{where}: tail {sub} buffer byte {i} differs.");
                                if (expected != new Vector2(120, 104) && expected != new Vector2(152, 88))
                                    movingTails |= 1 << slot;
                            }
                            break;
                        case WhispCharacter whisp:
                            FailIf(whisp.Record.AssetRoot != rooms.AssetRoot || whisp.TransformationState != state ||
                                whisp.Angle != angle || whisp.Counter1 != counter, $"{where}: Whisp state {state}, angle {whisp.Angle}/{angle}.");
                            if (tick == 1) initialAngle = angle;
                            turned |= angle != initialAngle;
                            break;
                        case PeahatCharacter peahat:
                            FailIf(peahat.Record.AssetRoot != rooms.AssetRoot || (int)peahat.State != state ||
                                peahat.Counter != counter || peahat.ZHigh != unchecked((sbyte)native[at + 15]) ||
                                peahat.CollisionMode != (native[at + 0x25] & 0x7f) ||
                                SomariaPrivate<int>(peahat, "_angle") != angle ||
                                // state8 writes the first actual speed on takeoff.
                                tick > 1 && SomariaPrivate<int>(peahat, "_speedRaw") != native[at + 16],
                                $"{where}: Peahat state {(int)peahat.State}/{state}, counter {peahat.Counter}/{counter}, " +
                                $"height {peahat.ZHigh}/{unchecked((sbyte)native[at + 15])}, mode {peahat.CollisionMode}/{native[at+0x25] & 0x7f}, " +
                                $"angle {SomariaPrivate<int>(peahat, "_angle")}/{angle}, speed {SomariaPrivate<int>(peahat, "_speedRaw")}/{native[at + 16]}.");
                            landed |= tick > 1 && peahat.State == PeahatState.Stationary;
                            break;
                        case ArmMimicCharacter mimic:
                            FailIf(mimic.Record.AssetRoot != rooms.AssetRoot || !mimic.Initialized || state != 8 ||
                                mimic.Direction != native[at + 0x30] || tick > 1 && mimic.Angle != angle,
                                $"{where}: mimic direction {mimic.Direction}/{native[at + 0x30]}, angle {mimic.Angle}/{angle}.");
                            break;
                        default: throw new InvalidOperationException($"{where}: unexpected {actor.GetType().Name}.");
                    }
                }
                FailIf(native[at + 1] != id || native[at + 2] != sub || actual != expected,
                    $"{where}: subid {sub}/{native[at + 2]}, position {actual}/{expected}.");
            }
        }

        CompareSlots();
        void Step(int count, Vector2 direction) => app.Step(count, direction, batched: batched, afterUpdate: () =>
        {
            tick++;
            if (id == EnemyId.ArmMimic)
            {
                native.SetNativeByte(rooms.RuntimeState.FieldAddress("wLinkAngle"), (byte)link.LinkMovementAngle);
                native[0xd008] = (byte)CarriedObjectMotion.DirectionIndex(link.FacingVector);
            }
            native.AdvanceEnemies(entities.FrameCounter);
            CompareSlots();
        });
        if (id == EnemyId.ArmMimic)
        {
            foreach (var direction in new[] { Vector2.Left, Vector2.Up, Vector2.Zero, Vector2.Right, Vector2.Down })
                Step(12, direction);
        }
        else
        {
            // a zero flight counter wraps through all 256 updates before landing.
            const int longestFlight = 2 + 127 + 256 + 128;
            Step(id == EnemyId.Peahat ? longestFlight + 1 : 160, Vector2.Zero);
        }
        FailIf(id == EnemyId.Moldorm && System.Numerics.BitOperations.PopCount((uint)movingTails) != 4 ||
            id == EnemyId.Peahat && !landed || id == EnemyId.Whisp && !turned,
            $"{context}: expected all four tails to move, a complete Peahat flight or a Whisp bounce.");
    }
}
