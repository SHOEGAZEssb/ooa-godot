using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    // Fixed values describe the port's interaction contracts. Bind variable
    // addresses, item data, dialogue and sprite motion to the selected game.
    private void ObjectConstants(string name, params (string Key, int Value)[] entries)
    {
        var rows = new StringBuilder("# key\tvalue\n");
        foreach (var (key, value) in entries) rows.Append($"{key}\t{value}\n");
        Table("objects/" + name + "_constants", rows.ToString());
    }

    private void ReadShops()
    {
        int bush = _symbols["interactionCodece@mimicBush"];
        int heights = _symbols["interactionCodece@bushYOffsets"];
        ObjectConstants("business_scrub", ("overworld-bush", _rom[bush + 5]), ("interior-bush", _rom[bush + 9]),
            ("offset-0", (sbyte)_rom[heights]), ("offset-1", (sbyte)_rom[heights + 1]), ("offset-2", (sbyte)_rom[heights + 2]));
        int items = _symbols["interactionCodece@treasuresToSell"];
        var offers = new StringBuilder("# subid\tprice\ttreasure\tparameter\tprompt\tsource\n");
        for (int i = 0; i < (_ages ? 9 : 11); i++)
        {
            int priceIndex = _rom[_symbols["interactionCodece@rupeeValues"] + i];
            int price = Word(_symbols["getRupeeValue@rupeeValues"] + 2 * priceIndex);
            int prompt = _rom[_symbols["interactionCodece@offerItemTextIndices"] + i];
            offers.Append($"{i:x2}\t{int.Parse(price.ToString("x4"))}\t{HexFields(items + 2 * i, 2)}\t45{prompt:x2}" +
                "\tbusinessScrub.s:@rupeeValues/@treasuresToSell/@offerItemTextIndices\n");
        }
        Table("objects/business_scrub_all_offers", offers.ToString());
        ObjectConstants("vasu_shop", ("group", _ages ? 2 : 3), ("room", _ages ? 0xee : 0x91), ("textbox-position", 2),
            ("snake-proximity-radius", 24), ("red-snake-wait", 30), ("blue-snake-cable-timeout", 512),
            ("vasu-radius-y", 18), ("vasu-radius-x", 6), ("snake-radius", 6), ("a-button-point-offset", 10),
            ("ring-box-grab-mode", 2), ("ring-grab-mode", 1), ("obtained-ring-box-address", _symbols["wObtainedRingBox"]),
            ("rings-obtained-address", _symbols["wRingsObtained"]), ("rings-obtained-byte-count", 8),
            ("rings-appraised-address", _symbols["wNumRingsAppraised"]), ("linked-first-mask", 1),
            ("appraisal-cost", 20), ("duplicate-refund", 30), ("menu-close-wait", 10),
            ("appraisal-result-wait", 40), ("menu-exit-wait", 60), ("global-earned-slayer", 0), ("global-earned-wealth", 1),
            ("global-earned-victory", 2), ("global-got-slayer", 4), ("global-got-wealth", 5), ("global-got-victory", 6),
            ("global-obtained-ring-box", 8), ("global-appraised-hundredth", 9), ("ring-friendship", 0),
            ("ring-slayer", 52), ("ring-wealth", 53), ("ring-victory", 54), ("ring-hundredth", 56));
        int hole = _symbols["nextToOverworldKeyhole"], key = _symbols["interactionCode18@state0"];
        Table("objects/overworld_keyhole_constants",
            "# room-flag\tinformative-mask\tpush-counter\topen-sound\tno-key-text-id\tno-key-utf8-base64\tinteraction-id\tfirst-key\tinitial-speed-z\tgravity\thold-frames\tsource\n" +
            $"{_rom[hole + 4]:x2}\t20\t20\t{_rom[hole + 43]}\t5109\t{Base64(Dialogue(0x5109))}\t18\t42\t{(short)Word(key + 4)}" +
            $"\t{_rom[key + 19]}\t{_rom[key + 32]}\tinteractableTiles.s:nextToOverworldKeyhole;overworldKeySprite.s\n");
        if (!_ages) return;
        ObjectConstants("lynna_shop", ("syrup-group", 3), ("syrup-room", 0xed), ("syrup-radius-y", 18),
            ("syrup-radius-x", 7), ("syrup-cucco-left", 104), ("syrup-cucco-width", 32), ("syrup-cucco-home-x", 120),
            ("syrup-cucco-link-distance", 12), ("syrup-cucco-gravity", 32), ("syrup-cucco-hop-speed", -192),
            ("syrup-cucco-patrol-speed", 128), ("syrup-cucco-chase-speed", 512), ("group", 2), ("room", 0x5e),
            ("textbox-position", 0), ("item-collision-radius", 7), ("link-collision-radius", 6),
            ("grab-negative-point-offset", 6), ("grab-positive-point-offset", 5), ("shopkeeper-radius-y", 6),
            ("shopkeeper-radius-x", 20), ("a-button-point-offset", 10), ("selection-link-y-limit", 61),
            ("selection-x-radius", 13), ("theft-link-y", 105), ("bought-items-1-address", 0xc642),
            ("bought-items-2-address", 0xc643), ("dimitri-state-address", 0xc647), ("dimitri-saved-mask", 0x20),
            ("dimitri-disappear-mask", 0x40), ("global-can-buy-flute", 29), ("normal-gasha-bought-mask", 32),
            ("flute-stock-mask", 8), ("bombchu-owned-mask", 16), ("bombchu-missing-mask", 32), ("specialobject-dimitri", 12));
    }
}
