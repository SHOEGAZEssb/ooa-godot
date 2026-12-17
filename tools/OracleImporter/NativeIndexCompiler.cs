using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Oracles.Importer;

/// <summary>Resolves graphics formats, entry points and debug locations against each game's build.</summary>
internal static partial class NativeIndexCompiler
{
    internal static NativeAssetIndex Build(string root, string source, string agesSymbols, string seasonsSymbols, byte[] images)
    {
        var index = new NativeAssetIndex();
        foreach (string line in File.ReadLines(seasonsSymbols))
        {
            var match = Regex.Match(line, @"^000000([0-9a-f]{2}) ((?:UNIQUE_GFXH_|GFXH_|PALH_)\w+)$");
            if (!match.Success) continue;
            string label = match.Groups[2].Value;
            string prefix = label.StartsWith("UNIQUE_", StringComparison.Ordinal) ? "UNIQUE_GFXH_" : label[..5];
            index.Headers.Add(prefix + match.Groups[1].Value, label);
        }
        var workspace = new ImportWorkspace(source);
        AddGame("ages", agesSymbols, index.Ages);
        AddGame("seasons", seasonsSymbols, index.Seasons);
        return index;

        void AddGame(string game, string symbolsPath, NativeSymbols bindings)
        {
            var symbols = workspace.ReadSymbols(symbolsPath);
            var upper = game.ToUpperInvariant();
            var repository = new AssemblySourceRepository(source,
                ["ROM_" + upper, upper + "_ENGINE", "REGION_US", "BUILD_VANILLA", "ENABLE_US_BUGFIXES"]);
            foreach (string name in new[] { "objectDataGroupTable", "parseObjectData", "warpDestTable",
                "warpSourcesTable", "getLinkWarpQuadrant", "applyWarpDest_b04", "findWarpSourceAndDest",
                "warpTileTable", "facingDirAfterWarpTable", "linkState0a",
                "checkSkipPointer", "initializeGame", "initializeRoom", "cutscene00",
                "gfxHeaderTable", "gashaSpotRooms", "dungeonMapFloorNameTiles", "dungeonMapSymbolPositions",
                "mapGetRoomText@specialCode2", "mapGetRoomText@specialCode3", "mapGetRoomText@specialCode4",
                "checkAdvanceShopVisited", "giveTreasure_body@seedSatchelCapacities",
                "spr_boomerang", "beetle_chooseRandomAngleAndCounter1@counter1Vals",
                "waterTektike_setSpeedFromCounter1@speedVals", "applyRoomSpecificTileChangesAfterGfxLoad@tileChangesGroupTable",
                "itemDropTables", "itemDropSetTable", "itemDropProbabilityTable", "itemDropAvailabilityTable",
                "partCode01@itemDropTreasureTable", "itemDropConveyorTilesTable", "itemDrop_initGfx@spriteData",
                "partData", "part01Animations", "part01OamDataPointers", "pushableTilePropertiesTable",
                "interactableTilesTable", "enemyUnspawnableTilesTable", "textTableENG", "textOffset1Table", "textOffset2Table",
                "staticDungeonObjects", "clearStaticObjects", "tilesetData", "uniqueGfxHeaderTable", "secretSymbols",
                "secretXorCipher", "signTextGroupTable", "chestDataGroupTable", "getRupeeValue@rupeeValues", "treasureObjectData" })
                Bind(name);
            foreach (string line in File.ReadLines(symbolsPath))
                if (line.Length > 9 && line.AsSpan(9).StartsWith("TREASURE_OBJECT_", StringComparison.Ordinal))
                    bindings.Treasures.Add(Convert.ToUInt16(line[..8], 16), line[9..]);
            foreach (string name in game == "ages"
                ? new[] { "roomsInAltWorldTable", "checkTilesetOverride@checkJabuFlooded@jabuBitset", "room0595", "room0543" }
                : new[] { "mapMenu_drawJewelLocations@jewelLocations", "itemDrop_magnetGlovePullSpeed",
                    "subrosiaDropSet", "table_67f0", "gfx_key_orechunk", "objectOscillateZ_body@zOffsets",
                    "screenFlashingData@data1" })
                Bind(name);
            foreach (char suffix in "0123456789ABCEF") Bind("warpTransition" + suffix);
            foreach (string name in new[] { "tileTypesTable", "hazardCollisionTable", "itemPassableTilesTable",
                "itemPassableCliffTilesTable", "breakableTileModes", "breakableTileCollisionTable", "tileUpdateRoomFlagsOnBreakTable",
                "tileIncreaseGashaMaturityOnBreakTable", "cliffTilesTable", "landableTileFromCliffExceptions",
                "checkLinkJumpingOffCliff@wallDirections", "linkState12@cliffSpeedTable", "singleTileChangeGroupTable",
                "linkApplyTileTypes@tileType_crackedFloor", "maplePresentLocationsTable" })
                Bind(name);
            Bind(game == "ages" ? "maplePastLocations" : "linkApplyTileTypes@tileType_cracked_ice");
            foreach (var node in repository.Open("constants/common/globalFlags.s").Nodes)
                if (node.IsActive && node.Name.StartsWith("GLOBALFLAG_", StringComparison.Ordinal) &&
                    node.Operands.Count == 1 && node.Operands[0] == "db") bindings.Flags.Add(node.Name);
            foreach (string name in symbols.Keys.Cast<string>().Where(n => n.StartsWith("gfx_blurb_", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)) Bind(name);
            foreach (var layout in NativeSymbols.MenuLayouts)
                if (!layout.Ages.HasValue || layout.Ages.Value == (game == "ages")) Bind(layout.Symbol);
            foreach (string name in new[] { "presentMapTextIndices", "pastMapTextIndices", "presentMinimapPopups",
                "pastMinimapPopups", "mapMenu_dungeonEntranceText", "mapIconOamTable", "mapMenu_tileSubstitutionTable",
                "dungeonMapFloorListStartPositions", "inventorySubscreen0_drawStoredItems@itemPositions",
                "itemSubmenu2EssencePositions", "inventoryMenuState2@itemSubmenuWidths", "table_5ae5",
                "seedAndHarpSpriteTable", "subscreen1TreasureData", "inventorySubmenu1_drawCursor@data",
                "inventorySubmenu2_drawCursor@offsets", "ringMenu_getSpriteOffsetForRingBoxPosition@offsets",
                "itemSubmenu2BlurbDisplayData", "itemSubmenu2TextIndices", "drawSecretInputCursors@lowerOptionsOffsets" })
                Bind(name);
            foreach (string name in game == "ages"
                ? new[] { "mapMenu_state0@present", "mapMenu_state0@past", "presentTreeWarps", "pastTreeWarps",
                    "gfxRegisterStates", "secretListMenu_getSecretData@unlinked", "secretListMenu_getSecretData@linked" }
                : new[] { "mapMenu_state0@overworld", "treeWarps" })
                Bind(name);
            if (game == "ages")
                for (int i = 1; i <= 0x19; i++) Bind($"secretTextTable@text{i:x}");
            foreach (string file in new[] { "extraData1", "enemyData", "extraData2", "mainData", "extraData3", "extraData4" })
            {
                string path = $"objects/{game}/{file}.s";
                if (File.Exists(Path.Combine(source, path))) Map(path, true);
            }
            Map($"data/{game}/warpSources.s", false);
            Map($"data/{game}/warpDestinations.s", false);
            BindDialogue(Path.Combine(root, game), bindings);
            if (game == "ages") foreach (string name in new[]
            {
                "interactionCode88@initSubid0", "miscPuzzles_subid1b", "miscPuzzles_subid1c", "miscPuzzles_subid1d",
                "interaction88Animations", "interaction88OamDataPointers", "interaction6bAnimations",
                "interaction6bOamDataPointers",
            }) Bind(name);
            if (game == "seasons") foreach (string name in new[]
            {
                "interactionCode48@table_700e", "interactionCode48@table_701e", "interactionCode48@table_702c",
                "makuTreeTextIndices", "script4e25@outsideDungeon1", "script4e25@outsideDungeon2",
                "script4e25@outsideDungeon3",
            }) Bind(name);
            if (game == "ages") foreach (string name in new[]
            {
                "tokayWithDimitri1Script", "tokayWithDimitri2Script@runAway",
                "agesFunc_10_7298@playWaveSoundAtRandomIntervals_body@data", "tokayRunStinkBagCutscene@jumpPaths",
                "pirateSubid4Script_insertEyeball", "pirate_openEyeballCave", "interactionCodec4@state3",
                "interactionCodec4@resetPushCounter",
            }) Bind(name);
            if (game == "ages") foreach (string name in new[]
            {
                "ambiGuard_tossesLinkOut_scriptTable", "ambiGuard_attacksLink_scriptTable", "func_03_7493@table_7513",
            }) Bind(name);
            Bind("objectMakeTileSolid");
            if (game == "ages") foreach (string name in new[]
            {
                "pumpkinHead_body_state08", "pumpkinHead_ghost_state08", "interactionCode60@spawnMode1",
                "interactionCode79@collisionRadii", "interactionCodea4@state0", "treasureObjectData30",
                "interactionCodea4@state1", "interactionCodea4@angles", "interactionCode78@tileReplacement",
                "interactiondc_subid0D", "interactiondc_subid0E@state1", "partCode33@subid0_state0", "func_65d5",
                "moonlitGrotto_onArmosSwitchPressed",
            }) Bind(name);
            foreach (string name in new[]
            {
                "interactionCodece@mimicBush", "interactionCodece@bushYOffsets", "interactionCodece@treasuresToSell",
                "interactionCodece@rupeeValues", "interactionCodece@offerItemTextIndices", "wObtainedRingBox",
                "wRingsObtained", "wNumRingsAppraised", "nextToOverworldKeyhole", "interactionCode18@state0",
            }) Bind(name);
            if (game == "ages") foreach (string name in new[]
            {
                "setTileToDoor", "getVinePosition", "replaceVineTiles", "setTileToWitheredVine",
            }) Bind(name);
            if (game == "ages")
                foreach (string name in symbols.Keys.Cast<string>().Where(n => n.StartsWith("tileReplacement_group", StringComparison.Ordinal))
                    .Order(StringComparer.Ordinal)) Bind(name);
            foreach (string name in new[]
            {
                "specialObject08AnimationDataPointers", "linkCutscene_zOscillation2",
            }) Bind(name);
            if (game == "ages") foreach (string name in new[]
            {
                "linkCutsceneB@state0", "pregameIntroCutsceneHandler@stateB", "pregameIntroCutsceneHandler@stateC",
            }) Bind(name);
            if (game == "seasons") Bind("linkCutsceneA@state0");
            foreach (string name in new[]
            {
                "rickyState5Substate0", "rickyState8", "rickyStartPunch", "rickySetJumpSpeed",
                "companionCheckHopDownCliff", "bank:05:rickyState1", "rickyState3", "rickyState4", "item2aAnimations",
                "item2aOamDataPointers", "itemData", "itemCode28", "itemCode2a", "itemCode28@rickyData",
                "itemCode2a@offsets", "checkCollisionPosition_disallowSmallBridges@specialCollisions",
                "rickyHoleCheckOffsets", "rickyCheckHopUpCliff@cliffOffset_oneUp_right",
                "rickyBreakTilesOnLanding@offsets",
            }) Bind(name);
            if (game == "ages") foreach (string name in new[]
            {
                "cutscene02@state0", "cutscene02@data_7d63", "uncmpGfxHeader3d", "uncmpGfxHeader3e", "uncmpGfxHeader3f",
                "dungeonsUsingToggleBlocks", "replaceToggleBlocks@state2", "replaceToggleBlocks@state1",
                "gfx_animations_2",
            }) Bind(name);
            if (game == "seasons") foreach (string name in new[]
            {
                "tileReplacement_group2_3Mapa4", "tileReplacement_group2_3Mapab", "tileReplacement_group1Map35",
                "tileReplacement_group0Map62", "tileReplacement_group2_3Mapb5", "tileReplacement_group0Map60",
                "tileReplacement_group0Map61", "tileReplacement_group0Map70", "tileReplacement_group0Map71",
                "tileReplacement_group0Map81", "horonVillagePortalBridgeSpawner",
            }) Bind(name);
            if (game == "seasons")
            {
                Bind("gfx_animations_1");
                var explicitCounts = new List<int>();
                foreach (string file in new[] { "uniqueGfxHeaders", "gfxHeaders" })
                {
                    int address = 0;
                    foreach (var node in repository.Open($"data/seasons/{file}.s").Nodes.Where(n => n.IsActive))
                    {
                        if (node.Name is "m_UniqueGfxHeaderStart" or "m_GfxHeaderStart")
                        {
                            string prefix = node.Name == "m_GfxHeaderStart" ? "gfxHeader" : "uniqueGfxHeader";
                            address = (int)symbols[prefix + node.Operands[0].TrimStart('$')]!;
                        }
                        if (node.Name != "m_GfxHeader") continue;
                        if (node.Operands.Count > 2) explicitCounts.Add(address);
                        address += 6;
                    }
                }
                explicitCounts.Sort();
                bindings.Files["gfx/explicit-count"] = [new("m_GfxHeader", explicitCounts)];
            }
            foreach (string name in new[]
            {
                "data_5951", "introCinematic_inTemple_state0", "introCinematic_inTemple_state0@nextTriforce",
                "introSpriteTriforceSubid@substate1", "templeIntro_simulatedInput", "linkCutscene_zOscillation0",
                "linkCutscene_zOscillation1", "initWaveScrollValues_body@sineWave",
                "introCinematic_preTitlescreen_titleSizeData", "interactionCoded3@birdPositionsAndAppearanceDelays",
                "interactionCoded2@positions", "intro_capcomScreen@state0", "introCinematic_ridingHorse_state0",
                "introCinematic_ridingHorse_state7", "introCinematic_ridingHorse_state8",
                "introCinematic_inTemple_state4", "introCinematic_preTitlescreen_state0",
                "introCinematic_preTitlescreen_state1",
            }) Bind(name);
            if (game == "ages") foreach (string name in new[]
            {
                "introCinematic_ridingHorse_state2", "introCinematic_ridingHorse_state3",
                "introCinematic_ridingHorse_state4", "introCinematic_ridingHorse_state5",
                "introCinematic_moveBlackBarsOut", "interactionCode75@subid4Init",
                "interactionCode75@initSpeedToScrollLeft",
            }) Bind(name);
            if (game == "seasons") foreach (string name in new[]
            {
                "interactionCode75", "introCinematic_ridingHorse_state1",
            }) Bind(name);
            if (game == "seasons") foreach (string name in new[]
            {
                "seasonsTable_09_7f33", "gfxRegisterStates", "dinsTroupeVramAndCollisions",
                "roomTileChangesAfterLoad0e@vramTilesAndCollisions", "w3VramTiles", "tileReplacement_group0Mapd9",
                "tileReplacement_group0Map7f", "itemData", "interactionCodee6_state0@sparklesData",
                "interactionCodee6_state1@rodOfSeasons@seasonsTable_15_705f", "label_07_227@data",
                "interactionCodec6@state1", "interactionCodec6@state3", "interactionCodec6@warpDestVariables",
                "interactionCode12@subid00",
            }) Bind(name);
            foreach (string name in new[]
            {
                "specialObject00AnimationDataPointers", "updateLinkSpeed_withParam@speedTable", "linkSetSwimmingSpeed",
                "linkUpdateInAir", "linkUpdateInAir_sidescroll", "linkUpdateFlippersSpeed", "parentItemCode_feather",
                "setLinkMountingSpeed", "companionDismount", "linkState01_sidescroll", "linkUpdateKnockback",
                "sidescrollUpdateActiveTile", "overworldSwimmingState1", "linkUpdateDiving", "warpTransition5_01",
                "parentItemCode_harp@sfxList", "companionCallableRooms",
            }) Bind(name);
            if (game == "ages") foreach (string name in new[]
            {
                "linkUpdateVelocity@directionButtonPressed", "linkUpdateVelocity@mermaidSuit",
            }) Bind(name);
            foreach (string name in new[]
            {
                "initialFileVariables", "initialFileVariables_standardGame", "checkDisplayEraOrSeasonInfo",
                "itemDrop_spawnEnemy", "enemyData", "itemDrop_spawnEnemy@enemiesToSpawn", "showInfoTextForTile@data",
            }) Bind(name);
            if (game == "ages") foreach (string name in new[]
            {
                "initialFileVariables_heroGame", "initialFileVariables_linkedGame",
                "checkTilesetOverride@checkMakuTreeSaved",
            }) Bind(name);
            if (game == "seasons") foreach (string name in new[]
            {
                "checkLinkPushingAgainstTreeStump@relativeTile", "checkLinkPushingAgainstTreeStump@speedValues",
                "seasonsFunc_05_5ed3@relativeTile", "seasonsFunc_05_5ed3@speedValues", "data_6012",
            }) Bind(name);
            if (game == "ages") foreach (string name in new[]
            {
                "interactionCodec2@warpDest", "pirateCaptain_warpOut@unlinkedWarp", "pirateCaptain_warpOut@linkedWarp",
            }) Bind(name);
            foreach (string name in new[]
            {
                "loadDeathRespawnBufferPreset@respawnBuffers", "updateStatusBar_body@updateHeartDisplay",
                "paletteTransitionGroup0", "paletteTransitionGroup1",
            }) Bind(name);
            if (game == "ages") foreach (string name in new[]
            {
                "checkSymmetryCityPaletteTransition", "paletteTransitionGroup2", "roomSpecificCodeGroupTable",
                "wNumRupees",
            }) Bind(name);
            if (game == "seasons") foreach (string name in new[]
            {
                "loadCommonGraphics_body", "paletteTransitionSeasonData",
            }) Bind(name);
            string transitions = $"data/{game}/paletteTransitions.s";
            var transitionData = repository.Open(transitions).Nodes;
            bindings.Files[transitions] = [];
            for (int i = 0; i < (game == "ages" ? 3 : 2); i++)
            {
                string group = $"paletteTransitionGroup{i}";
                var lines = transitionData.Where(n => n.IsActive && n.EnclosingGlobalLabel == group &&
                    (game == "ages" ? n.Name == "dbbww" : n.Name == ".db" && n.Operands.Count == 4));
                bindings.Files[transitions].Add(new(group, lines.Select(n => n.Span.Start.Line).ToList()));
            }
            foreach (string name in new[]
            {
                "mapleState0", "checkAndSpawnMaple", "wMapleKillCounter", "wMapleState", "mapleState2@label_05_262",
                "mapleState9", "mapleCollideWithLink", "mapleMovementPatternIndices", "mapleShadowPathsTable",
                "mapleMovementPatternTable",
            }) Bind(name);
            if (game == "ages") foreach (string name in new[]
            {
                "specialObjectCode_mapleCutscene@initPositionSpeedAnimation@data", "objectOscillateZ_body@zOffsets",
            }) Bind(name);
            foreach (string name in new[] { "dimitriTileOffsets", "companionCheckHopDownCliff@directionOffsets",
                "companionCalculateAdjacentWallsBitset@offsets", "checkCollisionForCompanion", "itemAttributes",
                "mooshState8Substate1", "loadRememberedCompanion" }) Bind(name);
            foreach (string name in new[] { "partCode05", "partCode05@updateTile", "partCode05@flipOverworldSwitch",
                "partCode0c@tileValues", "partCode08@state0", "partCode06@subid0State2", "partActiveCollisions", "darkenRoom",
                "brightenRoomLightly", "interactionCode60@spawnMode1", "doorController_shutUntilEnemiesDead",
                "interactionCode1e@scriptSubidTable", "doorController_shutUntilTorchesLit",
                "doorController_closeDoorWhenLinkNotTouchingAndFlipcfc0", "interactionCode12@replacementTiles",
                "interactionCode13@state0", "interactionCode13@state2", "spawnChestAfterPuff", "interactionCode1e@interleaveDoorTile",
                "interactionCode1e@shutterTiles", "interactionCode12@subid04", "partCode09@updateTileBeforeDeletion",
                "partCode09@somethingOnButton", "partCode09@setTriggerAndPlaySound", "partCode0f", "partCode0f@state2",
                "partCode0f@state3" }) Bind(name);
            foreach (string name in new[] { "partCode10@textIndices", "partCode10@oamData", "part10Animations",
                "part10OamDataPointers", "seedTreeRefillLocations" }) Bind(name);
            if (game == "seasons") Bind("enemyCode5a@treeDataTable");
            if (game == "ages")
            {
                BindPlacements(Path.Combine(root, game), bindings);
                const string ship = "code/ages/pirateShip.s";
                bindings.Files[ship] = [];
                foreach (string label in new[] { "updatePirateShipAngle@shipDirectionsPast", "updatePirateShipAngle@shipDirectionsPresent",
                    "updatePirateShipPosition@speedComponents" })
                {
                    Bind(label);
                    var lines = repository.Open(ship).Nodes.SkipWhile(n => n.Kind != AssemblyNodeKind.Label ||
                        n.EnclosingGlobalLabel + n.Name != label).Skip(1).TakeWhile(n => n.Kind != AssemblyNodeKind.Label)
                        .Where(n => n.Kind == AssemblyNodeKind.Data && n.Operands.Count > 1).Select(n => n.Span.Start.Line);
                    bindings.Files[ship].Add(new(label, lines.ToList()));
                }
                Bind("interactiondc_subid0C");
                Bind("interactiondc_subid12");
            }
            foreach (string name in new[] { "interactionCode12@initialized", "interactionCode12@dungeonTextIndices",
                "interactionCode7e@dungeonRoomTable", "secretDataToEncodeTable@entry2", "convertSecretBufferToText@entry2" }) Bind(name);
            if (game == "ages")
            {
                foreach (string name in new[] { "interactionCode12@initialSpinnerValues", "secretDataToEncodeTable@header",
                    "secretDataToEncodeTable@entry1", "convertSecretBufferToText@entry1" }) Bind(name);
                string? current = null;
                foreach (var node in repository.Open("code/bank3.s").Nodes.Where(n => n.IsActive && n.EnclosingGlobalLabel == "secretDataToEncodeTable"))
                {
                    if (node.Kind == AssemblyNodeKind.Label)
                        current = node.Name is "@entry1" or "@entry2" or "@header" ? "secretDataToEncodeTable" + node.Name : null;
                    if (current == null || node.Kind != AssemblyNodeKind.Data || node.Operands.Count != 2) continue;
                    if (!bindings.Files.TryGetValue(current, out var fields)) bindings.Files[current] = fields = [];
                    fields.Add(new(node.Operands[0].TrimStart('<').Split('+')[0], []));
                }
            }
            foreach (string name in new[] { "interactionCodeb6@gashaSpotRanks", "interactionCodeb6@gfxHeaderToLoadWhenTreeDisappears",
                "interactionCodeb6@treeDisappearanceFrames", "interactionCodeb6@unearthed",
                "roomTileChangesAfterLoad08@sproutLayout", "roomTileChangesAfterLoad08@treeLayout" }) Bind(name);
            if (game == "ages") Bind("interactionCodeb6@tileReplacements");
            for (int i = 0x20; i <= 0x28; i++) Bind($"uncmpGfxHeader{i:x2}");
            for (int rank = 0; rank < 5; rank++)
            {
                Bind($"interactionCodeb6@rank{rank}Spot");
                Bind($"ringTierTable@tier{rank}");
            }
            if (game == "ages")
            {
                foreach (string name in new[] { "underWaterSurfaceTable", "seaEffectTileTable", "harmfulWaterTilesCollisionTable",
                    "currentsCollisionTable", "partCode2e@positionOffsets", "partCode2e@speedValues",
                    "replaceJabuTilesIfUnderwater@data1", "replaceJabuTilesIfUnderwater@data2",
                    "replacePollutionWithWaterIfPollutionFixed@aboveWaterReplacement",
                    "replacePollutionWithWaterIfPollutionFixed@belowWaterReplacement" }) Bind(name);
                const string surface = "data/ages/underwaterSurfaceData.s";
                var masks = repository.Open(surface).Nodes.Where(n => n.IsActive && n.Kind == AssemblyNodeKind.Data &&
                    n.EnclosingGlobalLabel?.StartsWith("underWaterSurfaceData_", StringComparison.Ordinal) == true).ToArray();
                string first = masks[0].EnclosingGlobalLabel!;
                Bind(first);
                bindings.Files[surface] = [new(first, masks.Select(n => n.Span.Start.Line).ToList())];
            }
            foreach (string name in new[] { "dungeonDataTable", "dungeonLayoutDataStart", "wGroup4RoomFlags",
                "dungeonRoomPropertiesGroup4Data", "dungeonRoomPropertiesGroup5Data", "replaceSwitchTiles@group4SwitchData",
                "replaceSwitchTiles@group5SwitchData", "interactionCode78@tileReplacement" }) Bind(name);
            foreach (char bit in "01237") Bind("standardTileSubstitutions@bit" + bit);
            string layouts = $"data/{game}/dungeonLayouts.s";
            bindings.Files[layouts] = repository.Open(layouts).Nodes.Where(n => n.IsActive && n.Kind == AssemblyNodeKind.Label &&
                n.Name.EndsWith("Layout", StringComparison.Ordinal)).Select(n => new NativeSymbols.Block(n.Name, [])).ToList();
            foreach (string name in new[] { "giveTreasure_body@itemsToRemoveTable", "giveTreasure_body@extraItemsToAddTable",
                "treasureCollectionBehaviourTable", "checkIncreaseGashaMaturityForGettingTreasure@data" }) Bind(name);
            string display = $"data/{game}/treasureDisplayData.s";
            var displayBlocks = bindings.Files[display] = [];
            foreach (var node in repository.Open(display).Nodes.Concat(repository.Open($"data/{game}/treasureCollectionBehaviours.s").Nodes))
            {
                if (!node.IsActive) continue;
                if (node.Kind == AssemblyNodeKind.Label && node.Name.StartsWith("treasureDisplayData", StringComparison.Ordinal))
                {
                    Bind(node.Name);
                    displayBlocks.Add(new(node.Name, []));
                }
                if (node.Kind != AssemblyNodeKind.Data) continue;
                if (node.EnclosingGlobalLabel?.StartsWith("treasureDisplayData", StringComparison.Ordinal) == true)
                    displayBlocks[^1].Lines.Add(node.Span.Start.Line);
                foreach (string operand in node.Operands.Where(s => s.StartsWith("<w", StringComparison.Ordinal)))
                    bindings.Addresses.TryAdd("treasure-variable:" + operand[1..], (int)symbols[operand[1..]]!);
            }
            byte[] rom = game == "ages" ? images[..OfflineImport.RomBytes] : images[OfflineImport.RomBytes..];
            if (game == "ages")
            {
                const string init = "initialFileVariables";
                var variables = bindings.Files[init] = Enumerable.Repeat(new NativeSymbols.Block("", []), 256).ToList();
                var offsets = new Dictionary<string, int>();
                foreach (var node in repository.Open("code/fileManagement.s").Nodes.Where(n => n.IsActive && n.Kind == AssemblyNodeKind.Data &&
                    n.EnclosingGlobalLabel?.StartsWith(init, StringComparison.Ordinal) == true && n.Name == ".db" && n.Operands.Count == 2))
                {
                    string label = node.EnclosingGlobalLabel!;
                    int offset = offsets.GetValueOrDefault(label);
                    int address = rom[bindings[label] + offset];
                    variables[address] = new(node.Operands[0].TrimStart('<').Split('.', '+')[0], []);
                    offsets[label] = offset + 2;
                }
            }
            BindVisuals(game, Path.Combine(root, game), repository, symbols, bindings, rom);
            BindTables(game, Path.Combine(root, game), repository, symbols, bindings, rom);
            BindScripts(game, Path.Combine(root, game), repository, symbols, bindings, rom);

            void Bind(string name)
            {
                if (symbols[name] is not int address || symbols.ContainsKey("ambiguous:" + name))
                    throw new InvalidDataException($"Missing or ambiguous {game} symbol {name}.");
                bindings.Addresses.TryAdd(name, address);
            }

            // retain source attribution only. Opcodes and operands belong to the ROM.
            void Map(string path, bool objects)
            {
                var blocks = new List<NativeSymbols.Block>();
                bindings.Files.Add(path, blocks);
                foreach (var node in repository.Open(path).Nodes)
                {
                    if (!node.IsActive) continue;
                    if (node.Kind == AssemblyNodeKind.Label)
                    {
                        string name = node.Name.StartsWith('@') ? node.EnclosingGlobalLabel + node.Name : node.Name;
                        if (objects && !Regex.IsMatch(name, "^group[0-7]Map[0-9a-f]{2}ObjectData$")) Bind(name);
                        blocks.Add(new(name, []));
                    }
                    if (node.Kind == AssemblyNodeKind.MacroInvocation &&
                        (objects || node.Name is "m_StandardWarp" or "m_PointerWarp" or "m_PositionWarp"
                            or "m_WarpListEndNoDefault" or "m_WarpDest"))
                        blocks[^1].Lines.Add(node.Span.Start.Line);
                }
            }
            // several menu assets are renamed on export. Match whole source sheets only.
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            var sheets = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string type in new[] { "gfx", "gfx_compressible" })
            foreach (string folder in new[] { "common", game })
            foreach (string file in Directory.EnumerateFiles(Path.Combine(source, type, folder)).Order(StringComparer.Ordinal))
            {
                if (Path.GetExtension(file) is not (".png" or ".bin")) continue;
                string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));
                names[hash] = file;
                sheets[hash + "/" + Path.GetFileName(file)] = file;
            }
            foreach (string path in Directory.EnumerateFiles(Path.Combine(root, game), "*", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/')).Order(StringComparer.Ordinal))
            {
                bool png = path.EndsWith(".png", StringComparison.Ordinal);
                string stem = Path.GetFileNameWithoutExtension(path);
                if (!png && !(path.EndsWith(".bin", StringComparison.Ordinal) &&
                    (stem.StartsWith("map_") || stem.StartsWith("flg_") || stem.StartsWith("flags_")))) continue;
                byte[] original = File.ReadAllBytes(Path.Combine(root, path));
                if (png && original[25] != 3) continue;
                string key = Convert.ToHexString(SHA256.HashData(original));
                if (!sheets.TryGetValue(key + "/" + Path.GetFileName(path), out string? fullPath) &&
                    !names.TryGetValue(key, out fullPath))
                {
                    if (png) throw new InvalidDataException($"Missing indexed source sheet for {path}.");
                    continue;
                }
                string name = Path.GetFileNameWithoutExtension(fullPath);
                if (symbols[name] is not int address || symbols.ContainsKey("ambiguous:" + name))
                    throw new InvalidDataException($"Missing or ambiguous graphic symbol {game}/{name}.");
                string cmp = Path.ChangeExtension(Path.Combine(source, "precompressed",
                    Path.GetRelativePath(source, fullPath)), ".cmp");
                int columns = png ? BinaryPrimitives.ReadInt32BigEndian(original.AsSpan(16)) / 8 : 0;
                int rows = png ? BinaryPrimitives.ReadInt32BigEndian(original.AsSpan(20)) / 8 : 0;
                int count = png ? columns * rows : original.Length / 16;
                int mode = 0;
                bool interleaved = name.StartsWith("spr_", StringComparison.Ordinal);
                string properties = Path.ChangeExtension(fullPath, ".properties");
                if (File.Exists(properties))
                {
                    foreach (string setting in File.ReadLines(properties))
                    {
                        string[] pair = setting.Split(':', 2, StringSplitOptions.TrimEntries);
                        if (pair[0] == "tile_padding") count -= int.Parse(pair[1]);
                        if (pair[0] == "interleave") interleaved = bool.Parse(pair[1]);
                    }
                }
                if (File.Exists(cmp))
                {
                    byte[] compressed = File.ReadAllBytes(cmp);
                    mode = compressed[0];
                    count = BinaryPrimitives.ReadUInt16LittleEndian(compressed.AsSpan(1)) / 16;
                }
                // the first PLTE color determines which end of the grayscale ramp is shade zero.
                const int firstColor = 41;
                index.Graphics.Add(new(path, address, count, mode, columns, rows, interleaved,
                    png && original[firstColor] == 0));
            }
        }
    }

    // a table selects named messages by their public TX identifiers. Never store their body or control codes.
    private static void BindDialogue(string folder, NativeSymbols bindings)
    {
        foreach (string file in Directory.EnumerateFiles(folder, "*.tsv", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal))
        {
            using var input = File.OpenText(file);
            string header = input.ReadLine() ?? "";
            string shape = header.Replace("`t", "\t");
            if (!Regex.IsMatch(shape, @"^# (?:text-id|id)\t(?:(?:position|text-position|textbox-position)\t)?(?:message|text|utf8)-base64(?:\tsource)?$"))
                continue;
            string path = Path.GetRelativePath(folder, file).Replace('\\', '/');
            var table = new NativeSymbols.DialogueTable(path, header, []);
            while (input.ReadLine() is string line)
            {
                string[] cells = line.Split('\t');
                ushort id = Convert.ToUInt16(cells[0], 16);
                string source = shape.EndsWith("\tsource", StringComparison.Ordinal) ? cells[^1] : "";
                if (source.Length != 0 && !source.Contains('/') && !source.Contains(".s:"))
                    throw new InvalidDataException($"Invalid dialogue source in {path}.");
                table.Entries.Add((id, source));
            }
            bindings.Dialogue.Add(table);
        }
    }
}
