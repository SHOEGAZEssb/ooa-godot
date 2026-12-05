namespace Oracles;

public sealed partial class ValidationRoot
{
    private void ValidateGenericNpcScriptRom()
    {
        // US symbols: impaScript_waitForRockToBeMoved and fickleLadyScript_text1.
        foreach (var (game, entry, run, generic, text, sensitiveList) in new[]
        {
            (OracleGame.Ages, 0x51f1, 0x2552, 0x45f0, 0x010b, 0xccb3),
            (OracleGame.Seasons, 0x50a8, 0x250c, 0x45d9, 0x1600, 0xccca)
        })
        {
            var rom = new LinkCollisionRom(bankedStack: true, game: game);
            rom[game == OracleGame.Ages ? 0xffae : 0xffac] = 0x40; // hActiveObjectType = interaction
            rom[game == OracleGame.Ages ? 0xffaf : 0xffad] = 0xd2;
            rom[0xd240] = 1;
            rom.Word(0xd258, entry);
            void Tick() => rom.Call(run, bank: 1, objectPage: 0xd2);
            Tick();
            FailIf(rom.Word(0xd258) != generic || rom.Word(0xd272) != text ||
                rom[0xd266] != 0 || rom[sensitiveList] != 0,
                $"{game} $97 must retain TX_{text:x4} and yield before $eb registers the actor.");
            Tick();
            FailIf(rom.Word(0xd258) != generic + 1 || rom.Word(0xd266) != 0x0606 ||
                rom[sensitiveList] != 0xd2 || rom[sensitiveList + 1] != 0x71,
                $"{game} $eb: PC=${rom.Word(0xd258):x4}, hitbox=${rom.Word(0xd266):x4}, A-list=${rom.Word(sensitiveList):x4}.");
            for (int repeat = 0; repeat < 2; repeat++)
            {
                Tick();
                FailIf(rom.Word(0xd258) != generic + 1 || rom[0xcba0] != 0,
                    $"{game} $9e must wait for a fresh selected A press.");
                rom[0xd271] = 1;
                Tick();
                FailIf(rom.Word(0xd258) != generic + 3 || rom[0xd271] != 0 || rom[0xcba0] == 0,
                    $"{game} $9e/$9d must consume A and present retained TX_{text:x4} in one update.");
                Tick();
                FailIf(rom.Word(0xd258) != generic + 3, $"{game} active text must hold the script.");
                rom[0xcba0] = 0; // Text renderer completion is an input to this interaction-only trace.
                Tick();
                FailIf(rom.Word(0xd258) != generic + 1, $"{game} ROM jump must dispatch the A wait on text release.");
            }
        }
    }
}
