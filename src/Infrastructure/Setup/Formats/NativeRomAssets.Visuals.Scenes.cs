using System;
using System.IO;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadSceneVisuals()
    {
        var intro = new StringBuilder("# layout`tpart`ty`tx`ttile`tattributes`tsource-label`tsource\n");
        string source = _ages ? "ages.s" : "code/bank3Cutscenes.s";
        foreach (var (layout, name) in new[] { ("closeup-touchup", "linkOnHorseCloseupSprites_2"),
            ("castle-touchup", "introTempleSprites"), _ages ? ("front-facing-link", "linkOnHorseFacingCameraSprite")
                : ("riding-touchup", "linkOnHorseCloseupSprites_1") })
        {
            int oam = _symbols[name];
            for (int i = 0; i < _rom[oam]; i++)
                intro.Append($"{layout}\t{i}\t{OamPart(oam, i, '\t')}\t{name}\t{source}:{name}\n");
        }
        Table("intro/static_oam", intro.ToString());
        int closeup = _symbols[_ages ? "oamData_7249" : "seasonsOamData_03_7397"];
        var rows = new StringBuilder("# y`tx`ttile`tflags\n");
        for (int i = 0; i < _rom[closeup]; i++) rows.AppendLine(OamPart(closeup, i, '\t'));
        Table(_ages ? "cutscenes/nayru_singing_oam" : "preview/din_oam", rows.ToString().ReplaceLineEndings("\n"));
        ReadIntroAnimations();
        if (!_ages) return;
        foreach (var (stage, name) in new[] { ("0", "oamData_714c"), ("1_tower", "oamData_718d"),
            ("1_workers", "oamData_71ce"), ("2_top", "oamData_71f7"), ("2_base", "oamData_7220") })
        {
            int oam = _symbols[name];
            var tower = new StringBuilder("# index\ty\tx\ttile\tflags\tsource\n");
            for (int i = 0; i < _rom[oam]; i++) tower.Append($"{i}\t{OamPart(oam, i, '\t')}\tages.s:{name}\n");
            Table($"cutscenes/black_tower_stage_{stage}_oam", tower.ToString());
        }
        var ending = new StringBuilder("# name\tparts\tsource\n");
        foreach (string name in new[] { "oamData_4e37", "oamData_4d05", "oamData_4d9e", "oamData_4fec",
            "oamData_4f73", "oamData_4ed8", "oamData_4f21", "oamData_4f56" })
            ending.Append($"{name}\t{SceneParts(_symbols[name])}\tdata/ages/endgameCutsceneOamData.s:{name}\n");
        Table("cutscenes/ending_oam", ending.ToString());
    }

    private string OamPart(int oam, int part, char separator)
    {
        int p = oam + 1 + part * NativeAnimation.CellSize;
        return $"{_rom[p]:x2}{separator}{_rom[p + 1]:x2}{separator}{_rom[p + 2]:x2}{separator}{_rom[p + 3]:x2}";
    }

    private string SceneParts(int oam)
    {
        var parts = new string[_rom[oam]];
        for (int i = 0; i < parts.Length; i++) parts[i] = OamPart(oam, i, ',');
        return string.Join(';', parts);
    }

    private void ReadIntroAnimations()
    {
        var rows = new StringBuilder("# kind`tindex`tduration`tloop-start`tparameter`tbase-palette`tsource-tile-offset`tsource-inverted`toam-parts`tsource\n");
        int bank = _ages ? 0x14 : 0x13;
        for (int i = 0; i <= (_ages ? 6 : 5); i++) Actor($"horse-{i}", 0x75, i, 0, 0, true);
        int triforce = _ages ? 0x73 : 0x4a;
        Actor("triforce", 0x4a, 0, 6, 0, true, triforce);
        Actor("triforce-glow", 0x4a, 5, 4, 6, true, triforce);
        Actor("tree-branches", 0x4a, 6, 4, 0, false, triforce);
        for (int i = 0; i < 4; i++) Actor($"cloud-{i}", 0xd2, i, 2, 0, false);
        for (int i = 0; i < 2; i++) Actor($"bird-{i}", 0xd3, i, 3, 0x1a, false);
        Link("temple-link-walk", 0);
        Link("temple-link-rise", 4);
        Link("temple-link-fall", 5);
        var orb = new VisualActor(VisualDomain.Interaction, 0x84, 6).Resolve(_rom, _symbols);
        int offset = int.Parse(orb.SheetOffset(VisualField.SheetOffset, _rom, _symbols, "spr_link")) / 16;
        Actor("temple-orb", _ages ? 0xde : 0x84, orb.Default, orb.Palette, offset + orb.Tiles, true, 0x84);
        Table("intro/animations", rows.ToString());
        if (_ages) Link("tokay", 0x14);

        (int Count, int Loop) Shape(int start, bool terminal)
        {
            int end = start;
            do
            {
                end += NativeAnimation.FrameSize;
                if (terminal && _rom[end - 1] == byte.MaxValue)
                {
                    int frames = (end - start) / NativeAnimation.FrameSize;
                    return (frames, frames - 1);
                }
                if (end - start > 64 * NativeAnimation.FrameSize)
                    throw new InvalidDataException($"Missing intro animation loop at {start:x}.");
            } while (_rom[end] != byte.MaxValue);
            return ((end - start) / NativeAnimation.FrameSize, (end + 1 + _rom[end + 1] - 256 - start) / NativeAnimation.FrameSize);
        }

        void Actor(string kind, int id, int index, int palette, int tile, bool inverted, int? cellActor = null)
        {
            int start = Pointer(_symbols[$"interaction{id:x2}Animations"], index);
            int oam = _symbols[$"interaction{cellActor ?? id:x2}OamDataPointers"];
            // two Seasons single-frame definitions fall through into the next named stream.
            var (count, loop) = !_ages && kind is "horse-5" or "tree-branches" ? (1, 0) : Shape(start, false);
            for (int i = 0; i < count; i++)
            {
                int frame = start + i * NativeAnimation.FrameSize;
                int cells = NativeAnimation.CellAddress(_rom, oam, _rom[frame + 1], bank);
                rows.Append($"{kind}\t{i}\t{_rom[frame]}\t{loop}\t{_rom[frame + 2]:x2}\t{palette}\t{tile:x2}\t{(inverted ? 1 : 0)}\t");
                rows.Append($"{SceneParts(cells)}\tdata/{_game}/interactionAnimations.s:interactionAnimation{start:x}\n");
            }
        }

        void Link(string kind, int mode)
        {
            int start = Pointer(_symbols["specialObject08AnimationDataPointers"], mode);
            var (count, loop) = Shape(start, true);
            var tokay = new StringBuilder("# index\tduration\tgfx-index\tanim-parameter\tsource-offset\tbase-palette\toam-parts\tloop-start\tsource\n");
            for (int i = 0; i < count; i++)
            {
                int frame = start + i * NativeAnimation.FrameSize;
                int graphic = _rom[frame + 1];
                int upload = _symbols["specialObject00GfxPointers"] + graphic * NativeAnimation.FrameSize;
                int source = Word(upload + 1) & BankMask & ~31;
                int cells = NativeAnimation.CellAddress(_rom, _symbols["specialObject09OamDataPointers"], _rom[upload] * sizeof(ushort), bank - 1);
                if (kind == "tokay")
                {
                    tokay.Append($"{i}\t{_rom[frame]}\t{graphic:x2}\t{_rom[frame + 2]:x2}\t{source:x4}\t0\t{SceneParts(cells)}\t{loop}\t");
                    tokay.Append($"linkInCutscene.s:linkCutscene7;specialObjectAnimationData.s:animationData{start:x}/specialObject08GfxPointers\n");
                }
                else
                {
                    rows.Append($"{kind}\t{i}\t{_rom[frame]}\t{loop}\t{_rom[frame + 2]:x2}\t0\t{source / 16:x3}\t1\t");
                    rows.Append($"{SceneParts(cells)}\tdata/{_game}/specialObjectAnimationData.s:animationData{start:x}\n");
                }
            }
            if (kind == "tokay") Table("cutscenes/tokay_theft_link_visual", tokay.ToString());
        }
    }
}
