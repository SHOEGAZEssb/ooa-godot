namespace Oracles;

public sealed partial class ValidationRoot
{
    private sealed class CounterFixtureHost(NativeNpcRoomEntity owner, FrontendValidationRoot root)
        : NpcInteractionCommandHost(owner, root._rooms, root._entities, root._dialogue,
        [
            new CutsceneWaitCommand(new("counterFixture", "delay", 0, 1, "wait"), 4),
            new CutsceneGateContinueCommand(new("counterFixture", "contact", 1, 2, "gatecontinue"), "TouchGround"),
            new CutsceneGateContinueCommand(new("counterFixture", "flag", 2, 3, "gatecontinue"), "flagset $00, $cd00"),
            new CutsceneSetSpeedCommand(new("counterFixture", "resume", 3, 4, "setspeed"), "Self", 0x50),
            new CutsceneEndCommand(new("counterFixture", "done", 4, 5, "scriptend"))
        ])
    {
        public override void ScriptEnded() { }
    }

    private void ValidateNativeScriptCountersRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
            WithGameplayCheckpoint(game, (root, _) =>
            {
                // fixture for interactionRunScript after a helper loads counter2 and delay 1
                // loads counter1 in the same visit. No room placement is required.
                var memory = root._entities.RuntimeState;
                var link = root._scene.Player;
                link.WarpTo(new(72, 48));
                var npc = new NpcCharacter { Position = new(64, 48) };
                try
                {
                    var actor = new NativeNpcRoomEntity(npc, memory, link, _ => "", _ => "");
                    actor.BindNativeInteractionSlot(15);
                    var host = new CounterFixtureHost(actor, root);
                    host.AdvanceObjectUpdate(link);
                    var rom = new LinkCollisionRom(bankedStack: true, game: game);
                    bool ages = game == OracleGame.Ages;
                    int active = ages ? 0xffaf : 0xffad;
                    rom[active - 1] = 0x40;
                    rom[active] = 0xdf;
                    rom[ages ? 0xcc2c : 0xcc48] = 0xd0;
                    rom[0xd00b] = 48;
                    rom[0xd00d] = 72;
                    rom[0xd026] = rom[0xd027] = 6;
                    rom[0xdf66] = rom[0xdf67] = 6;
                    rom[0xdf4b] = 48;
                    rom[0xdf4d] = 64;
                    rom[0xdf46] = 4;
                    rom.Word(0xdf58, 0xc400);
                    rom[0xc400] = 0xd0;
                    rom[0xc401] = 0xd3;
                    rom[0xc402] = 0;
                    rom.Word(0xc403, 0xcd00);
                    rom[0xc405] = 0x8b;
                    rom[0xc406] = 0x50;
                    rom[0xc407] = 0;
                    memory.SetField("wScrollMode", rom[0xcd00] = 0);
                    void Stage(int offset, byte value)
                    {
                        actor.WriteByte(offset, value);
                        rom[0xdf00 + offset] = value;
                    }
                    Stage(0x47, 3);
                    Stage(0x49, 8);
                    Stage(0x50, 0x28);
                    Stage(0x4f, 0xf9);
                    for (int visit = 1; visit <= 10; visit++)
                    {
                        // +7 misses, +6 reaches $d3. Its successful visit continues through $8b.
                        if (visit == 8) Stage(0x4f, 0xfa);
                        if (visit == 9) memory.SetField("wScrollMode", rom[0xcd00] = 1);
                        rom.Call(ages ? 0x2552 : 0x250c, bank: 1, objectPage: 0xdf);
                        host.AdvanceObjectUpdate(link);
                        foreach (int offset in new[] { 0x46, 0x47, 0x4c, 0x4d, 0x50 })
                            FailIf(actor.ReadByte(offset) != rom[0xdf00 + offset],
                                $"{game} counter fixture visit {visit} $df{offset:x2} {actor.ReadByte(offset)} ROM {rom[0xdf00 + offset]}.");
                    }
                }
                finally { npc.Free(); }
            });
    }
}
