using System.Text.RegularExpressions;

namespace Oracles.Importer;

/// <summary>Resolves graphics formats, entry points and debug locations against each game's build.</summary>
internal static partial class NativeIndexCompiler
{
    internal static AssemblySourceRepository OpenSource(string source, string game)
    {
        string upper = game.ToUpperInvariant();
        return new AssemblySourceRepository(source,
            ["ROM_" + upper, upper + "_ENGINE", "REGION_US", "BUILD_VANILLA", "ENABLE_US_BUGFIXES"]);
    }

    internal static NativeAssetIndex Build(string definitions, string source, string agesSymbols, string seasonsSymbols,
        byte[] images, int workers)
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
        var agesSheets = new List<NativeAssetIndex.Graphic>();
        var seasonsSheets = new List<NativeAssetIndex.Graphic>();
        void Ages() => AddGame("ages", agesSymbols, index.Ages, agesSheets);
        void Seasons() => AddGame("seasons", seasonsSymbols, index.Seasons, seasonsSheets);
        if (workers == 1)
        {
            Ages();
            Seasons();
        }
        else Parallel.Invoke(new ParallelOptions { MaxDegreeOfParallelism = workers }, Ages, Seasons);
        // the order of the two sections in the contract is independent of task completion order.
        index.Graphics.AddRange(agesSheets);
        index.Graphics.AddRange(seasonsSheets);
        return index;

