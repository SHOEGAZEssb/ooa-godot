namespace Oracles;

public sealed partial class ValidationRoot
{
    private sealed class NpcVerticalMotionProbe(NpcCharacter npc, OracleRuntimeState memory, Player link)
        : NativeNpcRoomEntity(npc, memory, link, _ => "", _ => "")
    {
        internal bool Advance(int gravity) => AdvanceScriptedJump(gravity);
    }

    [Godot.IgnoreMember]
    private void ValidateSharedNpcVerticalMotionRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                var memory = root._gameplaySession!.Rooms.RuntimeState;
                var npc = new NpcCharacter { Position = new(64, 48) };
                try
                {
                    var actor = new NpcVerticalMotionProbe(npc, memory, root._scene.Player);
                    actor.BindNativeInteractionSlot(15);
                    var native = new LinkCollisionRom(bankedStack: true, game: game);
                    bool ages = game == OracleGame.Ages;
                    int active = ages ? 0xffaf : 0xffad;
                    native[active - 1] = 0x40; // INTERACTION rather than SPECIAL/ITEM
                    native[active] = 0xdf;
                    foreach (var (z, speed, gravity) in new[] { (0, -0x180, 0x20), (-0xa00, -0x2c0, 0x20), (0, -0xc0, 0x0e), (0, -0x80, 0x0e) })
                    {
                        actor.SetZFixed(z);
                        actor.SetSpeedZ(speed);
                        native.Word(0xdf4e, z);
                        native.Word(0xdf54, speed);
                        bool landed = false;
                        for (int visit = 0; visit < 200 && !landed; visit++)
                        {
                            native.Call(ages ? 0x1f45 : 0x1f03, bank: 0, objectPage: 0xdf, accumulator: gravity);
                            landed = actor.Advance(gravity);
                            int nativeZ = unchecked((short)native.Word(0xdf4e));
                            FailIf(memory.ReadWramByte(0xdf4e) != native[0xdf4e] || memory.ReadWramByte(0xdf4f) != native[0xdf4f] ||
                                memory.ReadWramByte(0xdf54) != native[0xdf54] || memory.ReadWramByte(0xdf55) != native[0xdf55] ||
                                npc.ScriptDrawOffset.Y != nativeZ >> 8 || landed != ((native[0xc201] & 0x80) != 0),
                                $"{game}: shared NPC height/speed, draw offset or landing differs on visit {visit}.");
                        }
                        FailIf(!landed, $"{game}: NPC vertical fixture did not land.");
                    }
                    actor.SetZFixed(-0x180);
                    actor.SetZHigh(0xf6);
                    FailIf(memory.ReadWramByte(0xdf4e) != 0x80 || memory.ReadWramByte(0xdf4f) != 0xf6 ||
                        npc.ScriptDrawOffset.Y != -10, $"{game}: zh script write must preserve the fractional height.");
                }
                finally
                {
                    npc.Free();
                }
            });
    }
}
