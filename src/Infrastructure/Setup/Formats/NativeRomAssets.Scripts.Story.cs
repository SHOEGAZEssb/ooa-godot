using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    internal static readonly string[] StoryEvents =
    [
        "black_tower_doorway", "black_tower_entrance", "graveyard_gate", "graveyard_ghost_kids", "impa_intro",
        "harp_of_ages", "maku_sprout_rescue", "poe", "ricky_gloves", "pre_black_tower", "nayru_intro"
    ];

    internal static readonly string[] StorySymbols =
    [
        "interactiondc_subid10", "hardhatWorkerSubid02Script", "blackTowerExplanationCutsceneHandler@cbb8_00@state1",
        "blackTowerExplanationCutsceneHandler@cbb8_00@state2", "interactiondc_removeGraveyardGateTiles1",
        "interactiondc_removeGraveyardGateTiles2", "interactiondc_removeGraveyardGateTiles1@interleavedTiles",
        "boySubid03Script", "boySubid04Script", "boy2Subid2Script", "boyShakeWithFearThenRun", "boyShakeWithFearThenRun@runAway",
        "interactionCode3c@initSubid04", "boyRunSubid04@substate1", "linkCutscene1@state0", "linkCutscene1@substate0",
        "linkCutscene1@substate1", "linkCutscene1@substate2", "impaScript0", "interactionCodeb3", "interactionCodec5",
        "nayruState0@init07", "nayruSubid07@substate0", "nayruSubid07@scriptDone", "nayruScript07",
        "makuSprout_subid01Script", "interaction6b_subid04Script", "interaction6b_loadMoblinsAttackingMakuSprout",
        "interactionCode76@frame0And1_subid0", "interactionCode76@frame0And1_subid1", "interactionCode76@frame2And3",
        "interactionCode76@frame0_poof", "interactionCode76@frame1_poof", "interactionCode76@frame2_poof", "interactionCode76@frame3_poof", "interactionCode76@state0",
        "interactionCode76@shakeScreen", "beginJump", "updateGravity", "poeScript", "interactionCode59@initSubid00",
        "interactionCode59@initSubid02", "interactionCode67@subid02", "companionScript_subid03Script_body",
        "rickyStateASubstate0", "rickyStateASubstate6", "nayruSingingCutsceneHandler@state1", "nayruSingingCutsceneHandler@state2",
        "nayruSingingCutsceneHandler@state6", "nayruSingingCutsceneHandler@state7", "nayruSingingCutsceneHandler@state8", "nayruSingingCutsceneHandler@state9", "nayruSingingCutsceneHandler@stateA", "nayruSingingCutsceneHandler@stateB",
        "nayruSingingStateE", "nayruSubid00@substate3", "nayruSubid00@substate4", "nayruSubid00@substate5", "nayruSubid00@substate6",
        "nayruSubid00@substate7", "impaScript1", "zelda_state0@initSubid07"
    ];

    private void ReadStoryEvent(string name, string room, string sprite, List<NativeAnimation> animations, List<string> fields)
    {
        int At(string label) => _symbols[label];
        int B(string label, int offset) => _rom[At(label) + offset];
        int Wait(int at) => DelayFrames[_rom[at] - 0xf0];
        void AddFields(params object[] values) => fields.AddRange(values.Select(v => v.ToString()!));
        void Hex(params int[] values) => fields.AddRange(values.Select(x => x.ToString("x2")));
        RoomPlacement Actor(int id, int subid = -1) =>
            _placements.First(x => x.Label == room && x.Id == id && (subid < 0 || subid == x.Sub) && x.Op is 1 or 2 or 9);
        void Message(int id, MessageStyle style = MessageStyle.WithoutPosition) =>
            AddFields(id.ToString("x4"), Base64(ScriptText(id, style)));
        void Frames() => fields.AddRange(animations.Select(RenderAnimation));
        int jump = At("beginJump"), gravity = B("updateGravity", 1);
        int jumpSpeed = (short)(_rom[jump + 4] | _rom[jump + 7] << 8);
        AddFields(room[5], room.Substring(9, 2));
        switch (name)
        {
            case "black_tower_doorway":
            {
                var obj = Actor(0xdc);
                int p = At("interactiondc_subid10");
                Hex(obj.Id, obj.Sub, obj.Y, obj.X, _rom[p + 11], _rom[p + 11] + 1, _rom[p + 18], _rom[p + 17], 6, 6, _rom[p + 50]);
                AddFields(_rom[p + 70] & 15, _rom[p + 71].ToString("x2"), _rom[p + 75] & 15);
                Hex(_rom[p + 76], _rom[p + 72], _rom[p + 73], _rom[p + 74], _rom[p + 63]);
                AddFields("miscellaneous2.s:interactiondc_subid10");
                break;
            }
            case "black_tower_entrance":
            {
                var guard = Actor(0x58);
                int p = At("hardhatWorkerSubid02Script"), init = At("interactionCode58@subid02@state0");
                int explain = At("blackTowerExplanationCutsceneHandler@cbb8_00@state1");
                Hex(guard.Id, guard.Sub, BitMask(init + 4), 0x20, _rom[p + 6], _rom[p + 2], guard.Y, guard.X,
                    _rom[init + 17], _rom[init + 16], _rom[p + 44], _rom[p + 46]);
                AddFields(70, Wait(p + 33), B("blackTowerExplanationCutsceneHandler@cbb8_00@state2", 15));
                Hex(4, 12);
                Message(Word(explain + 19), MessageStyle.Normal);
                break;
            }
            case "graveyard_gate":
            {
                var obj = Actor(0xdc);
                int a = At("interactiondc_removeGraveyardGateTiles1"), b = At("interactiondc_removeGraveyardGateTiles2");
                int t = At("interactiondc_removeGraveyardGateTiles1@interleavedTiles");
                string Clear(int p, int n) => string.Join(',', Enumerable.Range(0, n).Select(i => _rom[p + 8 + 7 * i].ToString("x2")));
                string Puffs(int p) => $"{_rom[p + 1]:x2}:{_rom[p]:x2},{_rom[p + 7]:x2}:{_rom[p + 6]:x2}";
                Hex(obj.Id, obj.Sub, 0x80, _rom[a + 6]);
                AddFields(_rom[a + 1], Clear(a, 2), string.Join(',', Enumerable.Range(0, 4)
                    .Select(i => HexFields(t + 4 * i, 3).Replace('\t', ':') + ":" + _rom[t + 4 * i + 3])),
                    Puffs(a + 35), Clear(b, 4), Puffs(b + 34), "interactiondcSubid01Script;scriptHelper.s:interactiondc_removeGraveyardGateTiles1/2");
                break;
            }
            case "graveyard_ghost_kids":
            {
                var red = Actor(0x3c, 3);
                var green = Actor(0x3c, 4);
                var blue = Actor(0x3f);
                int r = At("boySubid03Script"), g = At("boySubid04Script"), b = At("boy2Subid2Script");
                int flee = At("boyShakeWithFearThenRun@runAway");
                int ralph = At("ralphSubid03@substate1");
                int jumpNpc = Address(ralph / BankSize, Word(ralph + 8));
                Hex(BitMask(At("interactionCode3c@initSubid04") + 4), red.Id, red.Sub, 2, 2, green.Id, green.Sub, 0, blue.Id, blue.Sub, 2);
                AddFields(B("interactionCode3c@initSubid04", 11), (short)Word(jumpNpc + 1), B("boyRunSubid04@substate1", 1),
                    _rom[jumpNpc + 7].ToString("x2"), Wait(g), Wait(g + 4), _rom[r + 8], Wait(r + 12));
                Hex(_rom[r + 14], _rom[r + 22]);
                AddFields(Wait(r + 28), B("boyShakeWithFearThenRun", 5));
                Hex(_rom[flee + 6], _rom[flee + 8], (_rom[flee + 7] - 0xec) * 8, _rom[flee + 7] - 0xec, _rom[flee + 1]);
                int[] ids = [BigWord(g + 2), 0x2900 | _rom[b + 2], BigWord(r + 10), BigWord(r + 18), BigWord(r + 26)];
                Scene("graveyard_ghost_kids_text", "order\tactor\ttext-id\ttext-base64", ids.Select((id, i) =>
                    $"{i}\t{(i == 0 ? "Green" : i == 1 ? "Blue" : "Red")}\t{id:x4}\t{Base64(ScriptText(id, MessageStyle.WithoutPosition))}"));
                break;
            }
            case "impa_intro":
            {
                var obj = Actor(0x31);
                int p = At("impaScript0"), move = At("linkCutscene1@substate1");
                Hex(obj.Id, obj.Sub, _rom[p + 16]);
                AddFields(B("linkCutscene1@state0", 6), _rom[move + 4], _rom[move + 13], B("linkCutscene1@substate2", 5));
                Hex(B("linkCutscene1@substate0", 10));
                int text = BigWord(p + 7);
                AddFields(_rom[p + 5], text.ToString("x4"), Wait(p + 10));
                Hex(_rom[p + 12]);
                AddFields(_rom[p + 14], 16);
                Frames();
                AddFields(Base64(ScriptText(text, MessageStyle.WithoutPosition)));
                Message((text & 0xff00) | _rom[p + 9]);
                break;
            }
            case "harp_of_ages":
            {
                var obj = Actor(0xb3);
                int p = At("interactionCodeb3"), song = At("interactionCodec5");
                int harp = _rom[p + 34], echoes = B("nayruScript07", 53);
                Hex(obj.Id, obj.Sub, obj.Y, obj.X, _rom[p + 38], _rom[p + 42], BitMask(p + 18), harp);
                AddFields(_symbols.Treasures[(ushort)(harp << 8)]);
                Hex(_rom[p + 50], _rom[p + 53]);
                int fade = _rom[p + 118], final = B("nayruSubid07@scriptDone", 21);
                AddFields(fade, fade * 32 + 1, _rom[p + 116]);
                Hex(_rom[p + 162], _rom[p + 165]);
                AddFields(B("nayruState0@init07", 3));
                Hex(B("nayruSubid07@substate0", 23), B("nayruScript07", 5), _rom[song + 60]);
                const int phrases = 4;
                AddFields(_rom[song + 30], _rom[song + 40], phrases, 2 + _rom[song + 30] + phrases * _rom[song + 40],
                    final, final * 32 + 1, echoes.ToString("x2"), _symbols.Treasures[(ushort)(echoes << 8)]);
                break;
            }
            case "maku_sprout_rescue":
            {
                var sprout = Actor(0x88);
                int actor = At("makuSprout_subid01Script"), scene = At("interaction6b_subid04Script");
                int moblins = Address(At("parseObjectData") / BankSize, Word(At("interaction6b_loadMoblinsAttackingMakuSprout") + 1));
                int gate = At("interactionCode76@frame0And1_subid1"), end = At("interactionCode76@frame2And3");
                Hex(sprout.Id, sprout.Sub, _rom[actor + 7], _rom[actor + 8], _rom[moblins + 1], _rom[moblins + 3],
                    _rom[moblins + 4], _rom[moblins + 8], _rom[gate + 2], _rom[end + 1],
                    _rom[gate + 1], _rom[gate + 5], _rom[end + 5], _rom[scene + 138], _rom[scene + 146], _rom[scene + 155],
                    1, 2, _rom[scene + 153], _rom[scene + 55], _rom[scene + 56]);
                AddFields(jumpSpeed);
                Hex(gravity, _rom[jump + 9]);
                AddFields(B("interactionCode76@state0", 7));
                Hex(B("interactionCode76@shakeScreen", 1));
                AddFields(2);
                Message(0x0500 | _rom[actor + 47]);
                // spawninteraction INTERAC_PUFF, $00, Y, X
                if (!_rom.AsSpan(scene + 12, 3).SequenceEqual(new byte[] { 0x84, 0x05, 0x00 }))
                    throw new InvalidDataException("Maku rescue initial puff source changed.");
                Hex(_rom[scene + 16], _rom[scene + 15]);
                var phases = new System.Text.StringBuilder("# subid\tstate\tinterleaved\tposition1\tclear1\told1\tselector1\tposition2\tclear2\told2\tselector2\tpuff1-yx\tpuff2-yx\tpuff3-yx\tpuff4-yx\n");
                for (int subid = 0; subid < 2; subid++)
                for (int state = 0; state < 4; state++)
                {
                    int tiles = state >= 2 ? end : state == 0 && subid == 1 ? gate : At("interactionCode76@frame0And1_subid0");
                    int puffs = At($"interactionCode76@frame{state}_poof");
                    if (_rom[tiles] != 2 || _rom[puffs] != 4)
                        throw new InvalidDataException("Maku gate must load two tiles and four ordered puffs.");
                    phases.Append($"{subid}\t{state}\t{(state & 1) == 0}");
                    for (int offset = 1; offset <= 8; offset++)
                        phases.Append($"\t{_rom[tiles + offset]:x2}");
                    for (int offset = 1; offset <= 7; offset += 2)
                        phases.Append($"\t{_rom[puffs + offset]:x2}{_rom[puffs + offset + 1]:x2}");
                    phases.Append('\n');
                }
                Table("cutscenes/maku_gate_phases", phases.ToString());
                break;
            }
            case "poe":
            {
                var p = Actor(0x59);
                int script = At("poeScript"), init = At("interactionCode59@initSubid00");
                Hex(p.Id, p.Sub, p.Parameter, 1, 2, BitMask(init + 4), BitMask(At("interactionCode59@initSubid02") + 4));
                AddFields(2);
                Hex(_rom[init + 9], 6, 6);
                AddFields(Wait(script + 16), _rom[script + 21]);
                Hex(_rom[script + 20], 2, _rom[script + 18], Arg(0xde), _rom[Instruction(0xde) + 2]);
                AddFields(_symbols.Treasures[(ushort)BigWord(Instruction(0xde) + 1)]);
                Hex(Arg(0x8b));
                AddFields(1);
                Frames();
                int Instruction(int op) => _symbols.Scripts.Single(x => x.Path == "cutscenes/poe_commands.tsv")
                    .Sites.First(x => _rom[x.Offset] == op).Offset;
                int Arg(int op) => _rom[Instruction(op) + 1];
                break;
            }
            case "ricky_gloves":
            {
                var obj = Actor(0x71, 3);
                var spawner = Actor(0x67);
                int preset = At("interactionCode67@presetCompanionData") + spawner.Sub * 4;
                int script = At("companionScript_subid03Script_body");
                Hex(obj.Id, obj.Sub, spawner.Id, spawner.Sub, _rom[preset], _rom[preset + 1], _rom[preset + 2],
                    B("interactionCode67@subid02", 1));
                AddFields(Word(script + 6).ToString("x4"));
                Hex(_rom[script + 8], 0x20, B("interactionCode67@subid02", 39), _rom[script + 30], _rom[script + 18], 0);
                AddFields((short)Word(At("rickyStateASubstate0") + 19));
                Hex(B("rickyStateASubstate0", 14), B("rickyStateASubstate6", 8));
                AddFields(2, 0, $"mainData.s:{room};companionSpawner.s:@subid02;companionScripts.s:companionScript_subid03;ricky.s:rickyState0/rickyStateASubstate1");
                break;
            }
            case "pre_black_tower":
            {
                var ralph = Actor(0x37);
                var impa = Actor(0x31);
                var nayru = Actor(0x36);
                var zelda = Actor(0xad);
                var bubble = new VisualActor(VisualDomain.Interaction, 0x9f, 0).Resolve(_rom, _symbols);
                Hex(B("zelda_state0@initSubid07", 9), 0x33, 0x45, 0x50, B("nayruSubid00@substate7", 1), ralph.Id, ralph.Sub, impa.Id,
                    impa.Sub, Actor(0x31, 5).Sub, nayru.Id, nayru.Sub, 9, zelda.Id, zelda.Sub, 0x9f, 0);
                AddFields(sprite, bubble.Tiles, bubble.Palette);
                Frames();
                break;
            }
            case "nayru_intro":
            {
                int song = At("nayruSingingCutsceneHandler@state1"), portal = At("nayruSingingCutsceneHandler@state9");
                Hex(B("impaScript1", 76), BitMask(portal + 12), 0x80);
                AddFields(96, 62, 120);
                Hex(0x14);
                AddFields(30, _rom[song + 42] | _rom[song + 45] << 8, B("nayruSingingCutsceneHandler@state2", 26), 8,
                    _rom[song + 50], B("nayruSingingCutsceneHandler@state6", 13));
                Hex(_rom[portal + 14], _rom[portal + 16]);
                AddFields(B("nayruSingingStateE", 17), jumpSpeed, gravity, 32, 32, 1 + B("nayruSingingCutsceneHandler@state7", 13) * 32,
                    (short)Word(At("nayruSubid00@substate4") + 11), (sbyte)B("nayruSubid00@substate5", 8) * 256,
                    B("nayruSubid00@substate4", 30), B("nayruSubid00@substate6", 8), B("nayruSubid00@substate7", 1), B("nayruSubid00@substate3", 12),
                    B("nayruSingingCutsceneHandler@stateA", 10));
                Hex(Word(At("nayruSingingCutsceneHandler@stateB") + 10));
                AddFields(B("nayruSingingCutsceneHandler@stateB", 5));
                int cliff = At("nayruSubid00@substate5"), lightning = At("nayruSingingCutsceneHandler@state8");
                if (_rom[cliff + 10] != 0x01 || _rom[cliff + 13] != 0xcd ||
                    _rom[lightning + 23] != 0x2e || _rom[lightning + 25] != 0x36 ||
                    _rom[lightning + 27] != 0x2e || _rom[lightning + 29] != 0x36)
                    throw new InvalidDataException("Nayru portal source coordinates must use the original immediate operands.");
                Hex(_rom[cliff + 11], _rom[cliff + 12], _rom[lightning + 30], _rom[lightning + 26]);
                break;
            }
            default: ReadQuestEvent(name, room, sprite, animations, fields); break;
        }
    }
}
