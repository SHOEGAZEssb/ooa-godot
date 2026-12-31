using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    internal static readonly string[] Events =
    [
        "enter_past", "ralph_portal", "impa_help", "bomb_upgrade_fairy", "cheval", "dumbbell_man", "mask_salesman",
        "toilet_hand", "depressed_boy", "comedian", "ralph_after_cheval", "ralph_after_rafton"
    ];

    internal static readonly string[] EventSymbols =
    [
        "ralphState0@initSubid0d", "interaction6b_subid00", "interaction6b_subid00@substate0",
        "interaction6b_subid00@simulatedInput", "bombUpgradeFairy_subid00@state0", "bombUpgradeFairy_subid00@state1",
        "cheval_subid00Script", "toiletHand_checkLinkIsClose@data", "boy_runFunnyJokeCutscene",
        "interactionCode0f@specialHoleRooms", "interactionCode5b@objectTypeTable", "interactionCode5b@items",
        "interactionCode5b@interactions", "interactionCode5b@objectReactionTable",
        "boy_runFunnyJokeCutscene@animations", "darkenRoomLightly", "ralphState0@initSubid03", "ralphState0@initSubid10",
        "ralphSubid10@substate1", "ralphSubid03@substate0", "ralphSubid03@substate1", "ralphSubid03@substate2",
        "ralphSubid03@substate3", "ralphSubid03@substate4", "ralphSubid03@substate5", "ralphSubid03@substate8"
    ];

    private void ReadToiletHandHoleReactions()
    {
        const string roomLabel = "interactionCode0f@specialHoleRooms";
        const string typeLabel = "interactionCode5b@objectTypeTable";
        const string itemLabel = "interactionCode5b@items", interactionLabel = "interactionCode5b@interactions";
        const string reactionTable = "interactionCode5b@objectReactionTable";
        const string holePath = "object_code/common/interactions/fallDownHole.s:",
            handPath = "object_code/ages/interactions/toiletHand.s:";
        var rows = new System.Text.StringBuilder("# kind\tkey\tvalue\tsource\n");
        void ReadPairs(string kind, string symbol, string path, int count, bool type = false)
        {
            int at = _symbols[symbol];
            for (int i = 0; i < count; i++)
            {
                int key = _rom[at + i * 2];
                if (key == 0) throw new InvalidDataException($"Premature {symbol} sentinel.");
                // The consumer increments the buffered object type before lookupKey.
                if (type) key--;
                rows.Append($"{kind}\t{key:x2}\t{_rom[at + i * 2 + 1]:x2}\t{path}{symbol}+{i * 2:x2}\n");
            }
            if (_rom[at + count * 2] != 0)
                throw new InvalidDataException($"Missing {symbol} sentinel.");
        }
        int pointers = _symbols[reactionTable];
        if (Address(pointers / BankSize, Word(pointers)) != _symbols[itemLabel] ||
            Address(pointers / BankSize, Word(pointers + 2)) != _symbols[interactionLabel])
            throw new InvalidDataException("Toilet hand reaction lookup must select native item and interaction tables.");
        ReadPairs("room", roomLabel, holePath, 2);
        ReadPairs("object-type", typeLabel, handPath, 2, type: true);
        ReadPairs("item", itemLabel, handPath, 8);
        ReadPairs("interaction", interactionLabel, handPath, 1);
        Table("objects/toilet_hand_hole_reactions", rows.ToString());
    }

    private void ReadEvents()
    {
        ReadStoryTables();
        if (_ages) ReadToiletHandHoleReactions();
        foreach (var (name, animations) in _symbols.EventAnimations)
        {
            var schema = _symbols.Files["event/" + name];
            string header = schema[0].Label, room = schema[1].Label, sprite = schema[2].Label;
            string Animation(int i) => RenderAnimation(animations[i]);
            var fields = new List<string>();
            void AddFields(params object[] values) => fields.AddRange(values.Select(v => v.ToString()!));
            void Hex(params int[] values) => fields.AddRange(values.Select(x => x.ToString("x2")));
            int At(string label) => _symbols[label];
            int B(string label, int offset) => _rom[At(label) + offset];
            string program = "cutscenes/" + name + "_commands.tsv";
            int Instruction(int opcode, int occurrence = 0) => _symbols.Scripts.Single(x => x.Path == program)
                .Sites.Where(x => _rom[x.Offset] == opcode).Skip(occurrence).First().Offset;
            int Arg(int opcode, int occurrence = 0) => _rom[Instruction(opcode, occurrence) + 1];
            RoomPlacement Placement(int id) => _placements.First(x => x.Label == room && x.Id == id && x.Op is 1 or 2 or 9);
            VisualProperties Actor(int id)
            {
                var p = Placement(id);
                AddFields(p.Group);
                Hex(p.Room, p.Id, p.Sub);
                return new VisualActor(VisualDomain.Interaction, (byte)p.Id, (byte)p.Sub).Resolve(_rom, _symbols);
            }
            switch (name)
            {
                case "enter_past":
                    Actor(0x3a);
                    Hex(Arg(0x8b), Arg(0xb6));
                    break;
                case "ralph_portal":
                    Actor(0x37);
                    Hex(B("ralphState0@initSubid0d", 4), Arg(0xb6));
                    break;
                case "impa_help":
                {
                    Actor(0x6b);
                    int start = At("interaction6b_subid00@substate0");
                    int edge = Address(start / BankSize, Word(start + 1));
                    int id = Word(start + 18);
                    Hex(BitMask(start + 48));
                    AddFields(_rom[edge + 12], _rom[start + 15], Word(At("interaction6b_subid00@simulatedInput")),
                        id.ToString("x4"), 2, Base64(ScriptText(id, MessageStyle.WithoutPosition)));
                    break;
                }
                case "bomb_upgrade_fairy":
                {
                    const int poofSound = 0x98;
                    int init = At("bombUpgradeFairy_subid00@state0"), check = At("bombUpgradeFairy_subid00@state1");
                    AddFields(room[5], room.Substring(9, 2), _rom[init + 1]);
                    Hex(_rom[check + 13], _rom[check + 15], _rom[check + 20], _rom[check + 22],
                        _rom[init + 38], _rom[init + 40], _rom[init + 44]);
                    AddFields(poofSound);
                    break;
                }
                case "cheval":
                {
                    var actor = Actor(0x6a);
                    AddFields(sprite);
                    Hex(actor.Tiles, actor.Palette);
                    AddFields(Animation(0));
                    int p = At("cheval_subid00Script");
                    int helper = Address(0x15, Word(p + 12));
                    Hex(actor.Default, _rom[p + 2], _rom[p + 3], _rom[p + 5], _rom[helper + 1]);
                    AddFields(0);
                    break;
                }
                case "dumbbell_man" or "mask_salesman" or "toilet_hand" or "depressed_boy" or "comedian":
                {
                    int id = name switch { "dumbbell_man" => 0x51, "mask_salesman" => 0x5c,
                        "toilet_hand" => 0x5b, "depressed_boy" => 0x3c, _ => 0x65 };
                    var actor = Actor(id);
                    for (int i = 0; i < animations.Count; i++) AddFields(Animation(i));
                    if (name is "dumbbell_man" or "mask_salesman") Hex(actor.Default);
                    const int defaultRadius = 6;
                    Hex(name == "mask_salesman" ? Arg(0x8d) : defaultRadius, defaultRadius, Arg(0xb0));
                    if (name == "comedian") AddFields("ComedianProgress");
                    int reward = Instruction(0xde);
                    Hex(Arg(0xc8) - 1, _rom[reward + 1], _rom[reward + 2]);
                    AddFields(_symbols.Treasures[(ushort)BigWord(reward + 1)]);
                    if (name == "toilet_hand")
                        AddFields(HexFields(At("toiletHand_checkLinkIsClose@data"), 3).Replace('\t', ','));
                    if (name == "depressed_boy")
                    {
                        int count = B("boy_runFunnyJokeCutscene", 9);
                        int dance = At("boy_runFunnyJokeCutscene@animations");
                        AddFields((sbyte)B("darkenRoomLightly", 1), 48, count, string.Join(',', Enumerable.Range(0, count + 1)
                            .Select(i => $"{_rom[dance + i * 2]:x2}:{_rom[dance + i * 2 + 1]:x2}")));
                        Hex(Arg(0xe4), Arg(0xe3));
                        AddFields(count + 1);
                    }
                    AddFields(name == "comedian" ? 2 : 1);
                    if (name is not ("depressed_boy" or "comedian")) AddFields(1);
                    break;
                }
                case "ralph_after_cheval" or "ralph_after_rafton":
                {
                    var actor = Actor(0x37);
                    AddFields(sprite);
                    Hex(actor.Tiles, actor.Palette);
                    for (int i = 0; i < 4; i++) AddFields(Animation(i));
                    Hex(actor.Default);
                    if (name == "ralph_after_cheval")
                    {
                        int start = At("ralphState0@initSubid10"), puff = At("ralphSubid10@substate1");
                        Hex(_rom[start + 4], _rom[start + 9], _rom[start + 20], Arg(0xe4), Arg(0x8b), Arg(0x8b, 1),
                            Arg(0x8b, 2), _rom[puff + 13], _rom[puff + 16], _rom[puff + 19], _rom[puff + 18], 12, 0x81, 0x81);
                        AddFields(1);
                        break;
                    }
                    int init = At("ralphState0@initSubid03");
                    int State(int state) => At("ralphSubid03@substate" + state);
                    int look = State(0), jump = Address(init / BankSize, Word(State(1) + 8));
                    Hex(_rom[init + 25], _rom[init + 37], BitMask(init + 12), _rom[init + 1], _rom[init + 17], _rom[init + 17],
                        _rom[init + 33], _rom[look + 19], _rom[look + 25], _rom[look + 6]);
                    AddFields((short)Word(jump + 1));
                    Hex(_rom[State(2) + 4], _rom[jump + 7], _rom[State(2) + 15]);
                    int text = Word(State(3) + 10);
                    AddFields(text.ToString("x4"), Base64(ScriptText(text, MessageStyle.Normal)));
                    Hex(_rom[State(3) + 5], _rom[State(4) + 5], _rom[State(4) + 16], _rom[State(4) + 12],
                        _rom[State(5) + 10], Arg(0x8b), Arg(0xec), Arg(0xe3), _rom[State(8) + 5]);
                    AddFields(0);
                    break;
                }
                default: ReadStoryEvent(name, room, sprite, animations, fields); break;
            }
            Table("cutscenes/" + name + (name == "bomb_upgrade_fairy" ? "" : "_event"), header + "\n" + string.Join('\t', fields) + "\n");
        }
    }
}
