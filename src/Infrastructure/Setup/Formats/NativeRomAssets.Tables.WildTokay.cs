using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadWildTokay()
    {
        if (!_ages) return;
        var rows = new StringBuilder("# level\trandom-index\tpattern\tleft-count\tright-count\n");
        for (int level = 0; level < 5; level++)
        for (int random = 0; random < 16; random++)
        {
            int pattern = Operand("interactionCode70@table", level * 16 + random);
            byte[] data = Bytes("interactionCode70@data_5898", 4, pattern * 4);
            rows.Append($"{level}\t{random}\t{pattern}\t{data[0]},{data[1]}\t{data[2]},{data[3]}\n");
        }
        Table("objects/wild_tokay_patterns", rows.ToString());
        rows.Clear().Append("# order\ttile\tpacked-position\n");
        byte[] tiles = Bytes("interactionCode70@tilesToReplaceOnStart", 12);
        for (int i = 0; i < tiles.Length; i += 2)
            rows.Append($"{i / 2}\t{tiles[i]:x2}\t{tiles[i + 1]:x2}\n");
        Table("objects/wild_tokay_start_tiles", rows.ToString());

        rows.Clear().Append("# key\tvalue\n");
        void Value(string key, int value) => rows.Append($"{key}\t{value}\n");
        int Wild(int offset) => Operand("interactionCode70", offset);
        int Script(int offset) => Operand("tokayGameManagerScript_present", offset);
        byte[] past = Bytes("interactionCode70@substate6@pastWarpDest", 5);
        byte[] present = Bytes("interactionCode70@substate6@presentWarpDest", 5);
        byte[] pair = Bytes("wildTokayObjectTable@tokayOnBothSides", 9);
        Value("group-past-manager", past[0] & 0x7f);
        Value("room-past-manager", past[1]);
        Value("group-present-manager", present[0] & 0x7f);
        Value("room-present-manager", present[1]);
        Value("wild-controller-id", Operand("tokayRunSubid19@substate0", 16));
        Value("wild-participant-subid", pair[2]);
        Value("room-flag-event", 1 << (Operand("interactionCode48@initSubid0d", 4) >> 3 & 7));
        Value("room-flag-secondary", 1 << 7);
        Value("wild-level-address", Word(_symbols["interactionCode70@state0"] + 10));
        Value("treasure-bombs", Operand("bombUpgradeFairy_giveBombUpgrade", 8));
        Value("treasure-bracelet", Operand("tokayGameManagerScript_past", 6));
        Value("global-finished-game", Script(1));
        Value("global-began-secret", Script(16));
        Value("global-done-secret", Script(12));
        Value("sound-open-chest", _rom[_symbols["tokayInitMeatAccessory"] - 4]);
        Value("sound-whistle", Wild(0xc7));
        Value("sound-success", Wild(0xdb));
        Value("sound-error", Wild(0xe6));
        Value("participant-left-x", pair[4]);
        Value("participant-right-x", pair[8]);
        Value("participant-start-y", pair[3]);
        Value("participant-animation", InteractionGraphics(pair[1], pair[2]).Default);
        Value("game-link-y", Operand("interactionCode48@initSubid0d", 19));
        Value("game-link-x", Operand("interactionCode48@initSubid0d", 23));
        Value("game-return-position", past[3]);
        for (int level = 0; level < 5; level++)
            Value($"wild-cycle-count-level-{level}", Operand("interactionCode70@var3bValues", level));
        Value("game-spawn-delay", Wild(0xbf));
        Value("game-start-delay", Wild(0x71));
        Value("game-fade-in-delay", Wild(0x9a));
        Table("objects/wild_tokay_constants", rows.ToString());
    }
}
