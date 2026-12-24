using System;
using System.Collections.Generic;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadTerrain()
    {
        string[] names = CollisionModes;
        var rows = new StringBuilder();
        for (int flag = 0; flag < _symbols.Flags.Count; flag++)
            rows.Append($"{flag:x2}\t{_symbols.Flags[flag]}\n");
        Table("metadata/global_flags", rows.ToString());
        string source = $"data/{_game}/tile_properties/";
        var modes = new StringBuilder("# mode\tname\tside-scrolling\tsource\n");
        foreach (var (file, label, name) in new[] {
            ("tileTypeMappings", "tileTypesTable", "tile_types"),
            ("hazards", "hazardCollisionTable", "tile_hazards"),
            ("conveyorEnemyTiles", "enemyConveyorTilesTable", "enemy_conveyors") })
        {
            rows.Clear().Append("# mode\tindex\ttile\tvalue\tsource\n");
            for (int mode = 0; mode < names.Length; mode++)
            {
                string origin = $"{source}{file}.s:{label}@{names[mode]}";
                if (label == "tileTypesTable")
                    modes.Append($"{mode}\t{names[mode]}\t{(names[mode] == "sidescrolling" ? 1 : 0)}\t{origin}\n");
                int start = Pointer(_symbols[label], mode);
                for (int p = start; _rom[p] != 0; p += 2)
                    rows.Append($"{mode}\t{(p - start) / 2}\t{HexFields(p, 2)}\t{origin}+{p - start:x2}\n");
            }
            Table("metadata/" + name, rows.ToString());
        }
        Table("metadata/collision_modes", modes.ToString());
        var passable = new StringBuilder("# collision-set\torder\ttile\tsource\n");
        var cliffs = new StringBuilder("# collision-set\tdirection\torder\ttile\televation-delta\tsource\n");
        var landable = new StringBuilder("# active-collisions\ttile\n");
        for (int mode = 0; mode < names.Length; mode++)
        {
            int start = Pointer(_symbols["itemPassableTilesTable"], mode);
            for (int p = start; _rom[p] != 0; p++)
                passable.Append($"{mode}\t{p - start}\t{_rom[p]:x2}\t{source}itemPassableTiles.s:itemPassableTilesTable@{names[mode]}\n");
            for (int p = Pointer(_symbols["landableTileFromCliffExceptions"], mode); _rom[p] != 0; p++)
                landable.Append($"{mode}\t{_rom[p]:x2}\n");
            int family = Pointer(_symbols["itemPassableCliffTilesTable"], mode);
            for (int direction = 0; direction < 4; direction++)
            {
                int pointer = family + direction;
                int first = pointer + _rom[pointer];
                for (int p = first; _rom[p] != 0; p += 2)
                    cliffs.Append($"{mode}\t{direction}\t{(p - first) / 2}\t{HexFields(p, 2)}\t{source}itemPassableTiles.s:itemPassableCliffTilesTable@{names[mode]}+{direction:x2}\n");
            }
        }
        Table("metadata/item_passable_tiles", passable.ToString());
        Table("metadata/item_passable_cliffs", cliffs.ToString());
        Table("metadata/ledge_landable_tiles", landable.ToString());
        rows.Clear().Append("# active-collisions\ttile\tangle\n");
        foreach (var (mode, tile, angle) in TilePairs("cliffTilesTable"))
            rows.Append($"{mode}\t{tile:x2}\t{angle:x2}\n");
        Table("metadata/ledge_cliff_tiles", rows.ToString());
        rows.Clear().Append("# direction\tangle\twall-mask\tprobe1-y\tprobe1-x\tprobe2-y\tprobe2-x\n");
        for (int i = 0; i < 4; i++)
        {
            int p = _symbols["checkLinkJumpingOffCliff@wallDirections"] + i * 5;
            rows.Append($"{i}\t{i * 8:x2}\t{_rom[p]:x2}\t{(sbyte)_rom[p + 1]}\t{(sbyte)_rom[p + 2]}\t{(sbyte)_rom[p + 3]}\t{(sbyte)_rom[p + 4]}\n");
        }
        Table("metadata/ledge_jump_directions", rows.ToString());
        rows.Clear().Append("# length\tspeed-raw\n");
        for (int i = 0; i < 11; i++) rows.Append($"{i + 1}\t{_rom[_symbols["linkState12@cliffSpeedTable"] + i]:x2}\n");
        Table("metadata/ledge_jump_speeds", rows.ToString());
        rows.Clear().Append("# active-collisions\ttile\tparameter\tsource\n");
        foreach (var (mode, tile, parameter) in TilePairs("interactableTilesTable"))
            if ((parameter & 15) == 6) rows.Append($"{mode}\t{tile:x2}\t06\tinteractableTiles.s:@{names[mode]}\n");
        Table("metadata/overworld_keyhole_tiles", rows.ToString());
        rows.Clear().Append("# group\troom\tmask\tposition\ttile\tsource\n");
        for (int group = 0; group < WorldGroups; group++)
            for (int p = Pointer(_symbols["singleTileChangeGroupTable"], group); Word(p) != 0; p += 4)
                rows.Append($"{group}\t{HexFields(p, 4)}\tsingleTileChanges.s:singleTileChangeGroup{group}Data\n");
        Table("metadata/single_tile_changes", rows.ToString());
        ReadBreakableTiles();
        ReadMapleLocations();
    }

    private void ReadBreakableTiles()
    {
        const string floor = "linkApplyTileTypes@tileType_crackedFloor", ice = "linkApplyTileTypes@tileType_cracked_ice";
        const string source = "object_code/common/specialObjects/commonCode.s:";
        var rows = new StringBuilder("# kind\tupdates\treplacement\tsource\n");
        rows.Append($"floor\t{_rom[_symbols[floor] + 11]}\t{_rom[_symbols[floor] + 19]:x2}\t{source}{floor}\n");
        if (!_ages) rows.Append($"ice\t{_rom[_symbols[ice] + 4]}\t{_rom[_symbols[ice] + 12]:x2}\t{source}{ice}\n");
        Table("metadata/link_floor_break", rows.ToString());

        var flags = new Dictionary<(int, int), byte>();
        var maturity = new Dictionary<(int, int), byte>();
        foreach (var (mode, tile, value) in TilePairs("tileUpdateRoomFlagsOnBreakTable")) flags.TryAdd((mode, tile), value);
        foreach (var (mode, tile, value) in TilePairs("tileIncreaseGashaMaturityOnBreakTable")) maturity.TryAdd((mode, tile), value);
        rows.Clear().Append("# active-collisions\ttile\tmode\tsource-mask\tdrop\teffect\treplacement\troom-flag-action\tgasha-maturity\n");
        foreach (var (mode, tile, kind) in TilePairs("breakableTileCollisionTable"))
        {
            int p = _symbols["breakableTileModes"] + kind * 5;
            int mask = Word(p) | ((_rom[p + 2] & 15) << 16);
            int flag = flags.GetValueOrDefault((mode, tile), byte.MaxValue);
            rows.Append($"{mode}\t{tile:x2}\t{kind:x2}\t{mask:x5}\t{_rom[p + 2] >> 4:x1}\t{HexFields(p + 3, 2)}\t{flag:x2}\t{maturity.GetValueOrDefault((mode, tile))}\n");
        }
        Table("metadata/breakable_tiles", rows.ToString());
    }

    private void ReadMapleLocations()
    {
        int table = _symbols["maplePresentLocationsTable"];
        string[] companions = ["Ricky", "Dimitri", "Moosh"];
        string source = $"data/{_game}/mapleLocations.s:";
        var targets = new Dictionary<int, int>();
        var rows = new StringBuilder("# index`tblocked-bits`tsource\n");
        for (int i = 0; i < companions.Length + (_ages ? 1 : 0); i++)
        {
            bool past = i == companions.Length;
            string name = past ? "maplePastLocations" : $"maplePresentLocations{companions[i]}Companion";
            int p = past ? _symbols[name] : Pointer(table, i);
            targets[(p & BankMask) + BankSize] = i;
            rows.Append($"{i}\t{Convert.ToHexStringLower(_rom.AsSpan(p, RoomsPerGroup / 8))}\t{source}{name}\n");
        }
        Table("metadata/maple_location_bitmaps", rows.ToString());
        rows.Clear().Append("# companion`ttarget`tbitmap-index`tsource\n");
        const int firstCompanion = 0x0b;
        const string origin = "code/roomInitialization.s:checkAndSpawnMaple";
        for (int id = 0; id <= byte.MaxValue; id++)
        {
            int index = _ages && id == 0 ? 0 : (byte)(id - firstCompanion);
            int pointer = Word(table + index * sizeof(ushort));
            rows.Append($"{id:x2}\t{pointer:x4}\t{targets.GetValueOrDefault(pointer, -1)}\t{origin};{source}maplePresentLocationsTable\n");
        }
        Table("metadata/maple_location_selectors", rows.ToString());
        // the final spawn routine ends immediately before maplePresentLocationsTable in both games.
        Table("metadata/maple_admission", "# past-group`tzero-companion-is-ricky`tid`ty`tx`tring`tkill-threshold`tsource\n" +
            $"{(_ages ? 1 : -1)}\t{(_ages ? 1 : 0)}\t{_rom[table - 10]:x2}\t{_rom[table - 6]:x2}\t{_rom[table - 2]:x2}\t{_rom[table - 41]:x2}\t{_rom[table - 36]}\t{origin}\n");
    }
}
