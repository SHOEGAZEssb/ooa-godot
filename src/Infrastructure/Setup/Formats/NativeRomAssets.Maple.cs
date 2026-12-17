using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadMaple()
    {
        int initial = _symbols["mapleState0"];
        int spawn = _symbols["checkAndSpawnMaple"] + (_ages ? 53 : 44);
        int threshold = _rom[spawn];
        const string room = "roomInitialization.s:checkAndSpawnMaple";
        Table("metadata/maple_constants", "# key\tvalue\tsource\n" +
            $"kill-counter-address\t{_symbols["wMapleKillCounter"]}\troomInitialization.s:wMapleKillCounter\n" +
            $"state-address\t{_symbols["wMapleState"]}\tmaple.s:wMapleState\n" +
            $"normal-kill-threshold\t{threshold}\t{room}\nring-kill-threshold\t{threshold / 2}\t{room}\n" +
            $"birth-y\t{_rom[spawn + 30]}\t{room}\nbirth-x\t{_rom[spawn + 34]}\t{room}\n" +
            $"initial-y\t{_rom[initial + 53]}\tmaple.s:mapleState0\ninitial-x\t{_rom[initial + 57]}\tmaple.s:mapleState0\n" +
            $"initial-z\t{(sbyte)_rom[initial + 61]}\tmaple.s:mapleState0\nentry-delay\t{_rom[initial + 74]}\tmaple.s:mapleState0/mapleState1\n" +
            $"race-speed-raw\t{_rom[_symbols["mapleState2@label_05_262"] + 15]}\tmaple.s:@label_05_262\n" +
            $"departure-speed-raw\t{_rom[_symbols["mapleState9"] + 101]}\tmaple.s:mapleState9\n" +
            $"horizontal-shake-updates\t{_rom[_symbols["mapleCollideWithLink"] + 57]}\tmaple.s:mapleCollideWithLink\n");
        var selection = new StringBuilder("# slot\tpath\n");
        for (int i = 0; i < 16; i++)
            selection.Append($"{i}\t{_rom[_symbols["mapleMovementPatternIndices"] + i]}\n");
        Table("objects/maple_movement_selection", selection.ToString());
        var paths = new StringBuilder("# kind\tindex\tstart-y\tstart-x\tturn-delay\tstep\tangle\tduration\n");
        foreach (bool shadow in new[] { true, false })
        for (int i = 0; i < (shadow ? 2 : 8); i++)
        {
            string type = shadow ? "shadow" : "movement";
            int p = Pointer(_symbols[shadow ? "mapleShadowPathsTable" : "mapleMovementPatternTable"], i);
            int y = shadow ? _rom[initial + 53] : _rom[p++];
            int x = shadow ? _rom[initial + 57] : _rom[p++];
            int delay = _rom[p++];
            for (int step = 0; Word(p) != 0xffff; step++, p += 2)
                paths.Append($"{type}\t{i}\t{y:x2}\t{x:x2}\t{delay}\t{step}\t{_rom[p]:x2}\t{_rom[p + 1]}\n");
        }
        Table("objects/maple_paths", paths.ToString());
        if (!_ages) return;
        var flight = new StringBuilder("# index\tspeed\tframes\ty\tanimation\tsource\n");
        for (int i = 0, p = _symbols["specialObjectCode_mapleCutscene@initPositionSpeedAnimation@data"]; i < 4; i++, p += 4)
            flight.Append($"{i}\t{_rom[p]}\t{_rom[p + 1]}\t{HexFields(p + 2, 2)}\tobject_code/ages/specialObjects/companionCutscene.s:specialObjectCode_mapleCutscene\n");
        Table("objects/maple_credits_flight", flight.ToString());
        Table("objects/maple_credits_z", "# offsets\tsource\n" + HexFields(_symbols["objectOscillateZ_body@zOffsets"], 8).Replace('\t', ',') +
            "\tobject_code/common/interactions/seasonsFairy.s:objectOscillateZ_body\n");
    }
}
