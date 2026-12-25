using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    internal static readonly string[] SceneSymbols =
    [
        "bombUpgradeFairy_subid01@bombPositions", "interactionCode67@presetCompanionData",
        "companionScript_warpOutOfForest@outOfForestWarp", "fairyHidingMinigame_subid01@warpDestination",
        "screenTransitionForestScrambler@forestScramblerTable", "interac11_subid01@initialAngles",
        "objectData_faroreSparkle", "cutscene_disableLcdLoadRoomResetCamera@data", "objectTable1", "objectTable2",
        "interactionCode39_body@monkeyPositions", "soldierSubid0d@behaviours", "soldierSetTextToShow@soldierTextIndices",
        "fairyHidingMinigame_subid01@table", "forestFairy_loadMovementPreset@data",
        "shootingGallery_targetTiles_lynna", "shootingGallery_giveRandomRingToLink@ringList",
        "shootingGallery_targetPositions_lynna", "shootingGallery_addValueToScore@scores",
        "endgameCutsceneHandler_0a@state1@table_5f1c", "interactionCode64@subid3Objects",
        "interactionCode64@subid4Objects", "interactionCode64@subid5Objects",
        "miscPuzzles_mermaidsCaveDungeonOpeningScript", "func_03_6103@state1", "func_03_6103@state2",
        "func_03_6103@state4", "func_03_6103@state5", "func_03_6103@state7", "func_03_6103@state8"
    ];

    private void Scene(string name, string header, IEnumerable<string> records)
    {
        Table("cutscenes/" + name, "# " + header + "\n" + string.Join('\n', records) + "\n");
    }

    private void ReadSceneRecords()
    {
        IEnumerable<string> Rows(int count, Func<int, string> render) => Enumerable.Range(0, count).Select(render);
        int preset = _symbols["interactionCode67@presetCompanionData"];
        Scene("companion_forest_presets", "subid\ty\tx\tsource",
            Rows(2, i => $"{i + 4:x2}\t{HexFields(preset + (i + 4) * 4 + 1, 2)}\tcompanionSpawner.s:@presetCompanionData"));
        var dimitri = _placements.Single(p => p.Id == 0x67 && p.Sub == 3 && p.Group == 0 && p.Room == 0xaa);
        int at = preset + dimitri.Sub * 4;
        Scene("dimitri_rooms", "group\troom\trole\tx\ty\tsource",
            [$"{dimitri.Group}\t{dimitri.Room:x2}\tpreset\t{_rom[at + 2]:x2}\t{_rom[at + 1]:x2}\tmainData.s:{dimitri.Label}"]);
        const string warp = "group\troom\ttransition\tposition\trequest\tsource";
        Scene("companion_forest_return_warp", warp,
            [HexFields(_symbols["companionScript_warpOutOfForest@outOfForestWarp"], 5) + "\tscriptHelper.s:@outOfForestWarp"]);
        Scene("fairies_woods_return_warp", warp,
            [HexFields(_symbols["fairyHidingMinigame_subid01@warpDestination"], 5) + "\tfairyHidingMinigame.s:@warpDestination"]);
        Scene("bomb_upgrade_fairy_bombs", "index`ty-offset`tx-offset`tdelay",
            Rows(4, i => $"{i}\t{HexFields(_symbols["bombUpgradeFairy_subid01@bombPositions"] + i * 3, 3)}"));
        Scene("nayru_intro_vignette_monkeys", "index`ty`tx`tstone-counter`tanimation", Rows(10, i =>
        {
            int p = _symbols["interactionCode39_body@monkeyPositions"] + i * 4;
            return $"{i}\t{HexFields(p, 2)}\t{_rom[p + 2]}\t{_rom[p + 3]}";
        }));
        int monkeyPlacement = _symbols["objectData7717"];
        int monkeyInit = _symbols["interactionCode39_body@subid1Init"];
        if (_rom[monkeyPlacement] != 0xf1 || _rom[monkeyPlacement+3] != 0xff ||
            _rom[monkeyInit+20] != 0x06)
            throw new InvalidDataException("Monkey disappearance must begin with one unpositioned parent and its native child-count instruction.");
        int jumpSpeeds = _symbols["interactionCode39_body@jumpSpeeds"];
        Scene("nayru_vignette_monkey_spawn", "id	subid	children	jump-speeds",
            [$"{HexFields(monkeyPlacement+1, 2)}	{_rom[monkeyInit+21]}	" +
                string.Join(',', Rows(4, i => unchecked((short)(_rom[jumpSpeeds+2*i] | (_rom[jumpSpeeds+2*i+1]<<8))).ToString()))]);
        int[] windCounts = [5, 16, 3];
        Scene("raftwreck_helpers", "helper-subid\tindex\ty\tx\teffect-subid\tcounter", Enumerable.Range(3, 3).SelectMany(id =>
            Rows(windCounts[id - 3], i => $"{id}\t{i}\t{HexFields(_symbols[$"interactionCode64@subid{id}Objects"] + i * 4, 4)}")));
        Scene("farore_sparkles", "subid\ty\tx\tangle\tsource", Rows(8, i =>
        {
            int p = _symbols["objectData_faroreSparkle"] + 2 + i * 4;
            return $"{HexFields(p, 3)}\t{_rom[_symbols["interac11_subid01@initialAngles"] + i]:x2}\tobjects/ages/extraData1.s:objectData_faroreSparkle;faroreMakeChest.s:@initialAngles";
        }));

        int tile = _rom[_symbols["miscPuzzles_mermaidsCaveDungeonOpeningScript"] + 7];
        Scene("mermaids_cave_entrances", "group\troom\tid\tsubid\tx\ty\topen-tile\tsource",
            _placements.Where(p => p.Id == 0x90 && p.Sub == 0x12 && p.Op == 2).Select(p =>
                $"{p.Group}\t{p.Room:x2}\t{p.Id:x2}\t{p.Sub:x2}\t{p.X:x2}\t{p.Y:x2}\t{tile:x2}\tobjects/ages/mainData.s:{p.Label};miscPuzzles.s:miscPuzzles_subid12"));

        Scene("fairies_woods_scrambler", "room\tup\tright\tdown\tleft\tsource", Rows(9, i =>
            $"{0x70 + i / 3 * 16 + i % 3:x2}\t{HexFields(_symbols["screenTransitionForestScrambler@forestScramblerTable"] + i * 4, 4)}\tbank1.s:@forestScramblerTable"));
        int FairyRoom(int i, int state) => _rom[_symbols["func_03_6103@state" + (i * 3 + state)] + 6];
        Scene("fairies_woods_hidden_spots", "room\tpacked-position\tfairy-index\tsource", Rows(3, i =>
            $"{FairyRoom(i, 1):x2}\t{HexFields(_symbols["fairyHidingMinigame_subid01@table"] + i * 2, 2)}\tfairyHidingMinigame.s:@table"));
        Scene("fairies_woods_hiding_rooms", "index\troom\tpreset\tsource", Rows(3, i =>
            $"{i}\t{FairyRoom(i, 1):x2}\t{FairyRoom(i, 2):x2}\tmiscCutscenes.s:CUTSCENE_FAIRIES_HIDE"));
        Scene("fairies_woods_movement", "index\tinitial-y\tinitial-x\tangle\tcounter\ttarget-y\ttarget-x\tdirection\tpalette\tsource",
            Rows(22, i =>
            {
                int p = _symbols["forestFairy_loadMovementPreset@data"] + i * 4;
                int a = _rom[p], b = _rom[p + 1], c = _rom[p + 2], d = _rom[p + 3];
                return $"{i}\t{a & 0xf8:x2}\t{b & 0xf8:x2}\t{(a & 7) * 4:x2}\t{(b & 7) + 1}\t{c & 0xf8:x2}\t{d & 0xf8:x2}\t{c & 1}\t{d & 7}\tforestFairy.s:@data+{i:x2}";
            }));

        Scene("shooting_gallery_targets", "index\tpacked-position\tsource", Rows(10, i =>
            $"{i}\t{_rom[_symbols["shootingGallery_targetPositions_lynna"] + i]:x2}\tshootingGallery.s:shootingGallery_targetPositions_lynna"));
        Scene("shooting_gallery_rings", "index\tring\tsource", Rows(16, i =>
            $"{i}\t{_rom[_symbols["shootingGallery_giveRandomRingToLink@ringList"] + i]:x2}\tscriptHelper.s:shootingGallery_giveRandomRingToLink@ringList"));
        Scene("shooting_gallery_layouts", "index\t" + string.Join('\t', Rows(10, i => "tile" + i)) + "\tsource",
            Rows(10, i => $"{i}\t{HexFields(_symbols["shootingGallery_targetTiles_lynna"] + 10 * i, 10)}\tshootingGallery.s:shootingGallery_targetTiles_lynna"));
        Scene("shooting_gallery_results", "index\tscore-delta\ttext-id\tsource-line\tutf8-base64\tsource", Rows(22, i =>
        {
            var script = _symbols.Files["gallery-results"][i];
            int bcd = i == 20 ? 0 : Word(_symbols["shootingGallery_addValueToScore@scores"] + Math.Min(i, 20) * 2);
            int score = (bcd >> 12) * 1000 + ((bcd >> 8) & 15) * 100 + ((bcd >> 4) & 15) * 10 + (bcd & 14);
            if ((bcd & 1) != 0) score = -score;
            int id = BigWord(script.Lines[0] + 1);
            return $"{i}\t{score}\t{id:x4}\t{script.Lines[1]}\t{Base64(RawDialogue(id))}\tscripts.s:{script.Label}";
        }));
        var print = _symbols.Files["gallery-print"];
        int ongoing = BigWord(print[2].Lines[0] + 1), final = BigWord(print[5].Lines[0] + 1);
        Scene("shooting_gallery_result_script", "wait-line\tbranch-line\tongoing-text-line\tongoing-enable-line\tongoing-end-line\tfinal-text-line\tfinal-enable-line\tfinal-end-line\tongoing-text-id\tfinal-text-id\tongoing-utf8-base64\tfinal-utf8-base64",
            [string.Join('\t', print.Select(entry => entry.Lines[1])) + $"\t{ongoing:x4}\t{final:x4}\t{Base64(RawDialogue(ongoing))}\t{Base64(RawDialogue(final))}"]);

        Table("npcs/palace_friendly_soldiers", "# index\tmode\tpalette\ttext-id\tutf8-base64\tsource\n" + string.Join('\n', Rows(16, i =>
        {
            int id = 0x5900 + _rom[_symbols["soldierSetTextToShow@soldierTextIndices"] + i];
            return $"{i}\t{_rom[_symbols["soldierSubid0d@behaviours"] + i]}\t{(i < 7 ? 1 : 2)}\t{id:x4}\t{Base64(RawDialogue(id))}\tsoldier.s:@behaviours/scriptHelper.s:@soldierTextIndices";
        })) + "\n");
        ReadSceneRooms();
    }

    private void ReadSceneRooms()
    {
        var labels = _symbols.Files["scene-room-names"].ToDictionary(b => b.Lines[0] & BankMask, b => b.Label);
        string Name(int bank, int i) => labels[Word(_symbols["objectTable" + bank] + i * 2) & BankMask];
        const string source = "code/ages/cutscenes/miscCutscenes.s:cutscene_disableLcdLoadRoomResetCamera";
        string Row(int i) => $"{i:x2}\t{HexFields(_symbols["cutscene_disableLcdLoadRoomResetCamera@data"] + 2 * i, 2)}\t{Name(2, i)}\t{source}";
        const string columns = "index\tgroup\troom\tscene\tsource";
        Scene("maku_seed_rooms", columns, [Row(0x12), Row(0x13)]);
        Scene("black_tower_ending_room_sets", columns,
            new[] { 8, 9, 10, 11, 12, 17 }.Select(i => Row(i) + " / objects/ages/extraData3.s:objectTable2"));
        int p = _symbols["endgameCutsceneHandler_0a@state1@table_5f1c"];
        Scene("black_tower_ending_credits_rooms", "index\tgroup\troom\tscene\tuncmp\tpalette\tsource",
            Enumerable.Range(0, 4).Select(i => $"{i}\t{HexFields(p + 2 * i, 2)}\t{Name(1, i)}\t{_rom[p + 8 + i]:x2}\t{_rom[p + 12 + i]:x2}\tcode/ages/cutscenes/endgameCutscenes.s:state1 / objects/ages/extraData2.s:objectTable1"));
    }
}
