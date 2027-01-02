using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadTables(NativeAssetIndex index)
    {
        if (_ages)
        {
            var fields = new StringBuilder("# symbol\tages-address\tseasons-address\tsource\n");
            foreach (string name in index.Ages.Addresses.Keys.Union(index.Seasons.Addresses.Keys)
                .Where(n => n.StartsWith('w') && (InWram(index.Ages, n) || InWram(index.Seasons, n))).Order(StringComparer.Ordinal))
            {
                static string Location(NativeSymbols symbols, string label) =>
                    symbols.Addresses.TryGetValue(label, out int ptr) ? ptr.ToString("x4") : "-";
                fields.Append($"{name}\t{Location(index.Ages, name)}\t{Location(index.Seasons, name)}\tinclude/wram.s:{name}\n");
            }
            _files.Add("common/metadata/wram_fields.tsv", Encoding.UTF8.GetBytes(fields.ToString()));
            static bool InWram(NativeSymbols symbols, string name) =>
                symbols.Addresses.TryGetValue(name, out int value) && value is >= 0xc000 and <= 0xdfff;
        }
        ReadCollisionTables();
        ReadEnemyCommon();
        ReadBehaviorTables();
        ReadSymmetry();
        ReadTimeWarp();
        ReadSimpleBridge();
        ReadWildTokay();
        ReadPatchAndTower();
        ReadAgesRooms();
        ReadTileFallbacks();
        ReadSeasonsRooms();
        ReadDarkRooms();
        ReadPuzzles();
        ReadDungeonParts();
        ReadLateBosses();
        ReadPlatforms();
        ReadPatterns();
        ReadBossTables();
        ReadWeapons();
        ReadItems();
        ReadSpecialEnemies();
        ReadSpecies();
    }

    private const int CollisionTypeCount = 32;
    private const int CollisionMaskBytes = CollisionTypeCount / 8;

    private int CollisionBit(string table, int id, int column) =>
        (_rom[_symbols[table] + id * CollisionMaskBytes + column / 8] >> (column % 8)) & 1;
    private int CollisionEffect(int mode, int column) =>
        _rom[_symbols["objectCollisionTable"] + mode * CollisionTypeCount + column];
    private int PartMode(int id) => _rom[_symbols["partData"] + id * 8 + 1] & 0x7f;

    private void ReadCollisionTables()
    {
        const string enemyMasks = "enemyActiveCollisions", partMasks = "partActiveCollisions";
        const string bridgeMask = "checkCollisionPosition_disallowSmallBridges@specialCollisions";
        const int enemyCount = 128, itemCount = 0x2c;
        string folder = $"data/{_game}/";
        void Records(string path, string header, string symbol, int count, int size, int column = -1)
        {
            var records = new StringBuilder("# ").Append(header).Append("\tsource\n");
            for (int id = 0; id < count; id++)
            {
                int at = _symbols[symbol] + id * size;
                string row = column < 0 ? Convert.ToHexStringLower(_rom.AsSpan(at, size)) : (_rom[at + column] & 0x7f).ToString("x2");
                records.Append($"{id:x2}\t{row}\t{folder}{symbol}.s:{symbol}+{id * size:x4}\n");
            }
            Table("metadata/object_collision_" + path, records.ToString());
        }
        Records("effects", "mode\teffects", "objectCollisionTable", _ages ? 0x7d : 0x73, CollisionTypeCount);
        Records("enemy_masks", "id\tmask", enemyMasks, enemyCount, CollisionMaskBytes);
        Records("part_masks", "id\tmask", partMasks, _ages ? 0x5a : 0x54, CollisionMaskBytes);
        Records("part_data", "id\tattributes", "partData", _ages ? 0x5b : 0x54, 8);
        Records("enemy_modes", "id\tmode", "enemyData", enemyCount, 4, 1);
        // keep the existing output path so a prior generated pack upgrades in place.
        Records("item_types", "id\tattributes", "itemAttributes", itemCount, 4);

        var rows = new StringBuilder("# index`tmask`tsource\n");
        for (int i = 0; i < 16; i++)
            rows.Append($"{i}\t{_rom[_symbols[bridgeMask] + i]:x2}\tcode/bank0.s:{bridgeMask}\n");
        Table("metadata/companion_collision_masks", rows.ToString());

        rows.Clear().Append("# damage-type\tflags\tinvincibility\tknockback\tstun\tsource\n");
        foreach (int type in new[] { 0x24, 0x28, 0x2c, 0x38, 0x3c })
        {
            int p = _symbols[DamageTable] + type;
            rows.Append($"{type:x2}\t{_rom[p]:x2}\t{_rom[p+1]:x2}\t{_rom[p+2]:x2}\t{_rom[p+3]:x2}\t{DamageSource}{DamageTable}+{type:x2}\n");
        }
        CommonTable("enemy_damage_status", rows.ToString());

        void Switch(string file, int id, bool eye = false)
        {
            rows.Clear().Append("# item\tenabled\teffect\t").Append(eye ? "invincibility" : "lockout").Append("\tsource\n");
            int mode = PartMode(id);
            int status = _rom[_symbols["collisionEffect31"] + 1];
            for (int col = 0; col < CollisionTypeCount; col++)
            {
                int effect = CollisionEffect(mode, col);
                int timer = eye ? _rom[_symbols[DamageTable] + status + 1] :
                    effect == 0x26 ? _rom[_symbols["collisionEffect26"] + 2] : 0;
                string path = !_ages && id == 3 ? "" : folder + "objectCollisionTable.s:";
                rows.Append($"{col:x2}\t{CollisionBit(partMasks, id, col)}\t{effect:x2}\t{timer:x2}\t{folder}partActiveCollisions.s:partActiveCollisions+{id * CollisionMaskBytes:x4};{path}objectCollisionTable+{mode * CollisionTypeCount + col:x4}");
                if (eye) rows.Append(";code/collisionEffects.s:collisionEffect31");
                rows.Append('\n');
            }
            Table("objects/" + file + "_collisions", rows.ToString());
        }
        Switch("part_orb", 3);
        Switch("part_switch", 5);
        if (!_ages) return;
        Switch("seed_shooter_eye_statue", 0x46, eye: true);
        rows.Clear().Append("# mode\tcollision\tenabled\teffect\tsource\n");
        foreach (int mode in new[] { 0x5a, 0x3d })
        for (int col = 0; col < CollisionTypeCount; col++)
            rows.Append($"{mode:x2}\t{col:x2}\t{CollisionBit(enemyMasks, 0x54, col)}\t{CollisionEffect(mode, col):x2}\t{folder}objectCollisionTable.s:mode{mode:x2};{folder}enemyActiveCollisions.s:enemy$54\n");
        Table("objects/ambi_guard_collisions", rows.ToString());
        void Parts(string name, params int[] ids)
        {
            rows.Clear().Append("# id\tcollision\tenabled\teffect\tsource\n");
            foreach (int id in ids)
            {
                int mode = PartMode(id);
                for (int col = 0; col < CollisionTypeCount; col++)
                    rows.Append($"{id:x2}\t{col:x2}\t{CollisionBit(partMasks, id, col)}\t{CollisionEffect(mode, col):x2}\t{folder}partActiveCollisions.s:part{id:x2};{folder}objectCollisionTable.s:mode{mode}\n");
            }
            Table($"effects/{name}_part_collisions", rows.ToString());
        }
        Parts("ramrock", 0x34, 0x35, 0x4f);
        Parts("octogon", 0x48, 0x55);
        Parts("blue_stalfos", 0x3d);
        Parts("plasmarine", 0x43);
        void Smog(string file, string label, int id, string kind, int small, int large)
        {
            rows.Clear().Append($"# collision\tenabled\t{kind}-effect\tlarge-effect\tsource\n");
            for (int col = 0; col < CollisionTypeCount; col++)
                rows.Append($"{col:x2}\t{CollisionBit(label, id, col)}\t{CollisionEffect(small, col):x2}\t{CollisionEffect(large, col):x2}\t{folder}{label}.s:{label}+{id * CollisionMaskBytes:x4};{folder}objectCollisionTable.s:mode{small:x2}/mode{large:x2}\n");
            Table(file, rows.ToString());
        }
        Smog("enemies/smog_collisions", enemyMasks, 0x7c, "cloud", 0x07, 0x4d);
        Smog("effects/smog_projectile_collisions", partMasks, 0x4a, "small", 6, 4);
    }

    private void CommonTable(string name, string text)
    {
        string path = "common/metadata/" + name + ".tsv";
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        if (_ages) _files.Add(path, bytes);
        else if (!bytes.AsSpan().SequenceEqual(_files[path]))
            throw new InvalidDataException($"Mismatched shared table {name}.");
    }
}
