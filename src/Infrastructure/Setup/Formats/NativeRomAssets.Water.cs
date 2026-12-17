using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadWater()
    {
        const string surfaceFile = "data/ages/underwaterSurfaceData.s";
        var masks = new StringBuilder("# index`tmask`tsource\n");
        var rooms = new StringBuilder("# group`troom`tmask-index`tsource\n");
        var block = _symbols.Files[surfaceFile][0];
        int maskStart = _symbols[block.Label];
        for (int i = 0; i < block.Lines.Count; i++)
            masks.Append($"{i}\t{Word(maskStart + i * 2):x4}\tunderwaterSurfaceData.s:{block.Lines[i]}\n");
        for (int group = 0; group < WorldGroups; group++)
        for (int p = Pointer(_symbols["underWaterSurfaceTable"], group); _rom[p] != 0; p += 3)
        {
            int index = (Pointer(p + 1, 0) - maskStart) / 2;
            rooms.Append($"{group}\t{_rom[p]:x2}\t{index}\tunderWaterSurfaceData_{Word(p + 1):x4}\n");
        }
        Table("metadata/underwater_surface_masks", masks.ToString());
        Table("metadata/underwater_surface_rooms", rooms.ToString());

        var spawn = new StringBuilder("# active-collisions\torder\ttile\tsource\n");
        var pits = new StringBuilder("# active-collisions\torder\ttile\teffect\tsource\n");
        var currents = new StringBuilder("# active-collisions\torder\ttile\tangle\tsource\n");
        string[] names = CollisionModes;
        for (int mode = 0; mode < names.Length; mode++)
        {
            string label = mode is 2 or 5 ? "dungeon" : names[mode];
            int start = RelativePointer("seaEffectTileTable", mode);
            for (int p = start; _rom[p] != 0; p++)
                spawn.Append($"{mode}\t{p - start}\t{_rom[p]:x2}\tseaEffectTiles1.s:@{names[mode]}\n");
            start = Pointer(_symbols["harmfulWaterTilesCollisionTable"], mode);
            for (int p = start; _rom[p] != 0; p += 2)
                pits.Append($"{mode}\t{(p - start) / 2}\t{_rom[p]:x2}\t{_rom[p + 1]}\tseaEffectTiles2.s:@{label}\n");
            start = Pointer(_symbols["currentsCollisionTable"], mode);
            for (int p = start; _rom[p] != 0; p += 2)
                currents.Append($"{mode}\t{(p - start) / 2}\t{HexFields(p, 2)}\tseaEffectTiles2.s:@{label}\n");
        }
        Table("metadata/sea_effect_spawn_tiles", spawn.ToString());
        Table("metadata/suction_pit_tiles", pits.ToString());
        Table("metadata/sea_effect_currents", currents.ToString());
        var probes = new StringBuilder("# order\ty\tx\tsource\n");
        var speeds = new StringBuilder("# order\tspeed\tsource\n");
        for (int i = 0, p = _symbols["partCode2e@positionOffsets"]; i < 10; i++, p += 2)
            probes.Append($"{i}\t{_rom[p]}\t{_rom[p + 1]}\tseaEffects.s:@positionOffsets\n");
        for (int i = 0, p = _symbols["partCode2e@speedValues"]; i < 8; i++)
            speeds.Append($"{i}\t{_rom[p + i]:x2}\tseaEffects.s:@speedValues\n");
        Table("metadata/suction_pit_probes", probes.ToString());
        Table("metadata/suction_pit_speeds", speeds.ToString());

        var jabu = new StringBuilder("# index\treplacement\toriginal\tsource\n");
        int row = 0;
        foreach (var list in new[] { "data1", "data2" })
        for (int p = _symbols["replaceJabuTilesIfUnderwater@" + list]; _rom[p] != 0; p += 2)
            jabu.Append($"{row++}\t{HexFields(p, 2)}\ttileSubstitutions.s:replaceJabuTilesIfUnderwater\n");
        Table("metadata/jabu_water_tile_substitutions", jabu.ToString());
        const string pollution = "replacePollutionWithWaterIfPollutionFixed";
        var water = new StringBuilder("# underwater-mask\treplacement\toriginal\tsource\n");
        foreach (var (layer, mask) in new[] { ("above", 0), ("below", 0x40) })
            water.Append($"{mask:x2}\t{HexFields(_symbols[pollution + "@" + layer + "WaterReplacement"], 2)}\ttileSubstitutions.s:{pollution}\n");
        Table("metadata/polluted_water_tile_substitutions", water.ToString());
    }
}
