namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedForcedDeathRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                // fixture for checkLinkForceState $03. Ages has no Great Moblin house.
                if (game == OracleGame.Ages) root.LoadDebugRoom(0, 0x43);
                else root._seasonsGameplay!.LoadRoom(0x58, season: 1);
                var session = root._gameplaySession!;
                var link = root._scene.Player;
                var app = new ApplicationValidationFixture(root);
                session.Entities.Clear();
                link.WarpTo(SharedKeeseCombatOrigin(link));
                app.Step(2, Vector2.Zero);
                var rom = new BraceletRom(session.Rooms.CurrentRoom, link.Position, ObjectDirection.Down, 0xff, game: game);
                rom.LoadSave(session.Rooms.SaveData);
                rom[0xcd00] = 1;
                var memory = session.Entities.RuntimeState;
                // the house first parks Link in $08. In $01 the normal health check
                // can take priority and bypass the force request entirely.
                memory.SetField("wLinkForceState", 8);
                memory.SetField("wDisabledObjects", 1);
                rom[0xcc8a] = 1;
                memory.SetField("wcc50", 0);
                rom[0xcc4f] = 8;
                rom[0xcc50] = 0;
                int frame = 0;
                app.Step(3, Vector2.Zero, batched: batched, afterUpdate: () => rom.UpdateLinkItems(++frame, 0));
                FailIf(rom[0xd004] != 8 || rom[0xd005] != 1 || !link.NativeState08Active,
                    $"{game} forced death setup active={link.NativeState08Active}, ROM={rom[0xd004]}:{rom[0xd005]}.");
                rom[0xcc4f] = 3;
                rom.SetNativeByte(game == OracleGame.Ages ? 0xc6aa : 0xc6a2, 0);
                link.Inventory.SetScriptedHealth(0);
                memory.SetField("wLinkForceState", 3);
                app.Step(12, Vector2.Right, ["move_right"], batched: batched, afterUpdate: () =>
                {
                    rom.UpdateLinkItems(++frame, 0x10);
                    FailIf(link.IsDying != (rom[0xd004] == 3) || memory.ReadField("wLinkForceState") != rom[0xcc4f] ||
                        link.DeathAnimationActive != (rom[0xd005] == 1) ||
                        link.DeathAnimationActive && link.DeathAnimationCounter != rom[0xd020],
                        $"{game} forced death update {frame} Link={link.IsDying}/{link.DeathAnimationCounter}, ROM={rom[0xd004]}:{rom[0xd005]}/{rom[0xd020]}.");
                });
                FailIf(!link.DeathAnimationActive || !rom.Sounds.Contains(SoundId.SndLinkDead), $"{game} forced death did not start.");
            });
    }
}
