namespace Oracles;

public sealed partial class ValidationRoot
{
    // Stage real dungeon source/destination rooms, then use the native
    // palette and Link handlers independently of the clone's transition.
    private void ValidateSharedDungeonHoleArrivalRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                bool seasons = game == OracleGame.Seasons;
                if (seasons) root._seasonsGameplay!.DebugTravel(4, 0x4f);
                else root.LoadDebugRoom(4, 0x34);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var link = root._scene.Player;
                var transitions = session.Transitions;
                var app = new ApplicationValidationFixture(root);
                session.Entities.Clear();
                int packed = seasons ? 0x5c : 0x44;
                link.WarpTo(PackedPosition(packed));
                var source = rooms.CurrentRoom;
                int destination = rooms.DungeonMaps.DungeonHoleDestination(rooms.CurrentDungeonIndex, source.Id).Room;

                transitions.ApplyDungeonHoleWarp(link, packed);
                FailIf(!transitions.BeginRequestedNativeWarp(link), $"{game}: a floor descent must use the post-object Link request.");
                var palette = new BraceletRom(source, link.PrecisePosition, 0, 0xff, game: game);
                palette.SetNativeByte(0xc4ab, 1);
                palette.SetNativeByte(0xc4ac, 1);
                palette.SetNativeByte(0xc2ff, 1);
                for (int visit = 0; palette.ReadNativeByte(0xc4ab) != 0 && visit < 60; visit++)
                {
                    palette.AdvancePaletteThread();
                    app.Step(1, Vector2.Zero, batched: batched);
                    FailIf(rooms.CurrentRoom.Id != source.Id, $"{game}: source room changed on native fade visit {visit + 2}.");
                }
                FailIf(palette.ReadNativeByte(0xc4ab) != 0, $"{game}: native whiteout did not finish.");
                app.Step(1, Vector2.Zero, batched: batched);
                FailIf(rooms.CurrentRoom.Id != destination || link.Visible,
                    $"{game}: first cutscene03 room load must stage a hidden Link at the packed destination.");

                // Room load clears native Link and camera ownership; the
                // next warpTransition5 visit initializes the actual fall.
                var arrival = new BraceletRom(rooms.CurrentRoom, link.PrecisePosition, 0, 0xff, game: game);
                arrival.LoadSave(rooms.SaveData);
                arrival.SetNativeByte(rooms.RuntimeState.FieldAddress("wActiveGroup"), (byte)rooms.ActiveGroup);
                int screenY = (int)transitions.WorldToGameplayScreen(Vector2.Zero).Y;
                arrival.SetNativeByte(seasons ? 0xffa8 : 0xffaa, unchecked((byte)-screenY));
                arrival.InitializeWarpArrival(5, 0);
                app.Step(1, Vector2.Zero, batched: batched);
                for (int visit = 0; visit < 24; visit++)
                {
                    FailIf(link.PrecisePosition != new Vector2(arrival.Word(0xd00c), arrival.Word(0xd00a)) / 256 ||
                        link.ObjectZFixed != unchecked((short)arrival.Word(0xd00e)) ||
                        link.FacingVector != Vector2I.Down || rooms.RuntimeState.ReadWramByte(0xd030) != arrival[0xd030] ||
                        link.LinkAnimationCounter != arrival[0xd020],
                        $"{game}: warpTransition5 visit {visit + 1} clone {link.PrecisePosition}/{link.ObjectZFixed}, native {arrival.Word(0xd00c):x4}/{arrival.Word(0xd00a):x4}/{arrival.Word(0xd00e):x4}, animation {rooms.RuntimeState.ReadWramByte(0xd030):x2}/{arrival[0xd030]:x2}.");
                    if (arrival[0xd004] != 0x0a || arrival[0xd005] != 1) break;
                    arrival.UpdateLinkItems(session.Entities.FrameCounter, 0);
                    app.Step(1, Vector2.Zero, batched: batched);
                }
            });
    }
}
