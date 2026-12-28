namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedGaleLinkAnimationRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                if (game == OracleGame.Ages) root.LoadDebugRoom(0, 0x33);
                else root._seasonsGameplay!.DebugTravel(0, 0x97);
                var session = root._gameplaySession!;
                var world = session.Entities;
                var player = root._scene.Player;
                var memory = session.Rooms.RuntimeState;
                world.Clear(); root._scene.Dialogue.Close();
                var point = new Vector2(80, 72);
                session.Rooms.CurrentRoom.SetPositionTileAndCollision(point, 0xa0, 0, 0);
                player.WarpTo(point); player.Face(Vector2I.Down);
                player.Inventory.EquipA(0); player.Inventory.EquipB(0);
                var native = new BraceletRom(session.Rooms.CurrentRoom, point, ObjectDirection.Down, 0xff, game:game);
                native.LoadSave(session.Rooms.SaveData);
                native.InitializeWalkingAnimation();
                native[0xcd00] = 1;
                // The Gale child's capture publication requests state7 for the next Link visit.
                native[memory.FieldAddress("wLinkForceState")] = 7;
                player.BeginGale();
                var app = new ApplicationValidationFixture(root);
                for (int visit = 1; visit <= 70; visit++)
                {
                    app.StepLogicalUpdates(1, Vector2.Zero, batched:batched, afterUpdate:() => native.UpdateLinkItems(world.FrameCounter, 0));
                    if (visit == 1)
                    {
                        FailIf(native[0xd004] != 7 || native[0xd005] != 0, $"{game}: native Gale capture must select state7 before its initializer.");
                        continue;
                    }
                    FailIf(native[0xd004] != 7 || native[0xd005] != 1 || native[0xd030] != 3 ||
                           memory.ReadWramByte(0xd030) != native[0xd030] ||
                           memory.ReadWramByte(0xd031) != native[0xd031] ||
                           player.LinkAnimationCounter != native[0xd020] ||
                           memory.ReadWramByte(0xd022) != native[0xd022] || memory.ReadWramByte(0xd023) != native[0xd023],
                        $"{game} visit {visit}: Gale native spin state {native[0xd004]}/{native[0xd005]}, graphics {memory.ReadWramByte(0xd031):x2}/{native[0xd031]:x2}, counter {player.LinkAnimationCounter}/{native[0xd020]}.");
                }
            });
    }
}
