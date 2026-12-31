using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadTimeWarp()
    {
        if (!_ages) return;
        var rows = new StringBuilder("# kind\tkey\tvalue\tsource\n");
        for (int i = 0; i < 10; i++)
        {
            int p = _symbols["invalidTimewarpTileList"] + i * 2;
            rows.Append($"tile\t{_rom[p]:x2}\t{_rom[p + 1]:x2}\ttimewarpInvalidTiles.s:invalidTimewarpTileList:{i + 4}\n");
        }
        for (int room = 0; room < RoomsPerGroup; room++)
        {
            int bits = Operand("func_03_7244@sentBackByStrangeForceTable", room / 8);
            if ((bits & 1 << (room % 8)) != 0)
                rows.Append($"room\t{room:x2}\t01\tmiscCutscenes.s:@sentBackByStrangeForceTable:{2528 + room / 16}\n");
        }
        int text = Word(_symbols["warpTransition6"] + 241);
        rows.Append($"text\t{text:x4}\t{Base64(Dialogue(text))}\tlink.s:warpTransition6\n");
        foreach (var site in _symbols.Files["timewarp-solids"])
            rows.Append($"solid-npc\t{site.Lines[0]:x2}\t01\t{site.Label}:{site.Lines[1]}:objectMarkSolidPosition\n");
        Table("objects/timewarp_landing", rows.ToString());

        rows.Clear().Append("# item\tharp-treasure\techoes-treasure\tcurrents-treasure\tages-treasure\tsong-frames\tempty-song-frames\tnote-interval\tprohibited-tileset-mask\tpast-mask\tportal-room-flag\tempty-sound\techoes-sound\tcurrents-sound\tages-sound\tanimation-parameters\tno-effect-text\n");
        int frames = 0;
        var parameters = new string[17];
        for (int i = 0; i < parameters.Length; i++)
        {
            int p = _symbols["animationData19faa"] + i * 3;
            byte param = _rom[p + 2];
            if ((param & 0x80) == 0) frames += _rom[p];
            parameters[i] = param.ToString("x2");
        }
        int harp = Operand("giveTreasure_body@extraItemsToAddTable", 10), echoes = Operand("giveTreasure_body@extraItemsToAddTable", 9);
        int note = Operand("parentItemCode_harp@state1", 10) + 1, prohibited = Operand("parentItemCode_harp@harp", 4);
        int portalFlag = 1 << (Operand("parentItemCode_harp@tuneOfEchoes", 4) >> 3 & 7);
        int emptyText = Word(_symbols["parentItemCode_harp@state1"] + 95);
        int past = Operand("func_03_7244@state2@cbb3_01", 17);
        var sounds = Bytes("parentItemCode_harp@sfxList", 4, 3).Select(b => b.ToString("x2"));
        rows.Append($"{harp:x2}\t{harp:x2}\t{echoes:x2}\t{echoes + 1:x2}\t{echoes + 2:x2}\t{frames}\t{frames}\t{note}\t{prohibited:x2}\t{past:x2}\t{portalFlag:x2}\t");
        rows.Append($"{string.Join('\t', sounds)}\t{string.Join(',', parameters)}\t{Base64(Dialogue(emptyText))}\n");
        Table("objects/harpItem", rows.ToString());

        string Replacements(string symbol, int count) =>
            string.Join(',', Enumerable.Range(0, count).Select(i => $"{Operand(symbol, i * 2):x2}:{Operand(symbol, i * 2 + 1):x2}"));
        var portal = InteractionGraphics(0xde, 0);
        var portalCursors = new System.Collections.Generic.List<int>();
        string pose = ObjectPose("interactionde", portal.Default, cursors: portalCursors);
        int flags = _rom[portal.Address + 2] >> 4;
        string cursorStream = string.Join(',', portalCursors.Select(cursor => cursor.ToString("x4")));
        int radius = Operand("interactionCodede@state0", 11);
        string enter = Replacements("timewarpEntryTileReplacementDict", 3), leave = Replacements("timewarpReturnTileReplacementDict", 9);
        Table("objects/temporaryTimePortal", "# sprite\ttile-base\tpalette\tcollision-radius\tanimation\tentry-tile-replacements\treturn-tile-replacements\toam-flags\tanimation-cursors\n" +
            $"{SpriteName(portal)}\t{portal.Tiles}\t{portal.Palette}\t{radius}\t{pose}\t{enter}\t{leave}\t{flags:x2}\t{cursorStream}\n");

        var primary = InteractionGraphics(0xdd, 0);
        var trail = InteractionGraphics(0xdd, 2);
        var beam = InteractionGraphics(0xdd, 3);
        var sparkle = InteractionGraphics(0x84, 1);
        byte[] particle = Bytes("partData", 8, 0x2b * 8);
        rows.Clear().Append("# timewarp-sprite\tcommon-sprite\tsparkle-sprite\tprimary-tile-base\tprimary-palette\tbeam-palette\ttrail-tile-base\ttrail-palette\tparticle-tile-base\tparticle-palette\tsparkle-tile-base\tsparkle-palette\tprimary-priority\tbeam-priority\ttrail-priority\tparticle-priority\tsparkle-priority\tdissolve-frames\tsource-effect-frames\tsource-trail-frames\tarrival-wait-frames\tarrival-effect-frames\tarrival-flicker-frames\texpand-animation\tcontract-animation\tbeam-intro-animation\tbeam-loop-animation\tbeam-contract-animation\ttrail-animation\tsparkle-animation\tparticles\n");
        rows.Append($"{SpriteName(primary)}\t{SpriteName(trail)}\t{SpriteName(sparkle)}\t{primary.Tiles}\t{primary.Palette}\t{beam.Palette}\t");
        rows.Append($"{trail.Tiles}\t{trail.Palette}\t{particle[5]}\t{particle[6] & 7}\t{sparkle.Tiles}\t{sparkle.Palette}\t");
        // each call selects a bank-zero objectSetVisible8x routine with an immediate priority.
        int Priority(string symbol, int offset) => _rom[Word(_symbols[symbol] + offset) + 6] & 3;
        rows.Append(Priority("timewarp_common_state0", 18)).Append('\t');
        rows.Append(Priority("itemwarp_subid3Or4_state0", 15)).Append('\t');
        rows.Append(Priority("timewarp_subid2@state0", 15)).Append('\t');
        rows.Append(Priority("partCode2b", 52)).Append('\t');
        rows.Append(Priority("interactionCode84@initSubid01", 4)).Append('\t');
        int dissolve = Operand("func_03_7244@state0", 30) * 6;
        int source = Operand("func_03_7244@state2@cbb3_01", 8), streak = Operand("func_03_7244@state2@cbb3_02", 5);
        int wait = Operand("warpTransition6@substate0", 6), arrival = Operand("warpTransition6@substate1", 10), flicker = Operand("warpTransition6@substate2", 5);
        rows.Append($"{dissolve}\t{source}\t{streak}\t{wait}\t{arrival}\t{flicker}\t");
        for (int i = 0; i < 6; i++) rows.Append(ObjectPose("interactiondd", i, includeTerminalLoop: true)).Append('\t');
        rows.Append(ObjectPose("interaction84", sparkle.Default, includeTerminalLoop: true)).Append('\t');
        for (int i = 0; i < 8; i++)
        {
            int p = _symbols["timewarp_subid0_state2@data"] + i * 4;
            if (i != 0) rows.Append('|');
            rows.Append($"{_rom[p] * 32 / 5},{unchecked((sbyte)_rom[p + 1])},{_rom[p + 2]}");
        }
        Table("objects/timeWarpEffects", rows.Append('\n').ToString());
    }
}
