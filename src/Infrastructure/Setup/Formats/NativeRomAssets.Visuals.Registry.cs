using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadEnemyHandlers()
    {
        var registry = new StringBuilder(_ages ? "# id\tsubid\tcollision-mode\tclassification\thandler\tenemy-name\tsource\n" : "# id\tsubid\tcollision-mode\tclassification\thandler\tenemy-name\tsource\n".Replace("\t", "\u0060t"));
        foreach (var binding in _symbols.EnemyHandlers)
        {
            int id = binding.Id, mode = _rom[_symbols["enemyData"] + 4 * id + 1];
            string handler = binding.Handler;
            registry.Append($"{id:x2}\t{binding.Sub:x2}\t{mode:x2}\t{(handler == "-" ? "unimplemented" : "ordered-implemented")}\t{handler}\t{binding.Name}\t");
            registry.Append($"constants/{(binding.Common ? "common" : _game)}/enemies.s:{binding.Name}");
            if (!_ages)
            {
                registry.Append($";data/enemyCodeTable.s:enemyCodeTable+${id * 2:x4}->{binding.Dispatch}");
                registry.Append($";data/seasons/enemyData.s:enemyData+${id * 4:x4}");
            }
            registry.Append('\n');
        }
        Table("objects/enemy_handler_registry", registry.ToString());
        if (!_ages) return;
        var spawns = new StringBuilder("# id`tsubid`tsource\n");
        void Spawn(int id, int sub, string source) => spawns.Append($"{id:x2}\t{sub:x2}\t{source}\n");
        Spawn(_rom[_symbols["patch_subid03@spawnBeetle"] + 16], 0, "object_code/ages/interactions/patch.s:@spawnBeetle");
        int boss = _symbols["group5Mapf5BeforeEventObjectData"] + 2;
        Spawn(_rom[boss], _rom[boss + 1], "objects/ages/enemyData.s:group5Mapf5BeforeEventObjectData");
        int hand = _symbols["floormaster_state1"];
        for (int sub = 1; sub < _rom[hand + 22]; sub++)
            Spawn(_rom[hand + 25], sub, "object_code/common/enemies/floorMaster.s:floormaster_state1");
        Spawn(_rom[_symbols["ironMask_state_switchHook@substate0"] + 14], 1, "object_code/ages/enemies/ironMask.s:ironMask_state_switchHook@substate0");
        int pincer = _symbols["pincer_state1"];
        for (int sub = 1; sub <= _rom[pincer + 1]; sub++)
            Spawn(_rom[pincer + 7], sub, "object_code/common/enemies/pincer.s:pincer_state1");
        for (int p = _symbols["targetCartCrystals@crystals"] + 2; _rom[p] != 0xfe; p += 4)
            Spawn(_rom[p], _rom[p + 1], "objects/ages/extraData3.s:targetCartCrystals");
        Table("objects/native_enemy_spawns", spawns.ToString());
        ReadStaffRoll();
    }

    private void ReadStaffRoll()
    {
        const string horizontal = "object_code/common/interactions/creditsTextHorizontal.s";
        int scripts = _symbols["horizontalCreditsText_scriptTable"], start = Pointer(scripts, 0);
        int layout = _symbols["horizontalCreditsText_65b1"];
        // name replacement rewinds by three bytes and can read across the script boundary.
        int length = _symbols["interactionCodeaf"] + 3 - start;
        var rows = new StringBuilder("# kind\tindex\tdata\tsource\n");
        rows.Append($"bytes\t0\t{Convert.ToHexString(_rom.AsSpan(start, length)).ToLowerInvariant()}\t{horizontal}:@script0..3 + clean-US boundary\n");
        for (int i = 0; i < 8; i++)
            rows.Append($"entry\t{i}\t{Pointer(scripts, i) - start},{_rom[layout + i * 2]},{_rom[layout + i * 2 + 1]}\t{horizontal}:horizontalCreditsText_scriptTable\n");
        for (int i = 0; i <= 0x1a; i++)
            rows.Append($"animation\t{i}\t{ObjectPose("interactionae", i)}\tdata/ages/interactionAnimations.s:interactionaeAnimations\n");
        Table("cutscenes/credits_horizontal", rows.ToString());
        rows.Clear().Append("# kind\tindex\tdata\tsource\n");
        // the sentinel is a byte, but the interpreter fetches an entire word.
        for (int i = 0; i <= 17; i++)
            rows.Append($"wait\t{i}\t{Word(_symbols["interactionCodeaf@data_66bc"] + i * 2)}\tobject_code/common/interactions/creditsTextVertical.s:@data_66bc + clean-US sentinel boundary\n");
        for (int i = 0; i < 17; i++)
        {
            int p = Pointer(_symbols["data_4556"], i);
            rows.Append($"oam\t{i}\t");
            rows.AppendJoin(';', Enumerable.Range(0, _rom[p]).Select(j =>
                string.Join(',', Enumerable.Range(0, 4).Select(k => _rom[p + 1 + j * 4 + k].ToString("x2")))));
            rows.Append($"\tdata/ages/data_4556.s:data_4556_{i:X} (counted contiguous bytes)\n");
        }
        Table("cutscenes/credits_vertical", rows.ToString());
    }
}
