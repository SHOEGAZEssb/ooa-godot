namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsHoronPackArrivalGraphics() =>
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            const int source = 0xc4, destination = 0xc5, spring = 0, winter = 3;
            const int graphicsCursor = 0xcc05, graphicsSlots = 0xcc07, bannerSuppression = 0x2f;
            const int frozenMainPasses = 30, expectedTransfers = 2;
            var session = root._seasonsGameplay!;
            var memory = session.Memory;
            var player = session.Link;
            session.Save.SetGlobalFlag(GlobalFlag.IntroDone);
            session.Save.SetGlobalFlag(SeasonsGlobalFlag.SeasonAlwaysSpring);
            session.Save.SetGlobalFlag(SeasonsGlobalFlag.ImpaAskedToSaveZelda);
            session.LoadRoom(source, winter);
            session.Save.SetGlobalFlag(bannerSuppression, false);
            player.WarpTo(new(152 + 225 / 256f, 58 + 187 / 256f));
            player.Face(Vector2I.Right);
            var app = new ApplicationValidationFixture(root);
            for (int i = 0; i < 8 && !session.Transitions.IsTransitioning; i++)
                app.StepHostUpdates(1, Vector2.Right, batched: batched);
            FailIf(!session.Transitions.RoomPackTransitionActive ||
                session.Transitions.NativeSelectedRoomId != destination,
                "The $0:c4 east edge must select the $0:c5 room-pack fade.");
            for (int i = 0; i < 40 && session.Room.Id != destination; i++)
                app.StepHostUpdates(1, Vector2.Right, batched: batched);
            FailIf(session.Room.Id != destination || memory.ReadField("wRoomStateModifier") != spring,
                "The fixture must reach the spring $0:c5 destination before its first object pass.");

            // clean US Seasons TAS, at entry to update 12979. The farmer's
            // cold $35 replaces $55; the boy reuses $31; the banner reloads $55.
            byte[] nativeCache = [0x55,0, 0x31,0, 0x37,0, 0x46,0, 0x3d,0, 0x74,0, 0x84,0, 0x7d,0];
            memory.SetWramByte(graphicsCursor, 0);
            for (int i = 0; i < nativeCache.Length; i++)
                memory.SetWramByte(graphicsSlots + i, nativeCache[i]);
            var arrival = player.PrecisePosition;
            int suspended = 0;
            for (int pass = 0; pass < frozenMainPasses; pass++)
            {
                app.StepHostUpdates(1, Vector2.Right, batched: batched);
                for (int vblank = 0; vblank <= expectedTransfers && root._gameplaySession!.ObjectPassSuspended; vblank++)
                {
                    suspended++;
                    app.StepHostUpdates(1, Vector2.Right, batched: batched);
                }
                FailIf(root._gameplaySession!.ObjectPassSuspended || player.PrecisePosition != arrival,
                    $"The room-pack fade must resume its object pass without moving Link (pass {pass + 1}).");
            }
            FailIf(suspended != expectedTransfers || memory.ReadWramByte(graphicsSlots) != 0x35 ||
                memory.ReadWramByte(graphicsSlots + 4) != 0x55,
                $"Expected cold farmer and banner uploads and a warm boy header; observed {suspended} transfers.");
            app.StepHostUpdates(1, Vector2.Right, batched: batched);
            FailIf(session.Transitions.IsTransitioning || player.PrecisePosition != arrival + Vector2.Right,
                "Held Right must move Link on the first update after the palette clears.");
        });

    [Godot.IgnoreMember]
    private void ValidateSeasonsHoronSouthPackArrivalGraphics() =>
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            const int source = 0xb6, destination = 0xc6, spring = 0, winter = 3;
            const int graphicsCursor = 0xcc05, graphicsSlots = 0xcc07, bannerSuppression = 0x2f;
            var session = root._seasonsGameplay!;
            var memory = session.Memory;
            var player = session.Link;
            session.Save.SetGlobalFlag(GlobalFlag.IntroDone);
            session.Save.SetGlobalFlag(SeasonsGlobalFlag.SeasonAlwaysSpring);
            session.Inventory.GiveTreasure(TreasureId.Essence, 0);
            session.LoadRoom(source, winter);
            session.Save.SetGlobalFlag(bannerSuppression, false);
            player.WarpTo(new(24035 / 256f, 30739 / 256f));
            player.Face(Vector2I.Down);
            var app = new ApplicationValidationFixture(root);
            for (int i = 0; i < 8 && !session.Transitions.IsTransitioning; i++)
                app.StepHostUpdates(1, Vector2.Down, batched: batched);
            FailIf(!session.Transitions.RoomPackTransitionActive ||
                session.Transitions.NativeSelectedRoomId != destination,
                "The $0:b6 south edge must enter the $0:c6 spring room pack.");
            for (int i = 0; i < 40 && session.Room.Id != destination; i++)
                app.StepHostUpdates(1, Vector2.Down, batched: batched);
            FailIf(session.Room.Id != destination || memory.ReadField("wRoomStateModifier") != spring,
                "The fixture must reach the spring room before its first object pass.");

            // Published clean-US Seasons replay, before/after update 30345.
            // Warm flower/banner, cold boy/fickle man/old man/Impa/bird.
            // The latter three still acquire leases before their own deletion gates.
            byte[] before = [0x8f,0, 0x5d,0, 0x62,0, 0x5b,0, 0x55,0, 0x51,0, 0x74,0, 0x0f,0];
            byte[] after = [0x35,1, 0x37,0, 0x0f,0, 0x46,0, 0x55,1, 0x51,1, 0x74,0, 0x31,1];
            memory.SetWramByte(graphicsCursor, 7);
            for (int i = 0; i < before.Length; i++) memory.SetWramByte(graphicsSlots + i, before[i]);
            var arrival = player.PrecisePosition;
            const int expectedTransfers = 5, frozenMainPasses = 27;
            int suspended = 0;
            for (int pass = 0; pass < frozenMainPasses; pass++)
            {
                app.StepHostUpdates(1, Vector2.Down, batched: batched);
                for (int vblank = 0; vblank <= expectedTransfers && root._gameplaySession!.ObjectPassSuspended; vblank++)
                {
                    suspended++;
                    app.StepHostUpdates(1, Vector2.Down, batched: batched);
                }
                FailIf(root._gameplaySession!.ObjectPassSuspended || player.PrecisePosition != arrival,
                    $"South Horon pack must stay frozen until native palette release (pass {pass + 1}).");
                if (pass == 0)
                {
                    var actual = Enumerable.Range(0, after.Length).Select(i => memory.ReadWramByte(graphicsSlots + i)).ToArray();
                    FailIf(!actual.SequenceEqual(after) ||
                        memory.ReadWramByte(graphicsCursor) != 3 || suspended != expectedTransfers,
                        $"Native graphics sequence differs: {Convert.ToHexString(actual)} / {Convert.ToHexString(after)}, {suspended} transfers.");
                }
            }
            app.StepHostUpdates(1, Vector2.Down, batched: batched);
            FailIf(session.Transitions.IsTransitioning || player.PrecisePosition != arrival + Vector2.Down,
                "Held Down must move Link on the native first unfrozen update.");
        });

    [Godot.IgnoreMember]
    private void ValidateSeasonsEastHoronPackArrivalGraphics() =>
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            const int source = 0xe9, destination = 0xea, spring = 0, autumn = 2;
            const int graphicsCursor = 0xcc05, graphicsSlots = 0xcc07;
            var session = root._seasonsGameplay!;
            var memory = session.Memory;
            var player = session.Link;
            session.Save.SetGlobalFlag(GlobalFlag.IntroDone);
            session.Save.SetGlobalFlag(SeasonsGlobalFlag.SeasonAlwaysSpring, false);
            session.Inventory.GiveTreasure(TreasureId.Essence, 0);
            session.LoadRoom(source, spring);
            session.Save.SetGlobalFlag(0x2f, false);
            player.WarpTo(new(39226 / 256f, 16490 / 256f));
            player.Face(Vector2I.Right);
            var random = session.Entities.Random;
            random.RestoreState(random.CaptureState() with { Rng1 = 0x81, Rng2 = 0x1a });
            var app = new ApplicationValidationFixture(root);
            for (int i = 0; i < 8 && !session.Transitions.IsTransitioning; i++)
                app.StepLogicalUpdates(1, Vector2.Right, batched: batched);
            FailIf(!session.Transitions.RoomPackTransitionActive ||
                session.Transitions.NativeSelectedRoomId != destination,
                "The Horon east edge must select the autumn $0:ea room pack.");
            for (int i = 0; i < 40 && session.Room.Id != destination; i++)
                app.StepHostUpdates(1, Vector2.Right, batched: batched);
            FailIf(session.Room.Id != destination || memory.ReadField("wRoomStateModifier") != autumn,
                "The room pack must reach the native autumn destination before its first object pass.");
            // Published clean-US Seasons replay before and after the first object
            // pass 31654: warm Octorok $74, cold wooden tunnel $56 and banner $55.
            byte[] before = [0x5c,0, 0x37,0, 0x0f,0, 0x32,0, 0x38,0, 0x3f,0, 0x74,0, 0x31,0];
            byte[] after = [0x56,1, 0x55,1, 0x0f,0, 0x32,0, 0x38,0, 0x3f,0, 0x74,1, 0x31,0];
            memory.SetWramByte(graphicsCursor, 0);
            for (int i = 0; i < before.Length; i++) memory.SetWramByte(graphicsSlots + i, before[i]);
            var arrival = player.PrecisePosition;
            int suspended = 0;
            const int expectedTransfers = 2, frozenMainPasses = 30;
            for (int pass = 0; pass < frozenMainPasses; pass++)
            {
                app.StepHostUpdates(1, Vector2.Right, batched: batched);
                for (int vblank = 0; vblank <= expectedTransfers && root._gameplaySession!.ObjectPassSuspended; vblank++)
                {
                    suspended++;
                    app.StepHostUpdates(1, Vector2.Right, batched: batched);
                }
                FailIf(root._gameplaySession!.ObjectPassSuspended || player.PrecisePosition != arrival,
                    $"East Horon pack must stay frozen until native palette release (pass {pass + 1}).");
                if (pass == 0)
                {
                    var actual = Enumerable.Range(0, after.Length).Select(i => memory.ReadWramByte(graphicsSlots + i)).ToArray();
                    FailIf(!actual.SequenceEqual(after) || memory.ReadWramByte(graphicsCursor) != 1 ||
                        suspended != expectedTransfers,
                        $"Native tunnel/banner graphics differ: {Convert.ToHexString(actual)} / {Convert.ToHexString(after)}, {suspended} transfers.");
                }
            }
            app.StepHostUpdates(1, Vector2.Right, batched: batched);
            FailIf(session.Transitions.IsTransitioning || player.PrecisePosition != arrival + Vector2.Right,
                "Held Right must move Link on the native first unfrozen update.");
        });
}
