using System;
using System.Collections.Generic;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private IEnumerable<(int Mode, int Tile, byte Value)> TilePairs(string table)
    {
        int count = CollisionModes.Length;
        for (int mode = 0; mode < count; mode++)
            for (int p = Pointer(_symbols[table], mode); _rom[p] != 0; p += 2)
                yield return (mode, _rom[p], _rom[p + 1]);
    }

    private void ReadTileTables()
    {
        const int tiles = 256, propertyBytes = 3, recordBytes = 4;
        string[] modes = CollisionModes;
        int profiles = _ages ? modes.Length : WorldGroups;
        var properties = new byte[profiles * tiles * propertyBytes];
        var parameters = new byte[modes.Length * tiles];
        var joined = new byte[modes.Length * tiles * recordBytes];
        Array.Fill(properties, byte.MaxValue);
        Array.Fill(parameters, byte.MaxValue);
        Array.Fill(joined, byte.MaxValue);
        for (int profile = 0; profile < profiles; profile++)
        {
            int relative = _symbols["pushableTilePropertiesTable"] + profile;
            for (int p = relative + _rom[relative]; _rom[p] != 0; p += recordBytes)
            {
                int offset = (profile * tiles + _rom[p]) * propertyBytes;
                if (properties[offset] == byte.MaxValue)
                    _rom.AsSpan(p + 1, propertyBytes).CopyTo(properties.AsSpan(offset));
            }
        }
        var somaria = new StringBuilder("# active-collisions\ttile\tparameter\tsource\n");
        foreach (var (mode, tile, parameter) in TilePairs("interactableTilesTable"))
        {
            int at = mode * tiles + tile;
            if (parameters[at] != byte.MaxValue) continue;
            parameters[at] = parameter;
            if ((parameter & 15) != 0) continue;
            const int somariaBlock = 0xda;
            if (_ages && tile == somariaBlock)
            {
                somaria.Append($"{mode}\t{tile:x2}\t{parameter:x2}\tdata/ages/tile_properties/interactableTiles.s:@{modes[mode]}\n");
                continue;
            }
            int record = at * recordBytes;
            joined[record] = parameter;
            Span<byte> values = joined.AsSpan(record + 1, propertyBytes);
            if (properties[at * propertyBytes] == byte.MaxValue) values.Clear();
            else properties.AsSpan(at * propertyBytes, propertyBytes).CopyTo(values);
        }
        var blocked = new byte[parameters.Length];
        foreach (var (mode, tile, value) in TilePairs("enemyUnspawnableTilesTable"))
            blocked[mode * tiles + tile] = value;
        Add("metadata/enemyUnspawnableTiles.bin", blocked);
        Add("metadata/native_pushblock_properties.bin", properties);
        Add("metadata/interactableTiles.bin", parameters);
        Add("metadata/pushableTiles.bin", joined);
        Table("metadata/somaria_push_tiles", somaria.ToString());
        string selector = _ages ? "wActiveCollisions" : "wActiveGroup";
        Table("metadata/pushblock_profiles", $"# selector\tcount\tsource\n{selector}\t{profiles}\tobject_code/common/interactions/pushblock.s:@loadPushableTileProperties\n");
    }

    private void ReadDrops()
    {
        const int dropTypes = 16;
        Add("metadata/itemDrops.bin", [.. Bytes("itemDropTables", 144),
            .. PointerRows("itemDropProbabilityTable", 8, 8), .. PointerRows("itemDropSetTable", dropTypes, 32)]);
        Add("metadata/item_drop_magnet_speeds.bin", _ages ? [] : Bytes("itemDrop_magnetGlovePullSpeed", 8));
        var rules = new StringBuilder("# subid\tsubrosia-drop\tavailability-offset\tavailability-mask\ttreasure\tjoy-ring\tparameter\tdoubled-parameter\n");
        var visuals = new StringBuilder("# subid\ttile-base\tpalette\tanimation\n");
        int oamBank = PartOamBank;
        for (int id = 0; id < dropTypes; id++)
        {
            int subrosia = _ages ? id : _rom[_symbols["subrosiaDropSet"] + id];
            int a = _symbols["itemDropAvailabilityTable"] + id * 2;
            int r = _symbols["partCode01@itemDropTreasureTable"] + id * 4;
            rules.Append($"{id:x2}\t{subrosia:x2}\t{_rom[a]:x2}\t{_rom[a + 1]:x2}\t{_rom[r]:x2}\t{_rom[r + 1]:x2}\t{_rom[r + 2]:x2}\t{_rom[r + 3]:x2}\n");
            int frame = Pointer(_symbols["part01Animations"], id);
            int oam = Address(oamBank, Word(_symbols["part01OamDataPointers"] + _rom[frame + 1]));
            int sprite = _symbols["itemDrop_initGfx@spriteData"] + id * 2;
            int tile = _rom[_symbols["partData"] + 13] + _rom[sprite];
            visuals.Append($"{id}\t{tile}\t{_rom[sprite + 1] & 7}\t{_rom[frame]}@");
            AppendOam(visuals, oam);
            visuals.Append('\n');
        }
        Table("metadata/item_drop_rules", rules.ToString());
        Table("effects/item_drops", visuals.ToString());
        var conveyors = new StringBuilder("# collision-set\ttile\tangle\n");
        foreach (var (mode, tile, angle) in TilePairs("itemDropConveyorTilesTable"))
            conveyors.Append($"{mode}\t{tile:x2}\t{angle:x2}\n");
        Table("metadata/item_drop_conveyors", conveyors.ToString());
    }

    private void AppendOam(StringBuilder rows, int oam)
    {
        const int cellBytes = 4;
        for (int part = 0; part < _rom[oam]; part++)
        {
            if (part != 0) rows.Append(';');
            int p = oam + 1 + part * cellBytes;
            rows.Append($"{_rom[p]},{_rom[p + 1]},{_rom[p + 2]},{_rom[p + 3]}");
        }
    }
}
