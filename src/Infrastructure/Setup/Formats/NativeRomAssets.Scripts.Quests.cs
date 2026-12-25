using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    internal static readonly string[] QuestEvents =
    [
        "impa_stone",
        "deku_forest_soldier",
        "deku_forest_palace",
        "maku_tree_saved",
        "post_d3_remote_maku",
        "wing_dungeon_collapse",
        "shooting_gallery",
        "fairies_woods",
        "moosh_goodbye",
        "moosh_rescue",
        "rafton",
        "raftwreck",
        "tokkey",
        "tokay_theft",
    ];

    internal static readonly string[] QuestSymbols =
    [
        "interactionCode34@state0",
        "interactionCode34@substate0",
        "interactionCode34@substate1",
        "impaSubid0@substate1",
        "impaSubid0@substate5",
        "impaSubid0@substate6",
        "impaScript_moveAwayFromRock",
        "impaScript_rockJustMoved",
        "impaScript_rockJustMoved@pushedRight",
        "impaSubid0@substate3",
        "impaSubid0@substate8",
        "impaScript_waitForRockToBeMoved",
        "impaSubid0@substate2",
        "impaSubid0@substate4",
        "impaSubid0@substate7",
        "interactionCode34@notPushing",
        "interactionCode34@setSolidTile",
        "roomSpecificCode3",
        "soldierSubid0a@state0",
        "soldierSubid0aScript",
        "soldierSubid0a@warpDest",
        "soldierSubid02Script",
        "soldierSubid03Script",
        "soldierSubid04Script",
        "soldierSubid02Script@gotBombs",
        "makuTree_dropSeedSatchel",
        "makuTree_checkSpawnSeedSatchel",
        "interaction6b_subid06@state0",
        "interaction6b_subid06@substate2",
        "ambiAndNayruInPostD3Cutscene",
        "blackTowerExplanationCutsceneHandler@cbb8_01@state6",
        "interactiondc_subid02@state0",
        "func_7168@state0",
        "func_7168@state1",
        "drawCollapsedWingDungeon@layoutReplacement",
        "interactiondc_subid02@state1",
        "interactiondc_subid02@substate0",
        "interactiondc_subid02@substate1",
        "func_7168@cbb3_01",
        "func_7168@cbb3_03",
        "func_7168@state2",
        "shootingGalleryGame@state0",
        "shootingGallery_setEntranceTiles@positions",
        "shootingGallery_cpScore@scores",
        "shootingGalleryGame@state1",
        "shootingGalleryGame@state2",
        "shootingGalleryGame@state3",
        "shootingGalleryGame@state6",
        "table_6bab",
        "shootingGalleryScript_humanNpc_gameDone@flutePrize",
        "shootingGalleryScript_humanNpc_gameDone@gashaSeedPrize",
        "fairyHidingMinigame_subid00@state0",
        "fairyHidingMinigame_subid01@state0",
        "fairyHidingMinigame_subid02Script",
        "interactionCode67@presetCompanionData",
        "interactionCode67@subid01",
        "mooshStateASubstate5",
        "mooshStateASubstate6",
        "mooshStateA@mooshStateASubstate0",
        "mooshStateA@label_05_456",
        "mooshStateASubstate4",
        "interactionCode73@state0",
        "mooshStateASubstate3",
        "interactionCode67@subid00",
        "ghiniHarassingMoosh_beginCircularMovement",
        "ghiniHarassingMoosh_subid01Script@waitUntilStopped2",
        "interactionCode69@initSubid00",
        "rafton_subid01Script@acceptedTrade",
        "rafton_subid00Script@behaviour_afterGotIslandChart",
        "rafton_subid00Script@behaviour_afterGotChevalRope",
        "interactionCode9b@state0",
        "interactionCode9b@substate0",
        "interactionCode9b@substate5",
        "interactionCode9b@tokayWarpDest",
        "interactionCode9b@substate7",
        "interactionCode9b@yOscillation",
        "presetInteractionAnglesAndCounters@data3",
        "partCode27@table_55e2",
        "partAnimation5b9a7",
        "partCode27@table_5603",
        "interactionCode9d@state1",
        "interactionCode9d@state3",
        "tokkey_jump",
        "interactionCode9d@runScript",
        "interactionCode9d@checkCreateMusicNote",
        "interactionCode48@initSubid02",
        "tokayThiefSubstate2",
        "tokayThiefSubstate0",
        "linkCutscene7@state0",
        "tokayThief_countdownToStealNextItem",
        "tokayThiefSubstate5",
        "tokayThiefCommon",
        "interactionCode48@initSubid03",
        "interactionCode48@initSubid04",
        "tokayThief_jump",
        "tokayThiefSubstate3",
        "tokayIslandStolenItems",
        "tokayItemGraphics",
    ];

    private void ReadQuestEvent(string name, string room, string sprite, List<NativeAnimation> animations, List<string> fields)
    {
        int A(string label) => _symbols[label];
        int B(string label, int offset) => _rom[A(label) + offset];
        string Frames(int i = 0) => RenderAnimation(animations[i]);
        string H(int n) => n.ToString("x2");
        void Add(params object[] values) => fields.AddRange(values.Select(v => v.ToString()!));
        void Hex(params int[] values) => fields.AddRange(values.Select(H));
        string Bytes(string label, int size) => string.Join(',', _rom.AsSpan(A(label), size).ToArray().Select(v => H(v)));
        string Pairs(string label, int count, int stride) => string.Join(',', Enumerable.Range(0,count)
            .Select(i => $"{B(label,i*stride):x2}:{B(label,(i+1)*stride-1):x2}"));
        string Text(int id) => Base64(ScriptText(id, MessageStyle.WithoutPosition));
        RoomPlacement Actor(int id, int subid = -1) =>
            _placements.First(x => x.Label == room && x.Id == id && (subid < 0 || subid == x.Sub) && x.Op is 1 or 2 or 9);
        VisualProperties Visual(byte id, byte subid = 0) => new VisualActor(VisualDomain.Interaction, id, subid).Resolve(_rom, _symbols);
        void Bubble(int index)
        {
            var bubble = Visual(0x9f);
            Add("spr_zz_bubble_exclamation_heart_kid", bubble.Tiles, bubble.Palette, Frames(index));
        }
        switch (name)
        {
            case "moosh_goodbye":
            {
                RoomPlacement obj = Actor(0x71), spawner = Actor(0x67);
                int preset = A("interactionCode67@presetCompanionData") + spawner.Sub * 4;
                int init = A("interactionCode67@subid01"), fly = A("mooshStateASubstate5"), exit = A("mooshStateASubstate6");
                Hex(obj.Id, obj.Sub, obj.Y, obj.X, spawner.Id, spawner.Sub, _rom[preset], _rom[preset+1], _rom[preset+2], _rom[init + 9]);
                Add(Word(init + 1).ToString("x4"));
                int state = A("mooshStateA@mooshStateASubstate0");
                Hex(_rom[state + 7], _rom[state + 12], _rom[state + 1], _rom[state + 1], B("mooshStateA@label_05_456", 12), _rom[fly + 18]);
                Add((short)Word(fly + 4));
                Hex(_rom[exit + 8], _rom[fly + 16], _rom[fly + 12], _rom[exit + 19]);
                int id = Word(A("mooshStateASubstate4") + 4);
                Add(id.ToString("x4"), Text(id), $"mainData.s:{room};companionSpawner.s:@subid01;moosh.s:mooshState0/mooshStateA");
                break;
            }
            case "moosh_rescue":
            {
                Hex(Actor(0x73).Id);
                foreach (var actor in new[] { Actor(0x73, 0), Actor(0x73, 1), Actor(0x73, 2), Actor(0x71, 0), Actor(0x71, 2) })
                    Hex(actor.Y, actor.X);
                int init = A("interactionCode73@state0"), preset = A("interactionCode67@presetCompanionData");
                Add(Word(init + 4).ToString("x4"), H(BitMask(init + 7)), 1, H(_rom[init + 11]), H(BitMask(init + 14)), Word(init + 18).ToString("x4"));
                Hex(_rom[init + 21], B("mooshStateASubstate3", 10), B("interactionCode67@subid00", 18), _rom[preset], _rom[preset + 1], _rom[preset + 2]);
                string[] moosh = System.Text.Encoding.UTF8.GetString(_files["ages/metadata/moosh_visual.tsv"]).Split('\n')[1].Split('\t');
                Add(sprite, 0, moosh[1], System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(moosh[2])).Split('\n')[0]);
                int movement = A("ghiniHarassingMoosh_beginCircularMovement"), send = A("ghiniHarassingMoosh_subid01Script@waitUntilStopped2");
                Hex(_rom[movement + 3], _rom[movement + 8]);
                Add(32, 60);
                Hex(_rom[send + 20], _rom[send + 21], 0x9f, 0);
                Bubble(0);
                Add(-16, 0, 30);
                Hex(_rom[send + 12], 0x50, 0x53, 0x4f, 0x85, _rom[send + 14]);
                Add(Text(0x2209), $"mainData.s:{room};ghiniHarassingMoosh.s;companionScripts.s;companionSpawner.s;moosh.s;scripts.s;scriptHelper.s");
                break;
            }
            case "rafton":
            {
                var left = Actor(0x69);
                var right = _placements.First(x => x.Id == left.Id && x.Sub == 1 && x.Group == left.Group && x.Op is 1 or 2 or 9);
                Hex(right.Room, left.Id, left.Sub, right.Sub);
                for (int i = 0; i < 4; i++) Add(Frames(i));
                int init = A("interactionCode69@initSubid00"), trade = A("rafton_subid01Script@acceptedTrade");
                int after = A("rafton_subid00Script@behaviour_afterGotIslandChart");
                Hex(2, 6, 6, 0x20, _rom[init + 19], _rom[init + 1], _rom[init + 27], _rom[init + 11], BitMask(init + 38), 4, 9,
                    _rom[trade + 4], _rom[trade + 5]);
                Add(_symbols.Treasures[(ushort)BigWord(trade + 4)]);
                Hex(_rom[after + 10], 8, _rom[after + 12], _rom[after + 4] & 63, _rom[after + 5], 0x9f, 0);
                Bubble(4);
                Add(-13, 0, B("rafton_subid00Script@behaviour_afterGotChevalRope", 8), "50", 0);
                break;
            }
            case "raftwreck":
            {
                var wreck = Actor(0x9b);
                int start = A("interactionCode9b@state0"), move = A("interactionCode9b@substate0");
                int flash = B("interactionCode9b@substate5", 20), dest = A("interactionCode9b@tokayWarpDest");
                Hex(wreck.Id, wreck.Sub, BitMask(start + 4), _rom[start + 24], _rom[move + 17], _rom[move + 12],
                    flash, flash, B("interactionCode9b@substate7", 13), _rom[dest + 1], _rom[dest + 3], _rom[dest + 2], _rom[dest + 4]);
                Add(Bytes("interactionCode9b@yOscillation", 8), Pairs("presetInteractionAnglesAndCounters@data3", 6, 2),
                    Bytes("partCode27@table_55e2", 5), Pairs("partAnimation5b9a7", 10, 3), "06", Pairs("partCode27@table_5603", 5, 2),
                    $"mainData.s:{room};raftwreckCutscene.s:interactionCode9b;raftwreckCutsceneHelper.s:interactionCode64");
                break;
            }
            case "tokkey":
            {
                var obj = Actor(0x9d);
                int hear = A("interactionCode9d@state1"), bounce = A("interactionCode9d@state3");
                Hex(obj.Id, obj.Sub, _rom[hear + 22]);
                Add(_rom[hear + 32], (short)Word(A("tokkey_jump") + 1), B("interactionCode9d@runScript", 1), _rom[bounce + 13],
                    (short)Word(bounce + 19), H(B("interactionCode9d@checkCreateMusicNote", 10)), 19, Text(Word(hear + 26)));
                Bubble(0);
                Add(2);
                break;
            }
            case "tokay_theft":
            {
                int thief = A("interactionCode48@initSubid02"), jump = A("tokayThiefSubstate2");
                Hex(Actor(0x48).Id, BitMask(thief + 4), B("tokayThiefSubstate0", 4), B("linkCutscene7@state0", 6), _rom[thief + 27],
                    B("tokayThief_countdownToStealNextItem", 6), B("tokayThiefSubstate0", 43), B("tokayThiefSubstate5", 21),
                    B("tokayThiefCommon", 3), B("tokayThiefCommon", 10), _rom[jump + 14], _rom[jump + 10]);
                int first = B("interactionCode48@initSubid03", 1), second = B("interactionCode48@initSubid04", 1);
                Add(Word(A("tokayThief_jump") + 4).ToString("x4"), B("tokayThiefSubstate3", 1).ToString("x4"),
                    $"{first:x2},{second:x2},00,{first:x2},{second:x2}", Frames(), Frames(1), Frames(2), Frames(3),
                    Bytes("tokayIslandStolenItems", 9), Bytes("tokayItemGraphics", 5),
                    $"mainData.s:{room};tokay.s:interactionCode48;linkInCutscene.s:linkCutscene7");
                break;
            }
            case "deku_forest_soldier":
            {
                int spawn = A("roomSpecificCode3"), init = A("soldierSubid0a@state0"), script = A("soldierSubid0aScript");
                int dest = A("soldierSubid0a@warpDest");
                var actor = Visual(_rom[spawn + 22], _rom[spawn + 25]);
                Hex(_rom[spawn + 22], _rom[spawn + 25], _rom[spawn + 7], BitMask(spawn + 4), _rom[script + 3], _rom[init + 9], _rom[init + 8]);
                Add(_rom[init + 6], actor.Default, sprite, actor.Tiles, Frames(), Frames(1), Frames(2), Frames(3));
                Hex(_rom[script + 17], _rom[script + 31], 0x9f, 0);
                Bubble(4);
                Add(-13, 0, _rom[script + 28], "50", _rom[dest] & 15);
                Hex(_rom[dest + 1], _rom[dest + 3], _rom[dest + 2], 0, _rom[dest + 4]);
                int text = BigWord(script + 36);
                Add(text.ToString("x4"), Text(text), "roomSpecificCode.s:roomSpecificCode3;soldier.s:soldierSubid0a;scriptHelper.s:soldierSubid0aScript");
                break;
            }
            case "deku_forest_palace":
            {
                var obj = Actor(0x6b);
                int guard = A("soldierSubid02Script"), side = A("soldierSubid03Script"), gift = A("soldierSubid04Script");
                Hex(obj.Room - 16, obj.Room - 32, obj.Room - 48, _rom[guard + 5], 0x10, _rom[guard + 1], _rom[side + 10], 0x19,
                    _rom[gift + 47], 0x50, _rom[side + 8]);
                int fade = _symbols.Scripts.Single(x => x.Path == "cutscenes/deku_forest_palace_nayru_commands.tsv")
                    .Sites.Single(x => x.Host == Receiver.NativeBlock).Offset;
                int delay = _rom[fade + 3];
                Add(10, 30, -448, "20", 8, 30, 40, delay,
                    PaletteFadeDispatchFrames(delay, _rom[fade + 4] == 0xd1));
                Hex(4, _rom[gift + 59], _rom[gift + 60]);
                Add(_symbols.Treasures[(ushort)BigWord(gift + 59)]);
                Hex(0x10, obj.Y, obj.X);
                int text = BigWord(A("soldierSubid02Script@gotBombs") + 1);
                Add(text.ToString("x4"), Text(text), "mainData.s:group1Map46/36/26/16ObjectData;soldier.s:soldierSubid02-07;nayru.s:nayruSubid01");
                break;
            }
            case "maku_tree_saved":
            {
                var tree = Actor(0x87);
                int drop = A("makuTree_dropSeedSatchel"), respawn = A("makuTree_checkSpawnSeedSatchel");
                Hex(tree.Id, tree.Sub);
                for (int i = 0; i < 5; i++) Add(Frames(i));
                Add(sprite, 2, "1e", "3e", "4f",
                    _symbols.Treasures[(ushort)(_rom[drop + 15] << 8 | _rom[drop + 18])],
                    _symbols.Treasures[(ushort)(_rom[respawn + 16] << 8 | _rom[respawn + 19])]);
                Hex(_rom[drop + 22], _rom[respawn + 23], _rom[drop + 27], _rom[drop + 33], _rom[drop + 39], _rom[drop + 29],
                    _rom[drop + 43], _rom[drop + 37]);
                Add(Math.Max(-128, -_rom[drop + 22] - 8), 40, 2, 10, -170, "4d", "77");
                break;
            }
            case "post_d3_remote_maku":
            {
                var obj = Actor(0x6b);
                int start = A("interaction6b_subid06@state0"), enter = A("interaction6b_subid06@substate2");
                int next = A("ambiAndNayruInPostD3Cutscene"), finish = A("blackTowerExplanationCutsceneHandler@cbb8_01@state6");
                Hex(obj.Id, obj.Sub, BitMask(start + 4), _rom[start + 11]);
                Add(_rom[start + 29], 13, 32, _rom[enter + 8]);
                Hex(_rom[enter + 7]);
                for (int n = 1; n <= 8; n++) Hex(_rom[next + n]);
                Add(60, 60, "1316", Text(0x1316), 60, 60, "1317", Text(0x1317), "01", "70");
                Hex(_rom[finish + 44], _rom[finish + 48], _rom[finish + 52]);
                Add(1);
                Hex(0x76, 1, 0x1d, _rom[enter + 28]);
                Add("miscellaneous1.s:interaction6b_subid06;extraData3.s:ambiAndNayruInPostD3Cutscene;miscCutscenes.s:CUTSCENE_BLACK_TOWER_EXPLANATION/cbb8_01");
                break;
            }
            case "wing_dungeon_collapse":
            {
                var obj = Actor(0xdc, 2);
                int init = A("interactiondc_subid02@state0"), stage = A("func_7168@state0"), dust = A("func_7168@state1");
                int layout = A("drawCollapsedWingDungeon@layoutReplacement");
                Hex(obj.Id, obj.Sub, obj.Y, obj.X, (obj.Y & 0xf0) | obj.X >> 4, 0xc3, _rom[init + 19], _rom[init + 23], _rom[init + 7],
                    _rom[stage + 14], BitMask(stage + 16));
                Add(B("interactiondc_subid02@state1", 14), B("interactiondc_subid02@substate0", 7), B("interactiondc_subid02@substate1", 1),
                    _rom[stage + 22], B("func_7168@cbb3_01", 7), B("func_7168@cbb3_03", 16), B("func_7168@state2", 1));
                Hex(_rom[dust + 17], _rom[dust + 21]);
                Add(106, 3);
                Hex(0x9f, 0);
                Bubble(0);
                Hex(_rom[layout]);
                int w = _rom[layout + 2], h = _rom[layout + 3];
                Add(w, h);
                for (int column = 0; column < 2; column++)
                    Add(string.Join(',',Enumerable.Range(0,w*h).Select(i => H(_rom[layout + 4 + 2*i + column]))));
                Add("miscellaneous2.s:interactiondc_subid02;miscCutscenes.s:CUTSCENE_D2_COLLAPSE;roomGfxChanges.s:drawCollapsedWingDungeon");
                break;
            }
            case "shooting_gallery":
            {
                var obj = Actor(0x30);
                int game = A("shootingGalleryGame@state0"), gate = A("shootingGallery_setEntranceTiles@positions");
                int scores = A("shootingGallery_cpScore@scores");
                Hex(obj.Id, obj.Sub);
                Add(10, _rom[game + 6], 12, H(_rom[game + 26]), H(_rom[game + 30]), _rom[game + 34], B("shootingGalleryGame@state1",20),
                    B("shootingGalleryGame@state2",13), B("shootingGalleryGame@state3",13), B("shootingGalleryGame@state6",19));
                Hex(0x74, 0x75, _rom[gate], _rom[gate+1], _rom[gate+2], _rom[gate+3], 0xa0);
                for (int i = 0; i < 4; i++) Hex(B("table_6bab", i));
                Hex(0x64, 0x3c, 0x78, 0x10, 2, 2);
                Add(sprite, 6, 2, Frames(), 32);
                Hex(2, _rom[game + 36], B("shootingGalleryGame@state1",22), 0x51, 0x59, 0x50, 0x7e, 0x5a, 0xa6, 0x98, 0x1d);
                int Score(int i) => Convert.ToInt32(Word(scores + i*2).ToString("x4"));
                Add(Score(3), Score(0), Score(1), Score(2), Score(3),
                    _symbols.Treasures[(ushort)BigWord(A("shootingGalleryScript_humanNpc_gameDone@flutePrize") + 5)], "0b",
                    _symbols.Treasures[(ushort)BigWord(A("shootingGalleryScript_humanNpc_gameDone@gashaSeedPrize") + 5)], "01",
                    $"mainData.s:{room};shootingGallery.s;ball.s;fallingRock.s;scripts.s;scriptHelper.s");
                break;
            }
            case "fairies_woods":
            {
                int init = A("fairyHidingMinigame_subid00@state0"), hidden = A("fairyHidingMinigame_subid01@state0");
                int end = A("fairyHidingMinigame_subid02Script");
                int active = Word(init + 17);
                Hex(0x92, 0x93, _rom[init + 1]);
                Add(active.ToString("x4"), (active+1).ToString("x4"), (active+2).ToString("x4"));
                Hex(_rom[init + 9], 0x2b);
                Add(_rom[hidden + 40]);
                Hex(0x28, 0x9f, _rom[end + 1], _rom[end + 2], 0x83, 0x98, 0x7b);
                Add(32, 33, 11, 12, 257, 1, 3, 8, sprite, Visual(0x49).Tiles, Frames(), Frames(1),
                    "spr_triforce_sparkle_vineseed_bookofseals", 10, 0, Frames(2));
                break;
            }
            case "impa_stone":
            {
                var stone = Actor(0x34);
                int init = A("interactionCode34@state0"), push = A("interactionCode34@substate0"), move = A("interactionCode34@substate1");
                int spot = A("impaSubid0@substate1"), target = A("impaSubid0@substate5"), second = A("impaSubid0@substate6");
                int back = A("impaScript_moveAwayFromRock"), moved = A("impaScript_rockJustMoved"), right = A("impaScript_rockJustMoved@pushedRight");
                int[] messages = [Word(A("impaSubid0@substate3") + 7), Word(A("impaSubid0@substate8") + 10),
                    BigWord(back + 8), BigWord(back + 21), BigWord(back + 28), BigWord(right + 27),
                    0x010a, BigWord(A("impaScript_waitForRockToBeMoved") + 1)];
                string Id(int n) => messages[n].ToString("x4");
                int Wait(int at) => DelayFrames[_rom[at] - 0xf0];
                Hex(stone.Id, stone.Sub);
                Add(stone.Y, stone.X, _rom[move + 18], _rom[move + 18], _rom[move + 9], _rom[init + 15], _rom[init + 18]);
                Hex(_rom[move + 32], _rom[move + 36]);
                Add(88, 120, _rom[target + 15], _rom[target + 14], _rom[target + 10], _rom[spot + 23],
                    (short)Word(spot + 34), B("impaSubid0@substate2", 5), B("impaSubid0@substate2", 16),
                    Id(0), B("impaSubid0@substate3", 5), B("impaSubid0@substate4", 7), _rom[target + 37], _rom[second + 5],
                    (short)Word(second + 7), B("impaSubid0@substate7", 16), Id(1), B("impaSubid0@substate8", 5),
                    8, 60, 16, 40, Wait(back + 6), Id(2), Wait(back + 10), _rom[back + 16], _rom[back + 18],
                    Wait(back + 19), Id(3), Wait(back + 23), _rom[back + 25], Wait(back + 26), Id(4), Wait(back + 30),
                    B("interactionCode34@notPushing", 5), _rom[push + 17], _rom[push + 13], _rom[push + 36],
                    Wait(moved), _rom[moved + 12], _rom[moved + 10], _rom[right + 1], Wait(right + 2), _rom[right + 8],
                    _rom[right + 6], Wait(right + 9), _rom[right + 17], Wait(right + 18), Wait(right + 25),
                    Id(5), Wait(right + 29), _rom[right + 31], _rom[right + 33], 118, 150, Id(6), Id(7));
                Hex(_rom[spot + 29], _rom[push + 43], _rom[move + 44], _rom[move + 49]);
                var props = Visual((byte)stone.Id);
                Add(sprite, props.Tiles, props.Palette, Frames());
                Hex(B("interactionCode34@setSolidTile", 7), B("interactionCode34@setSolidTile", 12));
                Add(72, _rom[target + 14]);
                foreach (int id in messages)
                    Add(id == messages[^1] ? Base64(ScriptText(id, MessageStyle.RawWithoutPosition).Replace(@"\n","")) : Text(id));
                Add(0);
                break;
            }
            default: throw new InvalidDataException($"Unsupported quest event {name}.");
        }
    }
}
