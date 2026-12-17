using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadLynnaStock()
    {
        if (!_ages) return;
        ReadLibraryReaders();
        ReadTingle();
        var rows = new StringBuilder("# subid\torder\ty\tx\tprice-tile\tprice\ttreasure\tparameter\tprompt-text\titem-text\tsprite\ttile-base\tpalette\tanimation-index\tencoded-animation\treplacement-address\treplacement-mask\treplacement-subid\treplacement-x-offset\n");
        var placements = _placements.Where(o => o.Op == 2 && o.Id == 0x47).ToDictionary(o => o.Sub,
            o => (Order: o.Sub switch { 1 => 0, 3 => 1, 4 => 2, 0 => 3, 2 => 4, 0x15 => 5, _ => o.Sub - 5 }, o.Y, o.X));
        for (int i = 0; i < 3; i++)
        {
            int p = _symbols["syrupScript_spawnShopItems"] + i * 5;
            placements.Add(_rom[p + 2], (i + 6, _rom[p + 3], _rom[p + 4]));
        }
        foreach (int sub in new[] { 7, 8, 9, 10, 11, 0, 2, 5, 6, 0x14, 0x15, 1, 3, 4, 0x0d, 0x11, 0x12, 0x13, 0x0e, 0x0f, 0x10 })
        {
            var (order, y, x) = placements.TryGetValue(sub, out var item) ? item : (-1, 0, 0);
            int tile = _rom[_symbols["shopItemGetTilesForRupeeDisplay@itemPricePositions"] + 2 * sub];
            int priceId = _rom[_symbols["shopItemPrices"] + sub];
            int bcd = Word(_symbols["getRupeeValue@rupeeValues"] + 2 * priceId);
            int price = (bcd >> 8) * 100 + ((bcd >> 4) & 15) * 10 + (bcd & 15);
            int reward = _symbols["shopItemTreasureToGive"] + sub * 2, replace = _symbols["shopItemReplacementTable"] + sub * 4;
            int prompt;
            if (sub is >= 7 and <= 11) prompt = BigWord(Pointer(_symbols["syrupScript_purchaseItem"] + 2, sub - 7) + 1);
            else
            {
                int entry = Pointer(_symbols["shopkeeperScript_purchaseItem"] + 2, sub);
                prompt = 0x0e00 | _rom[entry + (sub is 0 or 0x14 ? 11 : 1)];
            }
            int text = _rom[_symbols["shopItemTextTable"] + sub];
            var props = InteractionGraphics(0x47, sub);
            rows.Append($"{sub:x2}\t{order}\t{y}\t{x}\t{tile:x2}\t{price}\t{_rom[reward]:x2}\t{_rom[reward + 1]:x2}\t{prompt:x4}\t{text:x4}\t");
            rows.Append($"{SpriteName(props)}\t{props.Tiles:x2}\t{props.Palette:x2}\t{props.Default:x2}\t{ObjectPose("interaction60", props.Default)}\t");
            rows.Append($"c6{_rom[replace]:x2}\t{_rom[replace + 1]:x2}\t{_rom[replace + 2]:x2}\t{_rom[replace + 3]}\n");
        }
        Table("objects/lynna_shop_items", rows.ToString());
    }

    private void ReadLibraryReaders()
    {
        var rows = new StringBuilder("# id\tsubid\tradius-y\tradius-x\tinitial-animation\talways-update\tsolid-mark\tbefore-text\tafter-text\tbefore-message\tafter-message\n");
        void Reader(int id, int sub, string init, int group, int before, int after, int radiusY = 0, int radiusX = 0, bool solid = false)
        {
            int p = _symbols[init];
            int Text(int offset) => _rom[p + group] * 256 + _rom[p + offset];
            bool carpenter = id == 0x9a;
            int a = carpenter ? 0 : Text(before), b = carpenter ? 0 : Text(after);
            int pose = carpenter ? _rom[_symbols["interactionCode9a@animationsForBridgeBuildCutsceneStart"] + sub] : 0;
            rows.Append($"{id:x2}\t{sub:x2}\t{radiusY:x2}\t{radiusX:x2}\t{pose}\t{(carpenter ? 1 : 0)}\t{(solid ? 1 : 0)}\t");
            rows.Append($"{a:x4}\t{b:x4}\t{(a == 0 ? "" : Base64(Dialogue(a)))}\t{(b == 0 ? "" : Base64(Dialogue(b)))}\n");
        }
        Reader(0x3b, 7, "interactionCode3b@initSubid07", 16, 6, 10, solid: true);
        Reader(0xab, 14, "zora_subid0E@state0", 9, 16, 20);
        Reader(0x3c, 11, "interactionCode3c@initSubid0b", 20, 10, 14, solid: true);
        int librarian = _symbols["interactionCode2a@state0"];
        Reader(0x2a, 0, "interactionCode2a@state0", 9, 23, 27, _rom[librarian + 13], _rom[librarian + 16]);
        int radius = _rom[_symbols["interactionCode9a@initSubid09"] + 17];
        Reader(0x9a, 9, "interactionCode9a@initSubid09", 0, 0, 0, radius, radius, true);
        Table("objects/library_readers", rows.ToString());
        var first = _placements.Single(o => o.Group == 5 && o.Room == 0xe4 && o.Id == 0xb4);
        const int podiumCount = 6;
        int paths = _symbols["interactionCodeb4@bookPathLists"];
        rows.Clear().Append("# subid\ty\tx\tpath\ttext-id\tmessage\n");
        for (int i = 0; i < podiumCount; i++)
        {
            int position = _symbols["interactionCodeb4@podiumPositions"] + 2 * (podiumCount - 1 - i);
            int y = i == 0 ? first.Y : _rom[position], x = i == 0 ? first.X : _rom[position + 1];
            int text = 0x1200 | _rom[_symbols["interactionCodeb4@textTable"] + i];
            rows.Append($"{i}\t{y:x2}\t{x:x2}\t");
            for (int p = paths + i + _rom[paths + i]; _rom[p] != 0; p++) rows.Append(_rom[p]).Append(',');
            rows.Append($"0\t{text:x4}\t{Base64(Dialogue(text))}\n");
        }
        Table("objects/library_paths", rows.ToString());
    }

    private void ReadTingle()
    {
        var tingle = _placements.Single(o => o.Group == 0 && o.Room == 0x79 && o.Id == 0xc8);
        int init = _symbols["interactionCodec8@state0"], fall = _symbols["interactionCodec8@state2"];
        int leap = _symbols["interactionCodec8@state4"], balloon = _symbols["partCode44@state0"];
        int pop = _symbols["partCode44@beenHit"], sparkle = _symbols["objectCreateSparkle"];
        int script = _symbols["tingleScript"], friend = _symbols["tingleScript@willBeFriend"];
        int satchel = _symbols["tingleScript@giveSatchelUpgrade"], postgame = _symbols["tingleScript@postgame"];
        int part = _rom[init + 53], id = _rom[sparkle + 5], sub = _rom[sparkle + 8];
        var star = InteractionGraphics(id, sub);
        var explosion = InteractionGraphics(_rom[pop + 10], _rom[pop + 14]);
        var balloonGraphic = new VisualActor(VisualDomain.Part, (byte)part, 0).Resolve(_rom, _symbols);
        int chart = BigWord(friend + 5), upgrade = BigWord(satchel + 21);
        string offsets = string.Join(';', new[] { 28, 38, 48 }.Select(i => $"{(sbyte)_rom[leap + i]},{(sbyte)_rom[leap + i + 1]}"));
        int hit = _symbols["partActiveCollisions"] + part * 4;
        string collisions = string.Concat(Enumerable.Range(0, 32).Select(i => (_rom[hit + i / 8] >> (i % 8)) & 1));
        Table("objects/tingle", "# group\troom\tid\tsubid\tballoon-part\tinitial-z\tballoon-counter\tballoon-speed-z\tfall-wait\tfall-gravity\tkooloo-speed-z\tkooloo-gravity\tkooloo-sparkle-interaction\tkooloo-sparkle-subid\tkooloo-sparkle-angle\tkooloo-sparkle-offsets\tkooloo-sparkle-sprite\tkooloo-sparkle-tile-base\tkooloo-sparkle-palette\tkooloo-sparkle-animation\tpost-chart-wait\tupgrade-glow-wait\tseed-threshold\tmet-flag\tupgrade-flag\tbegan-secret-flag\tdone-secret-flag\tisland-chart-treasure\tisland-chart-object\tsatchel-treasure\tsatchel-upgrade-object\tballoon-tile-base\tballoon-palette\texplosion-sprite\texplosion-tile-base\texplosion-palette\texplosion-y-offset\texplosion-x-offset\tballoon-active-collisions\tsecret-index\treturn-secret-index\tsource\n" +
            $"{tingle.Group}\t{tingle.Room:x2}\t{tingle.Id:x2}\t{tingle.Sub:x2}\t{part:x2}\t{(sbyte)_rom[balloon + 13]}\t{_rom[balloon + 6]}\t{(short)Word(balloon + 15)}\t" +
            $"{_rom[fall + 4]}\t{_rom[_symbols["interactionCodec8@state1"] + 9]}\t{(short)Word(leap + 22)}\t{_rom[leap + 58]}\t{id:x2}\t{sub:x2}\t{_rom[leap + 36]:x2}\t" +
            $"{offsets}\t{SpriteName(star)}\t{star.Tiles}\t{star.Palette}\t{star.Default}\t{DelayFrames[_rom[friend + 14] & 15]}\t{DelayFrames[_rom[satchel + 19] & 15]}\t" +
            $"{_rom[init + 42]}\t{_rom[script + 7]:x2}\t{_rom[friend + 54]:x2}\t{_rom[postgame + 29]:x2}\t{_rom[postgame + 41]:x2}\t" +
            $"{chart >> 8:x2}\t{_symbols.Treasures[(ushort)chart]}\t{upgrade >> 8:x2}\t{_symbols.Treasures[(ushort)upgrade]}\t{balloonGraphic.Tiles}\t{balloonGraphic.Palette}\t" +
            $"{SpriteName(explosion)}\t{explosion.Tiles}\t{explosion.Palette}\t{(sbyte)_rom[pop + 17]}\t{(sbyte)_rom[pop + 16]}\t{collisions}\t{_rom[postgame + 14]:x2}\t{_rom[postgame + 39]:x2}\t" +
            "object_code/ages/interactions/tingle.s:interactionCodec8+objectCreateSparkle;object_code/ages/interactions/sparkle.s:interactionCode84;code/bank0.s:objectCreateSparkle;" +
            "tingleBalloon.s:partCode44;explosion.s:interactionCode56;interactionData.s:INTERAC_SPARKLE/INTERAC_EXPLOSION;interactionAnimations.s:interaction84Animations/interaction56Animations;" +
            "gfxHeaders.s:GFXH_COMMON_SPRITES;partActiveCollisions.s:0x44;itemCollisionTypes.s:ITEMCOLLISION_SWORD_BEAM;itemAttributes.s:ITEM_SWORD_BEAM/ITEM_28/ITEM_RICKY_TORNADO;" +
            "scripts.s:tingleScript;constants/common/secrets.s:TINGLE_SECRET/TINGLE_RETURN_SECRET\n");
    }
}
