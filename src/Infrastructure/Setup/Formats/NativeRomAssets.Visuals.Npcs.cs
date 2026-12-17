using System;
using System.IO;
using System.Text;
using System.Linq;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadNpcVisuals()
    {
        const string fields = "id\tsubid\ty\tx\tvar03\ttext-id\tsprite\ttile-base\tpalette\tdefault-animation\tcan-face\tup-animation\tright-animation\tdown-animation\tleft-animation\tutf8-base64\timplementation\n";
        var family = new StringBuilder(_ages ? "# group\troom\tstage\tpersonality\t" + fields :
            "# side\tstage\tpersonality\tid\tsubid\tvar03\ty\tx\tanimation\n");
        var familyBindings = _symbols.NpcVisuals.Where(n => n.Origin == NpcOrigin.Family).ToArray();
        int familyIndex = 0;
        for (int side = 0; side < 2; side++)
        {
            string house = side == 0 ? "left" : "right";
            int table = _symbols[$"spawnBipinBlossomFamilyObjects@{house}HouseInteractions"];
            for (int stage = 0; stage <= 9; stage++)
            {
                int list = Pointer(table, stage);
                int variants = stage < 4 ? 1 : stage < 7 ? 3 : 4;
                for (int variant = 0; variant < variants; variant++)
                {
                    int start = variants == 1 ? list : Pointer(list, variant);
                    int personality = variants == 1 ? -1 : variant;
                    for (int at = start; _rom[at] != 0; at += 5)
                    {
                        byte id = _rom[at], sub = _rom[at + 1], arg = _rom[at + 2], y = _rom[at + 3], x = _rom[at + 4];
                        int animation = id switch
                        {
                            0x28 => sub switch { 0 => 4, 5 => 2, _ => 3 },
                            0x2b => sub is 0 or 1 or 3 ? 0 : 4,
                            0x35 => _rom[_symbols["childDetermineAnimationBase@animations"] + sub] + (sub == 5 ? 3 : 0),
                            _ => throw new InvalidDataException($"Invalid family member {id:x2}/{sub:x2} at {at:x}.")
                        };
                        if (_ages)
                        {
                            var npc = familyBindings[familyIndex++];
                            family.Append($"{npc.Group}\t{npc.Room:x2}\t{stage}\t{personality}\t");
                            AppendNpc(family, npc, id, sub, y, x, arg, animation);
                        }
                        else family.Append($"{side}\t{stage}\t{personality}\t{id:x2}\t{sub:x2}\t{arg:x2}\t{y:x2}\t{x:x2}\t{animation}\n");
                    }
                }
            }
        }
        if (familyIndex != familyBindings.Length) throw new InvalidDataException("Missing family members.");
        Table(_ages ? "objects/bipin_blossom_family" : "npcs/family_placements", family.ToString());
        if (!_ages) return;

        var regular = new StringBuilder("# group\troom\t" + fields);
        var waiting = new StringBuilder("# group\troom\t" + fields);
        foreach (var npc in _symbols.NpcVisuals)
        {
            if (npc.Origin == NpcOrigin.Family) continue;
            var rows = npc.Origin == NpcOrigin.Waiting ? waiting : regular;
            rows.Append($"{npc.Group}\t{npc.Room:x2}\t");
            int at = npc.Address;
            byte id = _rom[at], sub = _rom[at + 1];
            int animation = npc.AnimationOverride;
            int y, x, arg = 0;
            switch (npc.Origin)
            {
                case NpcOrigin.Impa:
                    arg = npc.AnimationOverride;
                    int handler = _symbols[$"impaNpc_determineTextAndPositionInHouse@val{arg:x2}"];
                    y = _rom[handler + 2];
                    x = _rom[handler + 1];
                    animation = arg is 1 or 0x0a ? 0 : 2;
                    break;
                case NpcOrigin.OldMan:
                    int init = _symbols["interactionCode2e@state0"];
                    y = _rom[init + 27];
                    x = _rom[init + 31];
                    break;
                case NpcOrigin.Waiting or NpcOrigin.Parameterized:
                    arg = _rom[at + 2];
                    y = _rom[at + 3];
                    x = _rom[at + 4];
                    break;
                default:
                    y = _rom[at + 2];
                    x = _rom[at + 3];
                    break;
            }
            AppendNpc(rows, npc, id, sub, y, x, arg, animation);
        }
        Table("objects/npcs", regular.ToString());
        Table("objects/animals_waiting_for_nayru", waiting.ToString());
    }

    private void AppendNpc(StringBuilder rows, NpcVisual npc, byte id, byte sub, int y, int x, int arg, int animation)
    {
        var graphic = new VisualActor(VisualDomain.Interaction, id, sub).Resolve(_rom, _symbols);
        if (animation == byte.MaxValue) animation = graphic.Default;
        // several actor initializers replace the palette after interactionInitGraphics.
        int palette = (id, sub) switch
        {
            (0x3b, 5) => _rom[_symbols["interactionCode3b@initSubid05"] + 1],
            (0x40, 4) => _rom[_symbols["soldierSubid04@state0"] + 20],
            (0x40, 11) => _rom[_symbols["soldierSubid0b@state0"] + 22],
            (0x41, 2 or 3 or 5 or 6) => _rom[_symbols["interactionCode41@subidNonzero"] + 6],
            (0x43, 1 or 2) => _rom[_symbols["interactionCode43@subid1"] + 43],
            (0x49, 11) => _rom[_symbols["forestFairy_subid0b"] + 29],
            (0x4e, 2) when arg == 1 => 2,
            (0x9a, 0) => _rom[_symbols["interactionCode9a@initSubid00"] + 1],
            (0x9a, 1) => 0,
            (0xbf, 12) => new VisualActor(VisualDomain.Interaction, id, 0).Resolve(_rom, _symbols).Palette,
            (0xcb, 0) => _rom[_symbols["interactionCodecb@state0"] + 7],
            (0xe3, _) => _rom[_symbols["interactionCodee3@oamFlagsTable"] + sub],
            (0xe5, 1) => graphic.Palette + 1,
            _ => graphic.Palette
        };
        int text = npc.Text;
        if (id == 0x49 && sub is >= 5 and <= 16 && sub != 11)
        {
            int packed = sub switch
            {
                <= 7 => _symbols["forestFairy_subid5To7NpcData"] + (sub - 5) * 2,
                <= 10 => _symbols["forestFairy_subid0a@npcData"] + (sub - 8) * 2,
                <= 13 => _symbols["forestFairy_standardUpdate_2@npcData"] + (sub - 12) * 2,
                _ => _symbols["forestFairy_subid10@npcData"] + (sub - 14) * 2
            };
            text = (text & 0xff00) | _rom[packed];
            palette = _rom[packed + 1] & 15;
            animation = _rom[packed + 1] >> 4;
        }
        string implementation = npc.Implementation switch
        {
            NpcImplementation.Event => "event-owned",
            NpcImplementation.Generic => "ordinary-generic",
            NpcImplementation.Specialized => "specialized-native",
            _ => throw new InvalidDataException("Unknown NPC implementation.")
        };
        string message = id == 0xab || id == 0x32 && sub == 2 || text == 0x2301 ? Dialogue(text) : RawDialogue(text);
        if (message.StartsWith(@"\pos(", StringComparison.Ordinal)) message = message[(message.IndexOf(')') + 1)..];
        string initial = animation.ToString(npc.Origin == NpcOrigin.Impa ? "x2" : "D");
        rows.Append($"{id:x2}\t{sub:x2}\t{y:x2}\t{x:x2}\t{arg:x2}\t{text:x4}\t{npc.Sprite}\t{graphic.Tiles}\t{palette}\t{initial}\t{(npc.Face ? 1 : 0)}");
        foreach (var stream in npc.Directions) rows.Append('\t').Append(RenderAnimation(stream));
        rows.Append($"\t{Base64(message)}\t{implementation}\n");
    }
}
