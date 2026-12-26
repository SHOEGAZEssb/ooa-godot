using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    internal static readonly string[] ExtraSymbols =
    [
        "interactiond9_state0@bits", "interactiond9_getItemID@chestContents", "makuTree_textOffsetsForLinked",
        "ralphState0@initSubid09", "ralph_createExclamationMarkShiftedRight", "cutscene_disableLcdLoadRoomResetCamera@data",
        "interactionCode72@goronData", "interactionCode72@setScriptAndInitStuff", "interactionCode72@subid2",
        "kingMoblinDefeated_setGoronDirection@directionTable", "table_6114", "func_03_7619@state0",
        "func_03_7619@state1@cbb3_03", "func_03_7619@state2@cbb3_03", "func_03_7619@state3@cbb3_03",
        "func_03_7619@state4@cbb3_03", "func_03_7619@state1@cbb3_00", "screenFlashingData@data1",
        "screenFlashingData@data2", "screenFlashingData@data5",
        "blackTowerCompleteCutsceneHandler@state0", "blackTowerCompleteCutsceneHandler@state2",
        "blackTowerCompleteCutsceneHandler@state4", "blackTowerCompleteCutsceneHandler@func_6a2b", "interaction6b_subid11",
        "interactionCode8d@initSubid1", "interactionCode8d@subid1Substate0", "interactionCode8d@subid1Substate1",
        "blackTowerExplanationCutsceneHandler@cbb8_00@state0", "blackTowerExplanationCutsceneHandler@cbb8_02@state1",
        "blackTowerExplanationCutsceneHandler@cbb8_02@table_6722", "blackTowerExplanationCutsceneHandler@cbb8_02@state2",
        "turnToStoneCutsceneHandler@state5",
        ..Enumerable.Range(3,14).Where(x => x != 14).Select(x => $"interactionCode87@state{x:x2}")
    ];

    private void ReadStoryTables()
    {
        int At(string label) => _symbols[label];
        int B(string label, int offset) => _rom[At(label) + offset];
        string Bytes(string label, int size) => string.Join(',', _rom.AsSpan(At(label), size).ToArray().Select(v => v.ToString("x2")));
        void Save(string key, string rows) => Table("cutscenes/" + key, rows);
        var rewards = new StringBuilder("# index\ttreasure-symbol\tsubid\tkind\n");
        int upgrades = Word(At("interactiond9_state0@bits"));
        for (int index = 0; index < 10; index++)
        {
            int p = At("interactiond9_getItemID@chestContents") + index * 2;
            string treasure = _rom[p] switch
            {
                1 => "SHIELD", 5 => "SWORD", 0x0c => "BIGGORON_SWORD", 0x0d => "BOMBCHUS",
                0x2a => "HEART_CONTAINER", 0x2c => "RING_BOX", 0x2d => "RING",
                0x61 => "BOMB_UPGRADE", 0x62 => "SATCHEL_UPGRADE",
                _ => throw new InvalidDataException($"Unknown secret reward {_rom[p]:x2}.")
            };
            string type = (upgrades & 1 << index) != 0 ? "upgrade" : "chest";
            rewards.Append($"{index:x2}\tTREASURE_{treasure}\t{_rom[p + 1]:x2}\t{type}\n");
        }
        Save("farore_rewards", rewards.ToString());

        var advice = new StringBuilder("# state\tlinked\tmode\ttext-id\tposition\ttext-base64\tsecond-text-id\tsecond-position\tsecond-text-base64\n");
        for (int state = 3; state <= 16; state++)
        for (int linked = 0; linked < 2; linked++)
        {
            if (state == 14) continue;
            int p = At($"interactionCode87@state{state:x2}") + (state == 16 ? linked == 1 ? 5 : 10 : 0);
            int id = 0x500 + _rom[p + 1] + linked * B("makuTree_textOffsetsForLinked", 0);
            advice.Append($"{state:x2}\t{linked}\t{_rom[p + 2]}");
            for (int n = id; n <= id + 1; n++)
            {
                string message = ScriptText(n, MessageStyle.Normal);
                advice.Append($"\t{n:x4}\t{message[5]}\t{Base64(message)}");
            }
            advice.Append('\n');
        }
        Save("maku_tree_advice", advice.ToString());

        var maps = new StringBuilder("# phase\tgfx-header\ttile-ids\tsource\n");
        for (int phase = 0; phase < 4; phase++)
        {
            int id = 0x50 + phase;
            byte[] data = GraphicsCommand(Pointer(At("gfxHeaderTable"), id));
            string map = phase == 3 ? "collapsed" : $"collapsing_{phase + 1}";
            var ids = Enumerable.Range(0, 36).Select(i => data[i / 6 * 32 + i % 6].ToString("x2"));
            maps.Append($"{phase}\t{id:x2}\t{string.Join(',', ids)}\tgfxHeaders.s:GFXH_{id:x2};map_wing_dungeon_{map}.bin\n");
        }
        Save("wing_dungeon_collapse_maps", maps.ToString());

        int ralph = At("ralphState0@initSubid09"), effect = At("ralph_createExclamationMarkShiftedRight");
        Save("palace_ralph_constants", "# key\tvalue\tsource\n" +
            $"completion-flag\t{_rom[ralph + 1]}\tralph.s:@initSubid09\n" +
            $"speed\t{_rom[ralph + 24]}\tralph.s:@initSubid09:SPEED_200\n" +
            $"music\t{_rom[ralph + 27]}\tralph.s:@initSubid09\n" +
            $"effect-y\t{(sbyte)_rom[effect + 2]}\tscriptHelper.s:ralph_createExclamationMarkShiftedRight\n" +
            $"effect-x\t{(sbyte)_rom[effect + 1]}\tscriptHelper.s:ralph_createExclamationMarkShiftedRight\n");

        var moblin = _placements.First(x => x.Label == "group0Map09ObjectData" && x.Id == 0x72);
        Save("defeated_moblin_native", "# key\tvalues\tsource\n" +
            $"placement\t{moblin.Y:x2},{moblin.X:x2}\tobjects/ages/mainData.s:{moblin.Label}\n" +
            $"gorons\t{Bytes("interactionCode72@goronData", 16)}\tkingMoblinDefeated:@goronData\n" +
            $"directions\t{Bytes("kingMoblinDefeated_setGoronDirection@directionTable", 8)}\tkingMoblinDefeated:@directionTable\n" +
            $"speeds\t{B("interactionCode72@setScriptAndInitStuff", 12):x2},{B("interactionCode72@subid2", 13):x2}\tkingMoblinDefeated.s:initializers\n");

        var vignettes = new StringBuilder("# index\u0060tgroup\u0060troom\u0060tduration\n");
        // the host counts updates across the actor waits, camera and fade handlers.
        int[] durations = [937,600,645];
        for (int i = 0; i < durations.Length; i++)
        {
            int p = At("cutscene_disableLcdLoadRoomResetCamera@data") + i * 2;
            vignettes.Append($"{i}\t{_rom[p]}\t{_rom[p + 1]:x2}\t{durations[i]}\n");
        }
        Save("nayru_intro_vignettes", vignettes.ToString());

        var ending = new StringBuilder("# key\tvalues\tsource\n");
        var trigger = _placements.First(x => x.Label == "group2Map90ObjectData" && x.Id == 0x6b);
        int gate = At("interaction6b_subid11"), intro = At("blackTowerCompleteCutsceneHandler@state2");
        int witch = At("blackTowerCompleteCutsceneHandler@func_6a2b"), twin = At("interactionCode8d@initSubid1");
        int speech = At("interactionCode8d@subid1Substate1"), exit = At("turnToStoneCutsceneHandler@state5");
        void Ending(string key, string source, params int[] values) =>
            ending.Append($"{key}\t{string.Join(',',values.Select(v => v.ToString("x2")))}\t{source}\n");
        Ending("entry", "miscellaneous1.s:interaction6b_subid11;miscCutscenes.s:blackTowerCompleteCutsceneHandler",
            trigger.Group, trigger.Room, trigger.Id, trigger.Sub, BitMask(gate + 4), _rom[gate + 11], B("blackTowerCompleteCutsceneHandler@state0", 1));
        Ending("unlinked", "cloakedTwinrova.s:@runSubid1", _rom[witch + 13], _rom[witch + 12], _rom[twin + 2], _rom[twin + 1],
            _rom[twin + 9], B("interactionCode8d@subid1Substate0", 5), _rom[speech + 5], Word(speech + 10));
        Ending("linked", "miscCutscenes.s:blackTowerCompleteCutsceneHandler", 5, 0xf1, _rom[intro + 51],
            B("blackTowerCompleteCutsceneHandler@state4", 48), _rom[intro + 67]);
        Ending("tower", "miscCutscenes.s:blackTowerExplanationCutsceneHandler", 0x70,
            B("blackTowerExplanationCutsceneHandler@cbb8_00@state0", 37), B("blackTowerExplanationCutsceneHandler@cbb8_02@state1", 16),
            B("blackTowerExplanationCutsceneHandler@cbb8_02@table_6722", 2), B("blackTowerExplanationCutsceneHandler@cbb8_02@state2", 10),
            4, 0xf6, 0x47, 15, 3);
        Ending("return", "miscCutscenes.s:turnToStoneCutsceneHandler@state5", _rom[exit + 13], _rom[exit + 12],
            _rom[exit + 34], _rom[exit + 38], _rom[exit + 42]);
        foreach (int kind in new[] {1,2,5})
        {
            string label = "screenFlashingData@data" + kind;
            int count = _rom.AsSpan(At(label)).IndexOf(byte.MaxValue) + 1;
            ending.Append($"flash-{kind}\t{Bytes(label, count)}\tcode/bank3Cutscenes.s:{label}\n");
        }
        Save("post_d7_tables", ending.ToString());
        Save("black_tower_explanation_tables", "# key\tvalues\tsource\n" +
            $"scroll-counts\t{Bytes("blackTowerExplanationCutsceneHandler@cbb8_02@table_6722", 3)}\tmiscCutscenes.s:blackTowerExplanationCutsceneHandler@cbb8_02@table_6722\n" +
            $"scroll-timing\t{B("blackTowerExplanationCutsceneHandler@cbb8_02@state1", 16):x2},{B("blackTowerExplanationCutsceneHandler@cbb8_02@state2", 10):x2}\tmiscCutscenes.s:blackTowerExplanationCutsceneHandler@cbb8_02\n");

        int[] destinations = [At("func_03_7619@state0") + 29, At("func_03_7619@state1@cbb3_03") + 19,
            At("func_03_7619@state2@cbb3_03") + 19, At("func_03_7619@state3@cbb3_03") + 26, At("func_03_7619@state4@cbb3_03") + 24];
        var powder = Enumerable.Range(0,4).Select(n => At("table_6114") + n * 4)
            .Select(p => $"{(short)Word(p)}:{_rom[p + 2]}:{_rom[p + 3]}");
        Save("sea_fairy_native", "# kind\tvalues\tsource\n" +
            $"powder-motion\t{string.Join(',', powder)}\tparts/sparkle.s:table_6114\n" +
            $"rooms\t{string.Join(',', destinations.Select(p => $"{_rom[p + 1]}:{_rom[p]:x2}"))}\tmiscCutscenes.s:func_03_7619\n" +
            $"timing\t180,120,64,2,{B("func_03_7619@state1@cbb3_00",6)},120,60\tgreatFairy.s;miscCutscenes.s:func_03_7619\n");
    }
}
