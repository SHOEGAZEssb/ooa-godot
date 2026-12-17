using System;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadLinkForms()
    {
        int animations = _symbols["specialObject00AnimationDataPointers"], bank = _ages ? 0x13 : 0x12;
        string folder = $"data/{_game}";
        string source = $"{folder}/specialObjectAnimationData.s";
        int timer = _symbols["linkState11@substate1"] + 14;
        Table("metadata/link_squish_control", "# flicker-count\tsource\n" +
            $"{_rom[timer]:x2}\tobject_code/common/specialObjects/link.s:linkState11\n");
        var squish = new StringBuilder("# mode\tframe\tduration\tgraphic\tparameter\tnext\toffset\toam\tsource\n");
        for (int mode = 6; mode <= 7; mode++)
        {
            int start = Pointer(animations, mode);
            for (int i = 0; i < 3; i++)
            {
                int row = start + i * NativeAnimation.FrameSize, index = _rom[row + 1];
                var (slot, offset, oam) = Graphic(index);
                int next = row + NativeAnimation.FrameSize;
                if (_rom[next] == 255) next += 1 + _rom[next + 1] - 256;
                squish.Append($"{mode:x2}\t{i}\t{_rom[row]}\t{index:x2}\t{_rom[row + 2]:x2}\t{(next - start) / NativeAnimation.FrameSize}\t{offset:x4}\t");
                AppendOam(squish, oam);
                squish.Append($"\t{source}:animationData{start:x};{folder}/specialObjectOamData.s:oamData{oam:x}\n");
            }
        }
        Table("metadata/link_squish_frames", squish.ToString());

        var side = new StringBuilder("# mode`tframe`tdirection`tduration`tsprite`tsource-offset`toam-index`toam`tsource\n");
        var top = new StringBuilder("# frame`tdirection`tduration`tsprite`tsource-offset`toam-index`toam`tsource\n");
        var dive = new StringBuilder("# frame`tduration`tsprite`tsource-offset`toam-index`toam`tsource\n");
        Swim(side, 0x17, "flippers");
        if (_ages) Swim(side, 0x11, "mermaid");
        Swim(top, 0x0b, "");
        Swim(dive, 0x0c, "");
        Table("metadata/side_scroll_swim_frames", side.ToString());
        Table("metadata/top_down_swim_frames", top.ToString());
        Table("metadata/top_down_dive_frames", dive.ToString());

        int mapping = _symbols["getTransformedLinkID@ringToID"];
        var rings = new StringBuilder("# ring`tspecial-object`tsource\n");
        var byActor = new byte[8];
        byActor[2] = byte.MaxValue;
        for (int i = 0; _rom[mapping + i] != 0; i += 2)
        {
            int id = _rom[mapping + i + 1];
            byActor[id] = _rom[mapping + i];
            rings.Append($"{byActor[id]:x2}\t{id:x2}\tcode/specialObjectAnimationsAndDamage.s:getTransformedLinkID@ringToID+{i:x2}\n");
        }
        Table("metadata/transformation_rings", rings.ToString());
        var forms = new StringBuilder("# ring`tspecial-object`tdirection`tframe`tsprite`ttile-base`toam`tinitial-duration`tloop-duration\n");
        string[] sprites = ["spr_link_baby", "spr_subrosian", "spr_link_retro", "spr_octorok_leever_tektite_zora",
            "spr_moblin", "spr_ballandchain_likelike"];
        for (int id = 2; id < byActor.Length; id++)
        {
            int start = Pointer(_symbols[$"specialObject{id:x2}AnimationDataPointers"], 0);
            string sprite = sprites[id - 2];
            if (id == 2)
            {
                int code = _symbols["specialObjectCode_transformedLink@state0"];
                int duration = _rom[code + 44] | (_rom[code + 47] << 8);
                Table("metadata/baby_link", "# duration`tspeed-shift`tstep-parameter`tsource\n" +
                    $"{duration}\t1\t{_rom[start + 5]:x2}\tobject_code/common/specialObjects/transformedLink.s;{source}:animationData{start:x}\n");
            }
            for (int index = 0; index < 8; index++)
            {
                var (_, offset, cells) = Graphic(index, id);
                int tile = (offset - (_symbols[sprite] & BankMask)) / 16;
                forms.Append($"{byActor[id]:x2}\t{id:x2}\t{index % 4}\t{index / 4}\t{sprite}\t{tile}\t");
                AppendOam(forms, cells);
                forms.Append($"\t{_rom[start]}\t{_rom[start + NativeAnimation.FrameSize]}\n");
            }
        }
        Table("metadata/transformed_link", forms.ToString());

        if (_ages)
        {
            var facing = new StringBuilder("# direction`tcounter`tparameter`tpointer`toam-address`tsource\n");
            for (int direction = 0; direction < 4; direction++)
            {
                int at = Pointer(_symbols["interaction71Animations"], direction);
                if (_rom[at] == 255) at += 1 + _rom[at + 1] - 256;
                int next = ((at + NativeAnimation.FrameSize) & BankMask) | BankSize;
                int oam = Word(_symbols["interaction71OamDataPointers"] + _rom[at + 1]);
                facing.Append($"{direction}\t{_rom[at]:x2}\t{_rom[at + 2]:x2}\t{next:x4}\t{oam:x4}\t{folder}/interactionAnimations.s:interaction71Animations\n");
            }
            Table("objects/dimitri_departure_facing", facing.ToString());
        }

        (int Slot, int Offset, int Oam) Graphic(int index, int id = 0)
        {
            int at = _symbols[$"specialObject{id:x2}GfxPointers"] + index * NativeAnimation.FrameSize;
            int slot = _rom[at];
            return (slot, Word(at + 1) & BankMask & ~31, Address(bank, Word(_symbols["specialObject00OamDataPointers"] + 2 * slot)));
        }

        void Swim(StringBuilder table, int mode, string name)
        {
            int start = Pointer(animations, mode);
            for (int frame = 0; frame < 2; frame++)
            for (int direction = 0; direction < (table == dive ? 1 : 4); direction++)
            {
                int at = start + frame * NativeAnimation.FrameSize;
                int index = _rom[at + 1] + direction;
                var (slot, offset, cells) = Graphic(index);
                if (table == side) table.Append(name).Append('\t');
                table.Append(frame).Append('\t');
                if (table != dive) table.Append(direction).Append('\t');
                table.Append($"{_rom[at]}\tspr_link\t{offset:x4}\t{slot:x2}\t");
                AppendOam(table, cells);
                table.Append($"\t{source}:animationData{start:x}/graphic-${index:x2}+oamData{cells:x}\n");
            }
        }
    }
}
