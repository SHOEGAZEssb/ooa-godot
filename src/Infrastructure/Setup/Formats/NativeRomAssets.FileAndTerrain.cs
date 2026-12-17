using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadFileAndTerrain()
    {
        const string init = "initialFileVariables";
        var variables = new StringBuilder("# variant\tindex\taddress\tvalue\tsource\n");
        foreach (string variant in new[] { "common", "standardGame", "heroGame", "linkedGame" })
        {
            if (!_ages && variant is "heroGame" or "linkedGame") continue;
            string label = variant == "common" ? init : init + "_" + variant;
            for (int p = _symbols[label], i = 0; _rom[p] != 0; p += 2, i++)
            {
                string symbol = _ages ? " / include/wram.s:" + _symbols.Files[init][_rom[p]].Label : "";
                variables.Append($"{variant}\t{i}\tc6{_rom[p]:x2}\t{_rom[p + 1]:x2}\tcode/fileManagement.s:{label}{symbol}\n");
            }
        }
        Table("metadata/new_file_initialization", variables.ToString());
        int info = _symbols["checkDisplayEraOrSeasonInfo"];
        const string header = "# variant-source`tdisplay-source`tsuppress-global-flag`toutdoors-mask`tlarge-indoors-mask`tpast-mask`tsent-back-address`tsource\n";
        string variantInfo = _ages ? $"tileset-past\toutdoors\t{_rom[info + 1]:x2}\t{BitMask(info + 24):x2}\t{BitMask(info + 21):x2}\t80\t{Word(info + 13):x4}" :
            $"room-pack-season\tgroup-zero\t{_rom[info + 1]:x2}\t00\t00\t00\t0000";
        Table("metadata/era_info", header + variantInfo + "\tcode/bank1.s:checkDisplayEraOrSeasonInfo;object_code/common/interactions/eraOrSeasonInfo.s:state0\n");
        const string drops = "object_code/common/parts/itemDrop.s:itemDrop_spawnEnemy";
        var enemies = new StringBuilder("# index`tenemy-id`tcollision-mode`tsource\n");
        int Collision(int id) => _rom[_symbols["enemyData"] + 4 * id + 1];
        for (int i = 0; i < 8; i++)
        {
            int id = _rom[_symbols["itemDrop_spawnEnemy@enemiesToSpawn"] + i];
            enemies.Append($"{i}\t{id:x2}\t{Collision(id):x2}\t{drops}@enemiesToSpawn+{i}\n");
        }
        Table("metadata/digging_enemies", enemies.ToString());
        int spawn = _symbols["itemDrop_spawnEnemy"];
        int tower = _ages ? 0x2d : _rom[spawn + 8], flags = _ages ? -1 : _rom[spawn + 13];
        Table("metadata/digging_enemy_override", "# flags`tenemy-id`tcollision-mode`tsource\n" +
            $"{flags}\t{tower:x2}\t{Collision(tower):x2}\t{drops}/ROM_SEASONS\n");
        if (_ages)
        {
            int p = _symbols["checkTilesetOverride@checkMakuTreeSaved"];
            int layout = _symbols["tilesetData"] + 0x24 * TilesetSize;
            Table("metadata/maku_tree_layout_override", "# group\troom\tflag-group\tflag-room\tflag-mask\tlayout-group\n" +
                $"0\t{_rom[p + 9]:x2}\t1\t{_rom[p + 13]:x2}\t{_rom[p + 16]:x2}\t{_rom[layout + 6]:x2}\n");
        }
        else
        {
            var stumps = new StringBuilder("# phase\tdirection\tprobe-y\tprobe-x\tspeed-raw\tspeed-z\ttarget-y\ttarget-x\tsource\n");
            int target = _symbols["data_6012"];
            foreach (var (phase, name) in new[] { ("enter", "checkLinkPushingAgainstTreeStump"), ("leave", "seasonsFunc_05_5ed3") })
            for (int i = 0; i < 4; i++)
            {
                int p = _symbols[name + "@relativeTile"] + 2 * i, speed = _symbols[name + "@speedValues"] + 3 * i;
                stumps.Append($"{phase}\t{i}\t{(sbyte)_rom[p]}\t{(sbyte)_rom[p + 1]}\t{_rom[speed]:x2}\t{(short)Word(speed + 1)}\t{_rom[target]}\t{_rom[target + 1]}\tobject_code/common/specialObjects/link.s:{name}\n");
            }
            Table("metadata/stump_jumps", stumps.ToString());
        }
        ReadKeyDoors();
    }

    private void ReadKeyDoors()
    {
        string Text(int id) => Base64(Regex.Replace(Dialogue(id), @"\\pos\(\d\)", ""));
        var texts = new StringBuilder("# index\tmask\ttext-id\tmessage-utf8-base64\tsource\n");
        const string label = "showInfoTextForTile@data";
        int TextId(int i) => 0x5100 + _rom[_symbols[label] + i * 2 + 1];
        for (int i = 0; i < 10; i++)
            texts.Append($"{i}\t{_rom[_symbols[label] + i * 2]:x2}\t{TextId(i):x4}\t{Text(TextId(i))}\tcode/interactableTiles.s:{label}+{i}\n");
        Table("metadata/tile_info_texts", texts.ToString());
        var doors = new StringBuilder("# closed-tile\tdirection\tkey-kind\tkey-graphic\topen-tile\troom-flag\topposite-room-flag\tpush-counter\tdoor-frame-wait\tdoor-sound\tkey-sound\tno-key-text-id\tno-key-utf8-base64\tactive-collisions\n");
        string[] directions = ["up", "right", "down", "left"];
        string modes = _ages ? "1,2,5" : "3,4";
        int command = _symbols["interactionCode1e@interleaveDoorTile"];
        for (int i = 0, p = _symbols["interactionCode1e@shutterTiles"]; i < 8; i++, p += 2)
        {
            int direction = i & 3, kind = i / 4, text = TextId(kind);
            doors.Append($"{_rom[p + 1]:x2}\t{directions[direction]}\t{(kind == 0 ? "small" : "boss")}\t{0x42 + kind:x2}\t{_rom[p]:x2}\t{1 << direction:x2}\t{1 << (direction ^ 2):x2}\t20\t{_rom[command + 38]}\t{_rom[command + 1]}\t94\t{text:x4}\t{Text(text)}\t{modes}\n");
        }
        Table("objects/dungeon_key_doors", doors.ToString());
        Table("objects/dungeon_key_blocks", "# closed-tile\tkey-graphic\topen-tile\troom-flag\tpush-counter\topen-sound\tkey-sound\tno-key-text-id\tno-key-utf8-base64\tpuff-sound\tactive-collisions\tsource\n" +
            $"1e\t42\ta0\t80\t20\t108\t94\t{TextId(2):x4}\t{Text(TextId(2))}\t152\t{modes}\tinteractableTiles.s:nextToKeyBlock\n");
    }
}
