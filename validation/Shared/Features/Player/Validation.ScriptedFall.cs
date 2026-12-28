namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateScriptedFallRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, batched) =>
            {
                const byte transition = 0x80, height = 0xe8;
                const int linkZ = 0xd00e, air = 0xcc5c;
                bool ages = game == OracleGame.Ages;
                if (ages) root.LoadDebugRoom(0, 0x45);
                else root._seasonsGameplay!.DebugTravel(0, 0xb6);
                var session = root._gameplaySession!;
                var link = root._scene.Player;
                var room = session.Rooms.CurrentRoom;
                var app = new ApplicationValidationFixture(root);
                session.Entities.Clear();
                // staged flat landing for linkUpdateInAir.@notInAir in both games
                Vector2 start = new(72, 72);
                room.SetPositionTileAndCollision(start, (byte)(ages ? 0x3a : 0x04), 0, 0);
                link.WarpTo(start);
                link.Face(Vector2I.Right);
                var rom = new BraceletRom(room, start, 1, 0xff, game: game);
                rom.LoadSave(session.Rooms.SaveData);
                rom[0xcd00] = 1;
                rom.InitializeWalkingAnimation();
                rom[0xd01a] = 0xc1;
                var memory = session.Rooms.RuntimeState;
                link.SetScriptedZHigh(height);
                memory.SetField("wLinkInAir", transition);
                rom[linkZ + 1] = height;
                rom[air] = transition;
                int tick = 0;
                app.Step(24, Vector2.Zero, batched: batched, afterUpdate: () =>
                {
                    rom.UpdateLinkItems(++tick, 0);
                    foreach (int address in new[] { 0xd030, 0xd031, 0xd020 })
                        FailIf(memory.ReadWramByte(address) != rom[address],
                            $"{game} scripted fall {tick} native animation ${address:x4} {memory.ReadWramByte(address):x2}/{rom[address]:x2}.");
                    bool shadow = (rom[0xd01a] & 0x40) != 0 && (session.Entities.FrameCounter & 1) != 0 && (sbyte)rom[linkZ + 1] < 0;
                    FailIf(link.AirShadowDrawn != shadow, $"{game} scripted fall {tick} shadow {link.AirShadowDrawn}/{shadow}.");
                    FailIf(link.ItemCreationZFixed != (short)rom.Word(linkZ) || memory.ReadField("wLinkInAir") != rom[air] ||
                        link.TopDownAirborne != (rom[air] == 2),
                        $"{game} scripted fall {tick} Z {link.ItemCreationZFixed}/{(short)rom.Word(linkZ)} air {memory.ReadField("wLinkInAir")}/{rom[air]} state {rom[0xd004]:x2}.");
                });
                FailIf(tick != 24 || rom[air] != 0 || !link.PatchCollisionsEnabled, $"{game} scripted fall did not restore contact.");
            });
    }
}
