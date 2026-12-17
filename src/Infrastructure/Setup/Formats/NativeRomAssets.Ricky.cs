using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadRicky()
    {
        const string hop = "rickyState5Substate0", charge = "rickyState8", punch = "rickyStartPunch",
            jump = "rickySetJumpSpeed", cliff = "companionCheckHopDownCliff", idle = "bank:05:rickyState1";
        int B(string label, int offset) => _rom[_symbols[label] + offset];
        int Z(string label, int offset) => (short)Word(_symbols[label] + offset);
        string Vectors(string name, int width = 2)
        {
            int p = _symbols[name];
            return string.Join(';', Enumerable.Range(0, 4).Select(i => string.Join(',', Enumerable.Range(0, width).Select(j =>
            {
                int value = _rom[p + width * i + j];
                return width == 2 || j >= 2 ? (sbyte)value : value;
            }))));
        }
        var frames = new StringBuilder();
        for (int p = Pointer(_symbols["item2aAnimations"], 0); _rom[p] != 0xff; p += 3)
        {
            if (frames.Length != 0) frames.Append('|');
            frames.Append($"{_rom[p]},{_rom[p + 2]}@");
            AppendOam(frames, Address(SpecialObjectOamBank, Word(_symbols["item2aOamDataPointers"] + _rom[p + 1])));
        }
        const int tornado = 0x2a, fist = 0x28;
        int graphics = _symbols["itemData"] + tornado * 3;
        int radii = B("itemAttributes", tornado * 4 + 1);
        int Damage(int id) => 256 - B("itemAttributes", id * 4 + 2);
        string masks = HexFields(_symbols["checkCollisionPosition_disallowSmallBridges@specialCollisions"], 16).Replace('\t', ',');
        Table("metadata/ricky_behavior", "# idle-animation`tcancel-animation`tpunch-animation`tcharge-animation`thop-animation`tground-speed`thop-delay`thop-speed-z`thop-gravity`thop-speed`tlanding-delay`tpunch-lifetime`tpunch-damage`tpunch-boxes`tcharge-updates`ttornado-speed`ttornado-radius-y`ttornado-radius-x`ttornado-damage`ttornado-offsets`ttornado-sprite`ttornado-tile-base`ttornado-palette`ttornado-animation-base64`tjump-sound`tcharge-sound`tsword-spin-sound`tsword-slash-sound`tpunch-cue-sound`tlong-jump-animation`tlong-jump-speed-z`tlong-jump-delay`tlong-jump-speed`tcliff-down-delay`tcliff-down-speed-z`tvine-top-tile`tcompanion-collision-masks`thole-tiles`thole-offsets`tcliff-up-probes`tlanding-probes`twater-animation`thole-animation`tidle-hop-speed-z`tidle-gravity`tsource\n" +
            $"{B("rickyState3", 18):x2}\t{B(charge, 157):x2}\t{B(punch, 20):x2}\t{B(charge, 60):x2}\t{B(hop, 157):x2}\t{B(hop, 52):x2}\t" +
            $"{B(hop, 32)}\t{Z(hop, 139)}\t{B(charge, 9):x2}\t{B(hop, 155):x2}\t{B(hop, 151)}\t{B("itemCode28", 12)}\t" +
            $"{Damage(fist)}\t{Vectors("itemCode28@rickyData", 4)}\t{B(charge, 102)}\t{B("itemCode2a", 14):x2}\t" +
            $"{radii >> 4}\t{radii & 15}\t{Damage(tornado)}\t{Vectors("itemCode2a@offsets")}\tspr_common_sprites\t" +
            $"{_rom[graphics + 1]:x2}\t{_rom[graphics + 2] & 7}\t{Base64(frames.ToString())}\t{B(hop, 167):x2}\t" +
            $"{B(charge, 122):x2}\t{B(charge, 150):x2}\t{B(punch, 25):x2}\t{B(charge, 39):x2}\t{B(jump, 15):x2}\t" +
            $"{Z(jump, 1)}\t{B(jump, 9)}\t{B(jump, 13):x2}\t{B(cliff, 78)}\t{Z(cliff, 66)}\t{B(cliff, 40):x2}\t{masks}\tf3,fd\t" +
            $"{Vectors("rickyHoleCheckOffsets")}\t{Vectors("rickyCheckHopUpCliff@cliffOffset_oneUp_right")}\t{Vectors("rickyBreakTilesOnLanding@offsets")}\t" +
            $"{B("rickyState4", 4):x2}\t{B("rickyState4", 8):x2}\t{Z(idle, 31)}\t{B(idle, 26):x2}\t" +
            $"object_code/common/specialObjects/ricky.s;commonCode.s;items/rickyMooshAttack.s;items/rickyTornado.s;data/{_game}/itemAttributes.s;data/itemAnimations.s\n");
    }
}
