namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateSharedColdDarkRoomRevealRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool ages = game == OracleGame.Ages;
                int group = ages ? 5 : 4, roomId = ages ? 0xa8 : 0x39;
                if (ages) root.LoadDebugRoom(group, roomId);
                else root._seasonsGameplay!.DebugTravel(group, roomId);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var transitions = session.Transitions;
                var room = rooms.CurrentRoom;
                var link = root._scene.Player;
                var overlay = root._scene.RoomLoadReveal;
                var app = new ApplicationValidationFixture(root);
                int dungeon = rooms.CurrentDungeonIndex;
                FailIf(dungeon < 0, $"{game}: native dark room fixture must belong to a dungeon.");
                // Initialize the original screenTransitionState0 with the
                // actual room/dungeon IDs. No threshold or wait is injected.
                var native = new ScrollRom(true, 0, (int)(link.PrecisePosition.X * 256),
                    (int)(link.PrecisePosition.Y * 256), game: game);
                native[ages ? 0xcc2d : 0xcc49] = (byte)group;
                native[ages ? 0xcc30 : 0xcc4c] = (byte)roomId;
                native[ages ? 0xcc39 : 0xcc55] = (byte)dungeon;
                native[0xcd00] = 2;
                native[0xcd04] = 0;
                native[0xcd05] = 0;
                native[0xcd06] = 0;
                native.SeedDungeonPalette(0);
                transitions.BeginCheckpointRoomLoad();
                app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                FailIf(!overlay.Active, $"{game}: checkpoint load did not begin its column reveal.");
                int nativeFadeVisits = 0;
                for (int visit = 1; visit <= 80; visit++)
                {
                    native.Update();
                    native.AdvancePaletteThread();
                    app.StepLogicalUpdates(1, Vector2.Zero, batched: batched);
                    if (native[0xc4ab] != 0) nativeFadeVisits++;
                    FailIf(transitions.NativePaletteThreadMode != native[0xc4ab] ||
                        (room.TemporaryBackgroundPaletteOffset ?? 0) != native.DungeonPaletteOffset,
                        $"{game}: cold dark room update {visit}: palette {transitions.NativePaletteThreadMode}/{native[0xc4ab]}, offset {room.TemporaryBackgroundPaletteOffset}/{native.DungeonPaletteOffset}.");
                    if (native[0xc4ab] != 0)
                        FailIf(!overlay.Active || overlay.LoadedColumns != 0 || !transitions.IsTransitioning,
                            $"{game}: revealed columns or released Link while the ROM palette thread was busy.");
                    if (native[0xcd04] == 2)
                    {
                        FailIf(nativeFadeVisits == 0 || overlay.Active || transitions.IsTransitioning,
                            $"{game}: cold dark room reveal finished on a different native update {visit}.");
                        return;
                    }
                }
                throw new InvalidOperationException($"{game}: cold dark room reveal did not finish.");
            });
    }
}
