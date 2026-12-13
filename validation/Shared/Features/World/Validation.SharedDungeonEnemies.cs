namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedMoldormRom() => CompareDungeonEnemy(EnemyId.Moldorm);
    private void ValidateSharedWhispRom() => CompareDungeonEnemy(EnemyId.Whisp);
    private void ValidateSharedPeahatRom() => CompareDungeonEnemy(EnemyId.Peahat);
    private void ValidateSharedArmMimicRom() => CompareDungeonEnemy(EnemyId.ArmMimic);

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

        // Both $4:56 spawners must be live before either runs. The second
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
            // A zero flight counter wraps through all 256 updates before landing.
            const int longestFlight = 2 + 127 + 256 + 128;
            Step(id == EnemyId.Peahat ? longestFlight + 1 : 160, Vector2.Zero);
        }
        FailIf(id == EnemyId.Moldorm && System.Numerics.BitOperations.PopCount((uint)movingTails) != 4 ||
            id == EnemyId.Peahat && !landed || id == EnemyId.Whisp && !turned,
            $"{context}: expected all four tails to move, a complete Peahat flight or a Whisp bounce.");
    }
}
