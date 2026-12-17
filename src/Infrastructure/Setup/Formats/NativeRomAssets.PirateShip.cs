using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadPirateShip()
    {
        const string path = "code/ages/pirateShip.s";
        var courses = new StringBuilder("# linked\torder\troom\ttile\tdirection\tsource\n");
        var speeds = new StringBuilder("# direction\tdy\tdx\tsource\n");
        foreach (var block in _symbols.Files[path])
        {
            string label = block.Label.Split('@')[1];
            int p = _symbols[block.Label], linked = label == "shipDirectionsPresent" ? 1 : 0;
            for (int i = 0; i < block.Lines.Count; i++)
            {
                string source = $"{path}:@{label}:{block.Lines[i]}";
                if (label == "speedComponents") speeds.Append($"{i}\t{HexFields(p + i * 2, 2)}\t{source}\n");
                else courses.Append($"{linked}\t{i}\t{HexFields(p + i * 3, 2)}\t{_rom[p + i * 3 + 2]}\t{source}\n");
            }
        }
        Table("world/pirate_ship_course", courses.ToString());
        Table("world/pirate_ship_speed", speeds.ToString());
        var placements = new StringBuilder("# group\troom\torder\tsubid\ty\tx\tsource\n");
        foreach (var obj in _placements.Where(obj => obj.Op == 2 && obj.Id == 0xc2))
            placements.Append($"{obj.Group}\t{obj.Room:x2}\t{obj.Order}\t{obj.Sub:x2}\t{obj.Y:x2}\t{obj.X:x2}\tobjects/ages/mainData.s:{obj.Label}:{obj.Line}\n");
        Table("world/pirate_ship_placements", placements.ToString());
        var warps = new StringBuilder("# role\tgroup\troom\tparameter\tposition\ttransition\tsource\n");
        foreach (var (role, label, file, line) in new[]
        {
            ("board", "interactionCodec2@warpDest", "object_code/ages/interactions/pirateShip.s", 67),
            ("unlinked", "pirateCaptain_warpOut@unlinkedWarp", "scripts/ages/scriptHelper.s", 8031),
            ("linked", "pirateCaptain_warpOut@linkedWarp", "scripts/ages/scriptHelper.s", 8034)
        })
        {
            int p = _symbols[label];
            warps.Append($"{role}\t{_rom[p] & 7}\t{HexFields(p + 1, 4)}\t{file}:{line}\n");
        }
        Table("world/pirate_ship_warps", warps.ToString());
    }
}
