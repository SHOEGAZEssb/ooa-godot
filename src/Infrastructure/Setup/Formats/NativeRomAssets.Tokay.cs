using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadTokay()
    {
        int rescue = _symbols["tokayWithDimitri1Script"];
        Table("objects/tokay_rescue_ember_placements", "# order\ty\tx\tsource\n" +
            $"0\t{HexFields(rescue + 59, 2)}\tscripts.s:tokayWithDimitri1Script\n" +
            $"1\t{HexFields(rescue + 64, 2)}\tscripts.s:tokayWithDimitri1Script\n");
        ObjectConstants("tokay_interaction", ("tokay-id", 0x48), ("room-flag-item", 0x20),
            ("dimitri-state-address", Word(rescue + 2)), ("dimitri-departure-speed", 80),
            ("dimitri-first-move-counter", _rom[rescue + 77]),
            ("dimitri-second-move-counter", _rom[_symbols["tokayWithDimitri2Script@runAway"] + 1]),
            ("treasure-sword", 5), ("treasure-harp", 0x11), ("treasure-shovel", 0x15),
            ("treasure-seed-satchel", 0x19), ("treasure-flippers", 0x2e), ("treasure-ember-seeds", 0x20),
            ("treasure-scent-seeds", 0x21), ("treasure-mystery-seeds", 0x24), ("treasure-trade-item", 0x41),
            ("treasure-scent-seedling", 0x4d), ("sound-get-item", 0x4c), ("sound-get-seed", 0x5e), ("sound-jump", 0x53));
        ObjectConstants("tokay_shop", ("group", 2), ("room", 0xe4), ("shop-item-id", 0x81),
            ("item-collision-radius", 6), ("treasure-shield", 1), ("treasure-feather", 0x17),
            ("global-bought-feather", 0x36), ("global-bought-bracelet", 0x37));
        var rows = new StringBuilder("# key\tvalue\tsource\n");
        foreach (var (speed, index) in new[] { ("020", 5), ("100", 40), ("180", 60), ("200", 80), ("300", 120) })
            rows.Append($"speed-{speed}\t{index}\tobjectSpeeds.s:SPEED_{speed}\n");
        int wave = _symbols["agesFunc_10_7298@playWaveSoundAtRandomIntervals_body@data"];
        for (int i = 0; i < 4; i++)
            rows.Append($"wave-{i}\t{_rom[wave + i]}\tbank10.s:playWaveSoundAtRandomIntervals_body\n");
        Table("objects/tokay_native_constants", rows.ToString());
        rows.Clear().Append("# index\tangle\tspeed-z\tgravity\tsource\n");
        for (int i = 0; i < 6; i++)
        {
            int path = _symbols["tokayRunStinkBagCutscene@jumpPaths"] + i * 4;
            rows.Append($"{i}\t{_rom[path]:x2}\t{(short)Word(path + 1)}\t{_rom[path + 3]}\ttokay.s:tokayRunStinkBagCutscene@jumpPaths\n");
        }
        Table("objects/tokay_cook_paths", rows.ToString());
        int script = _symbols["pirateSubid4Script_insertEyeball"], open = _symbols["pirate_openEyeballCave"];
        int treasure = _rom[_symbols["interactionCodec4@state3"] + 19], push = _rom[_symbols["interactionCodec4@resetPushCounter"] + 3];
        Table("objects/tokay_eyeball_slot",
            "# group\troom\tid\tsubid\troom-flag\ttreasure\tpush-delay\teye-y\teye-x\teye-wait\tshake-frames\tshake-wait\topen-wait\topen-position\topen-tiles\tpuff-y\tpuff-x\tsource\n" +
            $"1\tba\tc4\t04\t{_rom[script + 1]:x2}\t{treasure:x2}\t{push}\t{HexFields(script + 5, 2)}\t60\t{_rom[script + 13]}\t120\t60" +
            $"\t{_rom[open + 1]:x2}\t{_rom[open + 3]:x2},{_rom[open + 9]:x2},{_rom[open + 15]:x2}\t{HexFields(script + 16, 2)}" +
            "\tobject_code/ages/interactions/pirate.s:@subid4Init/@state3;scripts/ages/scripts.s:pirateSubid4Script_insertEyeball;" +
            "scripts/ages/scriptHelper.s:pirate_openEyeballCave\n");
    }
}