        void AddGame(string game, string symbolsPath, NativeSymbols bindings, List<NativeAssetIndex.Graphic> sheets)
        {
            string folder = Path.Combine(definitions, game);
            var symbols = ImportWorkspace.ReadSymbols(symbolsPath);
            var repository = OpenSource(source, game);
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
                ? new[] { "roomsInAltWorldTable", "checkTilesetOverride@checkJabuFlooded@jabuBitset", "room0595", "room0543",
                    "interactionCode3b@subid1And2ScriptTable", "interactionCode3b@subid3And4ScriptTable", "interactionCode3b@subid5ScriptTable" }
                : new[] { "roomsInAltWorldTable", "updateGrassAnimationModifier@grassAnimationValues",
                    "mapMenu_drawJewelLocations@jewelLocations", "itemDrop_magnetGlovePullSpeed",
                    "subrosiaDropSet", "table_67f0", "gfx_key_orechunk", "objectOscillateZ_body@zOffsets",
                    "screenFlashingData@data1", "specialWarp_subidC", "table_52a4",
                    "specialWarp_subid4@state0", "specialWarp_subid4@table_51e5", "specialWarp_subid4@state1",
                    "specialWarp_subidD", "specialWarp_subidC@fadeoutTransition",
                    "interactionCode9b@state1", "strangeBrothersSubId0State3@warpDestVariables", "d4KeyHole@warpDestVariables" })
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
            BindDialogue(folder, bindings);
            if (game == "ages") foreach (string name in new[]
            {
                "interactionCode88@initSubid0", "miscPuzzles_subid1b", "miscPuzzles_subid1c", "miscPuzzles_subid1d",
                "interaction88Animations", "interaction88OamDataPointers", "interaction6bAnimations",
                "interaction6bOamDataPointers",
            }) Bind(name);
            if (game == "seasons") foreach (string name in new[]
            {
                "interactionCode48@table_700e", "interactionCode48@table_701e", "interactionCode48@table_702c",
                "makuTreeTextIndices",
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
            Bind("objectSetCollideRadius");
            if (game == "ages") foreach (string name in new[]
            {
                "pumpkinHead_body_state08", "pumpkinHead_ghost_state08", "interactionCode60@spawnMode1",
                "interactionCode19@state0", "interactionCode79@collisionRadii", "interactionCodea4@state0", "treasureObjectData30",
                "interactionCodea4@state1", "interactionCodea4@angles", "interactionCode78@tileReplacement",
                "interactiondc_subid0D", "interactiondc_subid0E@state1", "partCode33@subid0_state0", "func_65d5",
                "moonlitGrotto_onArmosSwitchPressed", "moonlitGrotto_orb", "partCode24@normalStatus",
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
                "tileReplacement_group0Map81", "tileReplacement_group0Map0d", "tileReplacement_group0Map1d",
                "tileReplacement_group0Mape4", "tileReplacement_group0Map56", "interactionCode90@scriptTable",
                "interactionCode90@jewelPositions", "interactionCode90@gateOpenTiles", "interactionCode90@puffPositions",
                "interactionCode92@state0", "interactionCode92@xPositions", "tileReplacement_group0Map63", "tileReplacement_group0Map42",
                "jewelHelperScript_createBridgeToXJewelMoldorm", "jewelHelperScript_XjewelMoldorm",
                "tileReplacement_group0Mapf4",
                "horonVillagePortalBridgeSpawner",
                "tileReplacement_group4Map78", "tileReplacement_group4Map64@tileReplaceTable",
                "tileReplacement_group4Map61@rect", "d4floorTrapRoom_tilesToBreak",
                "d8LavaRoomsReplaceLavaSpewingFace@tileReplacetable", "replaceAllLavaTilesInGivenRange",
                "tileReplacement_group5Map65@leftLava", "tileReplacement_group5Map65@bottomRightLava",
                "tileReplacement_group5Map67@topLeftLava", "tileReplacement_group5Map67@topRightLava", "tileReplacement_group5Map67@bottomLava",
                "interactionCode69@subid0@state0@table_5976", "table_5b0d",
                "interactionCode67@table_579a", "enemyCode28", "podoboo_state8", "podoboo_beginMovingUp", "podoboo_updatePosition", "podoboo_counter1Vals",

                "item13OamDataPointers", "itemCode24@slingshotAngleTable", "seasonsTable_0c_694c",
                "table_5053",
                "table_50cb",
                "table_511a",
                "table_554f", "partCode26@table_66d2", "table_6669", "partCode2c", "label_10_270",
                "screenFlashingData@data4",
                "bank3CutsceneLoadRoomOfRites", "flameOfDestructionCutscene_state1@warpDest",
                "enemyCode7c@state1", "seasonsFunc_0e_5523",
                "interactionCodeb0@positions",
                "loadInteracIdb4@subid6",
                "twinrovaWitches_getOamFlags@oamFlagsData",
                "spr_magnet_gloves", "magnetTilesTable",
                "parentItemCode_magnetGloves@offsetsToCheck",
                "interactionCode62@subid1@table_504b",
                "interactionCode7b@table_75c1",
                "interactionCodea2@directions",
                "itemCode29@magnetBallSpeeds",
                "magunesuTable_0d_6cde",
                "magunesuTable_0d_6d14",
                "table_5594",
                "table_559c",
                "table_55a2",
                "table_55a8",
                "table_55ab",
                "table_55af",
                "enemyCode7c@subid2@table_74ed",
                "enemyCode7c@subid2@table_7524",
                "enemyCode7c@subid2@table_75b7",
                "table_7751",
                "enemyCode55@seasonsTable_0d_7462",
                "movingSidescrollConveyorScriptTable",
                "enemyCode12",
                "enemyCode15",
                "enemyCode21",
                "ironMask_state_uninitialized",
                "ironMask_updateCollisionsFromLinkRelativeAngle",
                "ironMask_chooseRandomAngleAndCounter1@counter1Vals",
                "ironMask_chooseAmountOfTimeToStand@counter1Vals",
                "gohma_positionOffsets",
                "gohma_decideMovementDuration@counter1Vals",
                "gohma_counter1Vals",
                "gohma_claw_setPositionInLunge@positions",
                "gohma_clawSlamPositionOffsets",
                "gohma_gel_subid0@gohma_gel_seasonsTable_0d_6e4a",
                "gohma_gel_subid3@seasonsTable_0d_6f73",
                "seasonsTable_0d_6f95",
                "seasonsTable_0c_68ed", "seasonsTable_0c_69c1",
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
                "introCinematic_moveBlackBarsIn",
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
                "applyRoomSpecificTileChangesAfterGfxLoad@tileChangesGroupTable", "roomTileChangesAfterLoad05",
                "roomTileChangesAfterLoad05@rect",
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
                BindPlacements(folder, bindings);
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
            BindVisuals(game, repository, symbols, bindings, rom);
            BindTables(game, repository, symbols, bindings);
            BindScripts(game, folder, repository, symbols, bindings, rom);
            if (game == "ages") BindGoronEntries(bindings);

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
            BindGraphics(game, folder, source, symbols, sheets);
            repository.AssertReadOnce();
        }
    }
}
