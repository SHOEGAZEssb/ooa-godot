using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadVolcanoScript(string path, int start, int steps, string source)
    {
        const int stepBytes = 4;
        var script = new StringBuilder("# index\tshake-y\tshake-x\tmask\tbase\tsource\n");
        for (int i = 0; i < steps; i++)
        {
            int at = start + i * stepBytes;
            if (_rom[at] == 0xff) throw new InvalidDataException($"{source}: early terminator at step {i}.");
            script.Append($"{i}\t{string.Join('\t', _rom.AsSpan(at, stepBytes).ToArray())}\t{source}\n");
        }
        if (_rom[start + steps * stepBytes] != 0xff) throw new InvalidDataException($"{source}: missing $ff terminator.");
        Table(path, script.ToString());
    }

    private void ReadEffectTables()
    {
        var radii = new StringBuilder("# parameter\ty\tx\n");
        int sizes = _symbols["volcanoRock_setCollisionSize@data"];
        for (int i = 0; i < 10; i += 2) radii.Append($"{i}\t{_rom[sizes + i]}\t{_rom[sizes + i + 1]}\n");
        Table("effects/volcano_radii", radii.ToString());

        int heights = _symbols["partCode27@table_55e2"], debris = _symbols["partCode27@table_5603"];
        var lightning = new StringBuilder("# z-offsets`tframes`tshake`tdebris-offsets\n");
        lightning.Append(string.Join(',', Enumerable.Range(0, 5).Select(i => _rom[heights + i].ToString("x2")))).Append('\t');
        var frames = new List<string>();
        for (int at = Pointer(_symbols["part27Animations"], 0); ; at += NativeAnimation.FrameSize)
        {
            frames.Add($"{_rom[at]:x2}:{_rom[at + 2]:x2}");
            if (_rom[at + 2] == 255) break;
        }
        lightning.Append(string.Join(',', frames)).Append($"\t{_rom[_symbols["partCode27@func_55a6"] + 48]:x2}\t");
        lightning.Append(string.Join(',', Enumerable.Range(0, 5).Select(i => $"{_rom[debris + i * 2]:x2}:{_rom[debris + i * 2 + 1]:x2}"))).Append('\n');
        Table("effects/lightning_native", lightning.ToString());

        var shadow = new StringBuilder("# sprite\ttile-base\tpalette\toam\tsource\nspr_common_sprites\t0\t0\t");
        AppendOam(shadow, _symbols["shadowAnimation"]);
        Table("effects/terrain_shadow", shadow.Append("\tdata/terrainEffects.s:shadowAnimation\n").ToString());
        var terrain = new StringBuilder("# kind\ttile\tframe\tduration\tsound\tsound-start\tsound-period\tsound-duration\tsprite\ttile-base\tpalette\toam\tsource\n");
        int splash = _rom[_symbols["linkApplyTileTypes@tileType_puddle"] + 14];
        const int puddleFrames = 4, grassFrames = 2, frameTicks = 8, splashStart = 3, splashPeriod = 18, splashLength = 6;
        foreach (bool water in new[] { false, true })
        for (int i = 0; i < (water ? puddleFrames : grassFrames); i++)
        {
            string label = (water ? "puddle" : "greenGrass") + $"AnimationFrame{i}";
            if (water) terrain.Append($"puddle\t{(_ages ? "f9" : "fa,fb,fc")}\t{i}\t{frameTicks}\t{splash:x2}\t{splashStart}\t{splashPeriod}\t{splashLength}");
            else terrain.Append($"grass\t{(_ages ? "f8" : "f8,f9")}\t{i}\t0\t00\t0\t0\t0");
            terrain.Append("\tspr_common_sprites\t0\t0\t");
            AppendOam(terrain, _symbols[label]);
            terrain.Append($"\tdata/terrainEffects.s:{label}");
            if (_ages) terrain.Append(water ? "+object_code/common/specialObjects/commonCode.s:@tileType_puddle" : "+code/bank0.s:_drawObjectTerrainEffects");
            terrain.Append('\n');
        }
        Table("effects/link_terrain_effects", terrain.ToString());
        if (!_ages)
        {
            int pointers = _symbols["table_7acb"];
            ReadVolcanoScript("effects/volcano_script_00", Pointer(pointers, 0), 6, "smallVolcano.s:table_7acf");
            ReadVolcanoScript("effects/volcano_script_01", Pointer(pointers, 1), 7, "smallVolcano.s:table_7ae8");
            return;
        }

        ReadVolcanoScript("effects/volcano_script", _symbols["interactionCodeb2@script"], 7, "volcanoHandler.s:@script");
        int handler = _symbols["interactiondc_subid05@state0"];
        Table("effects/volcano_constants", "# key\tvalue\n" +
            $"restored-flag\t{_rom[handler + 1]}\nrumble\t{_rom[_symbols["interactionCodeb2@state1"] + 6]}\n" +
            $"impact\t{_rom[_symbols["volcanoRock_common_substate4"] + 24]}\nstop-sfx\t{_rom[handler + 12]}\n" +
            $"lava-tile\t{_rom[_symbols["interactiondc_subid13"] + 4]}\n");

        const string confetti = "makuConfetti_subid0@";
        int data = _symbols[confetti + "initialPositionsAndAccelerations"], active = _symbols[confetti + "state2"];
        var positions = new List<string>();
        for (int at = data; at < data + 5 * 6; at += 6)
            positions.Add($"{(sbyte)_rom[at]}:{_rom[at + 1]}:{Word(at + 2)}:{Word(at + 4)}");
        string delays = string.Join(',', _rom.AsSpan(_symbols[confetti + "spawnDelayValues"], 6).ToArray());
        Table("effects/maku_confetti", "# delays\tpositions\ty-offset\tsparkle-initial\tsparkle-repeat\tsound-counter\tsound\ty-limit\tx-limit\tdelete-y\tsource\n" +
            $"{delays}\t{string.Join(',', positions)}\t{Word(_symbols[confetti + "yOffset"])}\t{_rom[_symbols[confetti + "state0"] + 47]}\t" +
            $"{_rom[active + 19]}\t{_rom[active + 6]}\t{_rom[active + 8]:x2}\t{Word(active + 67)}\t{Word(active + 95)}\t{_rom[active + 44]}\t" +
            "object_code/ages/interactions/makuConfetti.s:makuConfetti_subid0\n");
    }
}
