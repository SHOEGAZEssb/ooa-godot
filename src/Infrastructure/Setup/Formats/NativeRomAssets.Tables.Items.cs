using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadItems()
    {
        var rows = new StringBuilder("# item-id\tusage\tinput\tsource\n");
        const string usage = "itemUsageParameterTable";
        for (int id = 0; id < 32; id++)
        {
            int p = id * 2;
            int request = Operand(usage, p + 1);
            string input = request == (byte)_symbols["wGameKeysJustPressed"] ? "just-pressed" : "held";
            rows.Append($"{id:x2}\t{Operand(usage, p):x2}\t{input}\tdata/{_game}/itemUsageTables.s:{usage}+{p:x2}\n");
        }
        Table("metadata/parent_item_usage", rows.ToString());

        rows.Clear().Append("# enemy-id\ttarget\tsource\n");
        for (int id = 0; id < 128; id++)
        {
            int target = Operand("bombchuTargets", id / 8) >> (id % 8) & 1;
            rows.Append($"{id:x2}\t{target}\tdata/{_game}/bombchuTargets.s:bombchuTargets+{id / 16 * 2}\n");
        }
        Table("metadata/bombchu_targets", rows.ToString());

        rows.Clear().Append("# kind\tdirection\ty\tx\tsource\n");
        void BombchuOffsets(string kind, string symbol)
        {
            string label = symbol[symbol.IndexOf('@')..];
            for (int d = 0; d < 4; d++)
                rows.Append($"{kind}\t{d}\t{(sbyte)Operand(symbol, d * 2)}\t{(sbyte)Operand(symbol, d * 2 + 1)}\tobject_code/common/items/bombchus.s:{label}\n");
        }
        BombchuOffsets("front", "bombchuGetTileCollisions@offsets");
        BombchuOffsets("normal", "bombchuSetPositionInFrontOfLink@normalOffsets");
        BombchuOffsets("sidescroll", "bombchuSetPositionInFrontOfLink@sidescrollOffsets");
        Table("metadata/bombchu_offsets", rows.ToString());

        rows.Clear().Append("# name\tvalue\tsource\n");
        int start = _symbols["itemCode0d"];
        int B(int offset) => _rom[start + offset];
        const string origin = "object_code/common/items/bombchus.s;object_code/common/itemParents/bombsBraceletParent.s:parentItemCode_bombchu";
        void Mechanic(string key, int value) => rows.Append($"{key}\t{value}\t{origin}\n");
        Mechanic("initial-wait", B(0x5d));
        Mechanic("initial-fuse", B(0x60));
        Mechanic("initial-vision", B(0x64));
        Mechanic("initial-turn", B(0x6a));
        Mechanic("search-speed", B(0x59));
        Mechanic("target-radius", B(0x2be));
        Mechanic("target-wait", B(0x2c4));
        Mechanic("target-speed", B(0x2c8));
        Mechanic("vision-step", B(0x2f1));
        Mechanic("vision-limit", B(0x2f3));
        Mechanic("vision-reset", B(0x2f7));
        Mechanic("topdown-gravity", B(0x1c));
        Mechanic("sidescroll-gravity", B(0x35));
        Mechanic("motion-gravity", B(0xea));
        Mechanic("chase-counter", B(0xd0));
        Mechanic("homing-frame-mask", B(0xe2));
        Mechanic("wall-jump-speed-z", (short)(B(0x117) | B(0x11a) << 8));
        Mechanic("child-limit", Operand("parentItemCode_bombchu", _ages ? 40 : 26));
        Table("metadata/bombchu_mechanics", rows.ToString());

        rows.Clear().Append("# weight\tgravity\tinitial-speed-z\tspeed-raw\ttoss-speed-raw\tsource\n");
        const int directions = 4, probesPerDirection = 4, offsetBytes = 2;
        Add("metadata/bracelet_heavy_probes.bin", _rom.AsSpan(_symbols["data_649a"],
            directions * probesPerDirection * offsetBytes).ToArray());
        start = _symbols["itemWeights"];
        for (int i = 0; i < 6; i++)
        {
            int p = i * 4;
            rows.Append($"{i}\t{B(p)}\t{B(p + 1) - 256}\t{B(p + 2)}\t{B(p + 3)}\tobject_code/common/items/commonBombAndBraceletCode.s:itemWeights+{p}\n");
        }
        Table("metadata/bracelet_weights", rows.ToString());

        rows.Clear().Append("# weight\tframe\tdirection\tz\tx\tsource\n");
        const string lifted = "updateGrabbedObjectPosition@liftedObjectPositions";
        start = _symbols[lifted];
        for (int weight = 0; weight < 5; weight++)
        for (int frame = 0; frame < 4; frame++)
        for (int d = 0; d < 4; d++)
        {
            int p = (weight * 16 + frame * 4 + d) * 2;
            rows.Append($"{weight}\t{frame}\t{d}\t{(sbyte)B(p)}\t{(sbyte)B(p + 1)}\tobject_code/common/itemParents/commonCode.s:@liftedObjectPositions+{p}\n");
        }
        Table("metadata/bracelet_weight_offsets", rows.ToString());

        rows.Clear().Append("# direction\tx\ty\tz-subtract\tz-radius\tsource\n");
        start = _symbols["_getLinkPositionPlusDirectionOffset@positionOffsets"];
        int subtract = Operand("_getLinkPositionPlusDirectionOffset", 25), radius = Operand("_checkCollisionWithHAndD", 13);
        for (int d = 0; d < 4; d++)
            rows.Append($"{d}\t{(sbyte)B(d * 2 + 1)}\t{(sbyte)B(d * 2)}\t{subtract}\t{radius}\tcode/bank0.s:_getLinkPositionPlusDirectionOffset;_checkCollisionWithHAndD\n");
        Table("metadata/bracelet_grab_geometry", rows.ToString());

        rows.Clear().Append("# kind`tindex`tsubindex`toffset-y`toffset-x`tradius-y`tradius-x`tsource\n");
        int oamBank = _symbols[_ages ? "oamData4c000" : "oamData48000"];
        for (int d = 0; d < 4; d++)
        {
            int pose = oamBank + (Word(_symbols["specialObject00OamDataPointers"] + (8 + d) * 2) & BankMask);
            rows.Append($"attack-pose\t{d}\t0\t{(sbyte)_rom[pose + 1] - 8}\t{(sbyte)_rom[pose + 2]}\t0\t0\tdata/{_game}/specialObjectAnimationData.s:specialObject00OamDataPointers\n");
        }
        void Offsets(string type, string label, int count, int subcount, int stride)
        {
            start = _symbols[label];
            for (int i = 0; i < count; i++)
            for (int sub = 0; sub < subcount; sub++)
            {
                int p = (i * subcount + sub) * stride;
                rows.Append($"{type}\t{i}\t{sub}\t{(sbyte)B(p)}\t{(sbyte)B(p + 1)}\t{(stride == 4 ? B(p + 2) : 0)}\t{(stride == 4 ? B(p + 3) : 0)}\t{label}\n");
            }
        }
        Offsets("shovel-child", "parentItemCode_shovel@offsets", 4, 1, 2);
        Offsets("shield-collision", "checkEnemyAndPartCollisions@shieldPositionOffsets", 4, 1, 4);
        Offsets("bracelet-lift", lifted, 4, 4, 2);
        Offsets("sword-tile", "tryBreakTileWithSword@linkOffsets", 9, 1, 2);
        Table("metadata/link_item_offsets", rows.ToString());

        rows.Clear().Append("# index\tradius-y\tradius-x\toffset-y\toffset-x\tsource\n");
        start = _symbols["biggoronSwordArcData"];
        for (int i = 0; i < 8; i++)
        {
            int p = i * 4;
            rows.Append($"{i}\t{B(p)}\t{B(p + 1)}\t{(sbyte)B(p + 2)}\t{(sbyte)B(p + 3)}\tobject_code/common/items/postUpdate.s:biggoronSwordArcData+{p}\n");
        }
        Table("metadata/biggoron_sword_arcs", rows.ToString());

        rows.Clear().Append("# kind`tindex`tsubindex`tvalue-a`tvalue-b`tvalue-c`tvalue-d`tsource\n");
        const string swing = "label_07_227@data";
        start = _symbols[swing];
        for (int i = 0; i < 16; i++)
            rows.Append($"animation\t{i / 4}\t{i % 4}\t{B(i) & 7}\t0\t0\t0\tobject_code/common/items/postUpdate.s:updateSwingableItemAnimation.@data\n");
        start = _symbols["swordArcData"];
        for (int i = 0; i < 28; i++)
        {
            int p = i * 4;
            rows.Append($"arc\t{i}\t0\t{B(p)}\t{B(p + 1)}\t{(sbyte)B(p + 2)}\t{(sbyte)B(p + 3)}\tobject_code/common/items/postUpdate.s:swordArcData\n");
        }
        start = _symbols["itemCode05@swordSounds"];
        for (int i = 0; i < 8; i++)
            rows.Append($"sound\t{i}\t0\t{B(i):x2}\t0\t0\t0\tobject_code/common/items/sword.s:@swordSounds\n");
        for (int pose = 0; pose < 8; pose++)
        {
            int offset = Word(_symbols["item05OamDataPointers"] + pose * 2) & BankMask;
            start = oamBank + offset;
            for (int i = 0; i < B(0); i++)
            {
                int p = 1 + i * 4;
                rows.Append($"oam\t{pose}\t{i}\t{(sbyte)B(p)}\t{(sbyte)B(p + 1)}\t{B(p + 2)}\t{B(p + 3):x2}\tdata/itemOamData.s:itemOamData{0x4c000 + offset:x}\n");
            }
        }
        Table("metadata/sword_presentation", rows.ToString());

        rows.Clear().Append("# collision-set`tkind`tlist-id`torder`ttile`tterminal`tsource\n");
        int clinks = _symbols["clinkSoundTable"];
        string[] names = _ages ? ["overworld", "indoors", "indoors", "sidescrolling", "overworld", "indoors"]
            : ["overworld", "subrosia", "makutree", "indoors", "indoors", "sidescrolling"];
        for (int i = 0; i < names.Length; i++)
        {
            int p = Pointer(clinks, i);
            foreach (string kind in new[] { "bombable", "silent" })
            {
                for (int order = 0; ; order++)
                {
                    if (order >= 32) throw new System.IO.InvalidDataException($"Missing {_game} clink list terminator.");
                    int tile = _rom[p++];
                    rows.Append($"{i}\t{kind}\t{names[i]}\t{order}\t{tile:x2}\t{(tile == 0 ? 1 : 0)}\tdata/{_game}/tile_properties/clinkSounds.s:clinkSoundTable\n");
                    if (tile == 0) break;
                }
            }
        }
        Table("metadata/sword_clink_tiles", rows.ToString());

        start = _symbols["parentItemCode_satchel@state0"];
        int noRaft = B(5) == 0xca ? 1 : 0;
        int noDiving = B(11) == 0xc2 ? 1 : 0;
        Table("metadata/seed_satchel_parent", "# rejects-underwater`trejects-raft`tsource\n" +
            $"{noDiving}\t{noRaft}\tobject_code/common/itemParents/seedsParent.s:parentItemCode_satchel@state0\n");
        if (!_ages) return;

        rows.Clear().Append("# index\tvalue\tsource\n");
        start = _symbols[swing];
        for (int i = 0; i < 24; i++)
            rows.Append($"{i}\t{B(i):x2}\tobject_code/common/items/postUpdate.s:updateSwingableItemAnimation/@data+{i}\n");
        Table("metadata/somaria_swing_selector", rows.ToString());

        rows.Clear().Append("# direction\ty\tx\tsource\n");
        start = _symbols["itemCode04@somariaCreationOffsets"];
        for (int d = 0; d < 4; d++)
            rows.Append($"{d}\t{(sbyte)B(d * 2)}\t{(sbyte)B(d * 2 + 1)}\tobject_code/ages/items/caneOfSomaria.s:somariaCreationOffsets+{d * 2}\n");
        Table("metadata/somaria_creation_offsets", rows.ToString());

        start = _symbols["itemCode04"];
        Table("metadata/somaria_lifecycle", "# phase-sound\tmove-sound\tnormal-speed\tnormal-frames\tglove-speed\tglove-frames\tsource\n" +
            $"{B(0x82):x2}\t{B(0xea):x2}\t{B(0xd8):x2}\t{B(0xd7)}\t{B(0xe2):x2}\t{B(0xe1)}\tobject_code/ages/items/caneOfSomaria.s:itemCode18\n");
        Table("metadata/somaria_placement", "# create-parameter\ttile\tcollision\tz-subtract\tz-boundary\tforbidden-group\tforbidden-room\talign-y\tsource\n" +
            $"{B(0x25)}\t{B(0x1f8):x2}\t{B(0x1fc):x2}\t1\t{B(0x1cc):x2}\t{B(0x1bd)}\t{B(0x1c4):x2}\t-2\tobject_code/ages/items/caneOfSomaria.s:checkBlockCanAppear/createBlockIfNotOnHazard/alignOnTile\n");

        rows.Clear().Append("# direction\ty\tx\tz\tplacement-offset\tsource\n");
        start = _symbols["itemCode0a@offsetsTable"];
        for (int d = 0; d < 4; d++)
            rows.Append($"{d}\t{(sbyte)B(d * 3)}\t{(sbyte)B(d * 3 + 1)}\t{(sbyte)B(d * 3 + 2)}\t{(sbyte)Operand("switchHookState3@data", d)}\tobject_code/ages/items/switchHook.s:itemCode0a@offsetsTable;switchHookState3@data\n");
        Table("metadata/switch_hook_offsets", rows.ToString());

        rows.Clear().Append("# level\titem-id\tchain-id\thelper-id\tspeed-raw\textension-frames\tretracted-frames\tlift-frames\tsound-mask\tflight-sound\texchange-sound\tdiamond-tile\tsomaria-tile\tbreak-source\tsource\n");
        start = _symbols["itemCode0bPost"];
        for (int level = 1; level <= 2; level++)
        {
            int p = level == 1 ? 0x97 : 0xa0;
            rows.Append($"{level}\t{B(4):x2}\t{B(0xf9):x2}\t{B(0x213):x2}\t{B(p + 1)}\t{B(p)}\t{B(0x15c)}\t{B(0x152)}\t{B(0x31d)}\t{B(0x320):x2}\t{B(0x1fd):x2}\t{B(0x2e5):x2}\t{B(0x32d):x2}\t{B(0x1ac):x2}\tobject_code/ages/items/switchHook.s:itemCode0a;switchHookState3\n");
        }
        Table("metadata/switch_hook", rows.ToString());
    }
}
