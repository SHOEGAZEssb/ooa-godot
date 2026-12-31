using System.Collections;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    private static void BindVisuals(string game, AssemblySourceRepository repository, Hashtable symbols,
        NativeSymbols bindings, byte[] rom)
    {
        foreach (string key in new[] { "animationGroupTable", "animationGfxHeaders", "gfx_animations_1",
            "gfx_animations_2", "gfx_animations_3", "enemyData", "interactionData", "extraEnemyData", "partData",
            "objectGfxHeaderTable", "treeGfxHeaderTable" })
            bindings.Addresses.TryAdd(key, (int)symbols[key]!);
        foreach (string key in new[] { "spr_ricky", "spr_dimitri", "spr_moosh", "spr_link", "specialObjectSetOamVariables@data" })
            bindings.Addresses.TryAdd(key, (int)symbols[key]!);
        foreach (string key in new[] { "spr_maple", "spr_dungeon_sprites", "interaction16Animations", "interaction16OamDataPointers",
            "interactione6Animations", "interactione6OamDataPointers", "linkItemAnimationTable", "itemAttributes",
            "itemData", "uncmpGfxHeader1b", "spr_swords", "itemCode0c@state0", "itemCode18@state1",
            "specialObjectCode_transformedLink@state0", "getTransformedLinkID@ringToID", "linkState11@substate1",
            "spr_link_baby", "spr_subrosian", "spr_link_retro", "spr_octorok_leever_tektite_zora", "spr_moblin",
            "spr_ballandchain_likelike", "interaction71Animations", "interaction71OamDataPointers",
            "interactionCode0c@state0", "interactionCode0c@state1", "interactionCode0c@interac0A", "interactionCode0c@interac00",
            "interactionCode0c@soundAndPriorityTable", "interactionCode0f@interac0f_state0", "interactionCode91@subid00@state0",
            "interactionCode91@subid00@state1", "interactionCodea0@state0", "interactionCodea0@xOffsets",
            "interactionCodee0@state0", "interactionCodee0@state1", "interactionCodee0@state2", "interactionCodee0@state3",
            "partCode12@state0", "partCode12@state1", "partCode18@state0", "partCode1a@subid0@state0",
            "partCode1c@state0", "partCode20@state0", "partCode31@state0", "partCode45@initialTimeToAppear",
            "volcanoRock_setCollisionSize@data", "table_7acb",
            "interactiondc_subid05@state0", "interactiondc_subid13", "interactionCodeb2@script", "interactionCodeb2@state1",
            "volcanoRock_common_substate4", "part27Animations", "partCode27@table_55e2", "partCode27@table_5603",
            "partCode27@func_55a6", "makuConfetti_subid0@spawnDelayValues", "makuConfetti_subid0@initialPositionsAndAccelerations",
            "makuConfetti_subid0@state0", "makuConfetti_subid0@state2", "makuConfetti_subid0@yOffset",
            "shadowAnimation", "greenGrassAnimationFrame0", "greenGrassAnimationFrame1", "puddleAnimationFrame0",
            "puddleAnimationFrame1", "puddleAnimationFrame2", "puddleAnimationFrame3", "linkApplyTileTypes@tileType_puddle",
            "partCode15@func_4e6e", "partCode15@oamData", "partCode15@itemDropTreasureTable",
            "maple_linkItemDropDistribution", "mapleItemValues", "mapleSpawnItemDrops@itemBitmasks",
            "maple_itemDropDistributionTable@rareItems", "maple_itemDropDistributionTable@standardItems",
            "part14Animations", "part14OamDataPointers", "part13Animations", "part13OamDataPointers",
            "part53Animations", "part53OamDataPointers",
            "partCode13", "partCode13@state0", "partCode13@state2", "partCode13@state3", "objectMakeTileSolid",
            "partCode13@owlStatueSparkleOffset", "interactionCode79@collisionRadii", "interactionCode79@state0",
            "interactionCodee2@lowPositionValues",
            "octorok_state_uninitialized", "octorok_state_uninitialized@counter1Ranges", "stalfos_state_uninitialized",
            "crow_speeds", "enemyCode33", "facade_attack_table",
            "interactionCodeb4@bookPathLists", "interactionCodeb4@podiumPositions", "interactionCodeb4@textTable",
            "shopItemGetTilesForRupeeDisplay@itemPricePositions", "shopItemPrices", "shopItemTreasureToGive",
            "shopItemReplacementTable", "shopItemTextTable", "shopkeeperGetItemPrice",
            "getRupeeValue@rupeeValues", "interactionCode3b@initSubid07", "interactionCode3c@initSubid0b",
            "interactionCode2a@state0", "interactionCode9a@initSubid09", "interactionCodec8@state0",
            "interactionCodec8@state1", "interactionCodec8@state2", "interactionCodec8@state4",
            "partCode44@beenHit", "objectCreateSparkle", "partActiveCollisions",
            "tingleScript", "tingleScript@willBeFriend", "tingleScript@giveSatchelUpgrade",
            "tingleScript@postgame", "tingleScript@validSecret", "shopkeeperScript_purchaseItem",
            "syrupScript_purchaseItem", "syrupScript_spawnShopItems", "zora_subid0E@state0",
            "interactionCode9a@animationsForBridgeBuildCutsceneStart", "partCode44@state0",
            "nayruAndAnimalsInIntro", "impaSubid0@substateE", "runVeranGhostSubid0@substate2",
            "objectData7725", "objectData7705", "objectData7717", "objectData771b",
            "interaction6b_subid05@lightningPositions", "interaction6b_subid05@substate1", "interactionOscillateXRandomly",
            "bear_state1@substate1", "bird_runSubid0@substate1", "bird_updateGravityAndHopWhenHitGround",
            "boyRunSubid00@substate0", "monkeySubid0State1@substate0", "monkeySubid0State1@substate2",
            "rabbitSubid0@substate0", "part27OamDataPointers", "makuTreeDisappearingCutsceneHandler@warpDest",
            "makuTreeDisappearingCutsceneHandler@paletteHeaders", "interactionCode87@simulatedInput", "interactionCode87@subid01",
            "makuTree_subid01Script_body", "interactionCodee6@subid0", "interactionCodee6@state1",
            "interactionCodee6@mountedRaft", "specialObjectCode_raft@state0", "specialObjectCode_raft@checkDismount",
            "specialObjectCode_raft@updateMovement", "specialObjectCode_raft@notDismounting", "specialObjectCode_raft@raftCalculateAdjacentWallsBitset@validTiles",
            "spr_raft",
            "objectData4022", "objectData402f", "roomTileChangesAfterLoad07@rectToDraw",
            "drawCrownDungeonOpeningTiles@tiles0", "drawCrownDungeonOpeningTiles@tiles1", "drawCrownDungeonOpeningTiles@tiles2",
            "gfxHeaderTable", "paletteHeaderTable", "uncmpGfxHeader01",
            "uncmpGfxHeader2b", "uncmpGfxHeader2c", "standardSpritePaletteData",
            "impaNpc_subid00@state0", "interactionCode61@state0", "interactionCode61@substate0",
            "interactionCode61@leverLengths", "interaction6b_subid0d@state0", "interactionCode61@updatePullOffset",
            "interaction6b_subid0aScript@flippers", "goronDancers", "subrosianDancers",
            "goron_targetCarts_setLinkPositionToCartPlatform", "goron_targetCarts_setLinkPositionAfterGame", "goron_bigBang_initLinkPosition", "shootingGallery_initLinkPosition", "shootingGallery_initLinkPositionAfterGame", "shootingGallery_initLinkPositionAfterBiggoronGame", "goronDance_initLinkPosition",
            "targetCartCrystal_loadBehaviour@behaviourTable", "targetCartCrystal_loadPosition@configuration0", "targetCartCrystal_loadPosition@configuration1",
            "targetCartCrystal_loadPosition@configuration2", "table_780f", "table_789d",
            "table_790b", "table_791b", "table_7962",
            "table_79a2", "goron_bigBang_minigameLayout1_topHalf", "goron_bigBang_minigameLayout1_bottomHalf",
            "goron_bigBang_minigameLayout2_topHalf", "goron_bigBang_minigameLayout2_bottomHalf", "goron_bigBang_normalRoomLayout",
            "shootingGallery_targetPositions_goron", "shootingGallery_targetTiles_goron", "shootingGallery_targetPositions_biggoron",
            "shootingGallery_targetTiles_biggoron", "goronDance_sequenceData@platinum", "goronDance_sequenceData@gold",
            "goronDance_sequenceData@silver", "goronDance_sequenceData@bronze", "goron_showTextForClairvoyantGoron@treasures",
            "goron_determineTextForGenericNpc@subid0c", "goron_determineTextForGenericNpc@subid0d", "goron_determineTextForGenericNpc@subid0e",
            "fallingRock_chooseRandomPosition@positionList1", "goron_createExplosionIndex@positions", "goron_countdownToNextExplosionGroup@explosionIndices",
            "goron_countdownToNextExplosionGroup@counters", "goron_clearRockBarrier@clearedTiles", "goron_showTextForSubid05@text",
            "part49Animations", "part49OamDataPointers",
            "patch_subid03@spawnBeetle", "targetCartCrystals@crystals", "group5Mapf5BeforeEventObjectData",
            "floormaster_state1", "pincer_state1", "ironMask_state_switchHook@substate0",
            "horizontalCreditsText_65b1", "horizontalCreditsText_scriptTable", "interactionCodeaf",
            "interactionCodeaf@data_66bc", "data_4556", "enemyCodeTable",
            "rickyStateASubstate5",
            "vineSprout_state0", "vineSprout_state1", "vineSprout_linkJumpingDownCliff",
            "vineSprout_destroy", "rickyStateASubstate2", "rickyStateASubstate3",
            "rickyStateASubstate4", "rickyStateASubstate7", "rickyStateASubstate7@leftScreen",
            "interactionCode57@createDirtChips", "fallingRock_subid06@state0", "fallingRock_subid05@state0",
            "func_6bca", "vire_subid0@state0", "vire_setScript",
            "troy_chooseRandomAnimalText", "troySubid1Script@loop", "interactionCode8f@state0",
            "interactionCode8f@state2", "interactionCode8c@state0", "tokayGiveItemToLink",
            "tokayInitHeldItem", "tokayAtSeedlingPlotScript@plantSeedling", "tokayPlantScentSeedling",
            "interactionCode48@initSubid11", "interactionCode57@subid00", "fallingRock_subid06@angles",
            "fallingRock_updateSpeedAndDeleteWhenLanded", "tokayIslandStolenItems", "interactionCode8c@state2",
            "vineSprout_getDefaultPosition@defaultVinePositions", "vineSprout_checkLinkInSprout", "enemy62Animations",
            "enemy62OamDataPointers", "dog_setTargetPositionIndex@map0", "mamamuDog_randomCounterValues",
            "fallingRock_subid02@angles", "fallingRock_subid02@state0",
            "nextToOverworldKeyhole@roomsWithKeyholesTable", "interactionCode28@bipin0", "interactionCode28@updateSpeed",
            "interactionCode4b_body@initSubid6", "interactionCode4b_body@setStonePaletteAndAnimation", "interaction6b_subid0a",
            "interaction6b_subid0aScript", "interaction6b_subid0aScript@chevalRope", "interaction6b_subid0aScript@bombs",
            "interactionCode3c@initSubid0d", "interactionCode3c@initSubid0d@notStone", "interactionCode3d@initSubid0",
            "boySubid0dScript", "oldLadySubid0Script", "oldLadySubid0Script@notStone",
            "interactiondc_subid07", "interactionCode74", "interactionCode60@m5State1",
            "interactionCode60@m5State2",
            "tokayGame_checkRupees@gfx", "tokayItemGraphics", "interactionCode63@data", "interactionCodea9@state0",
            "interactionCodea9@positions", "forestFairy_discoveredPositions", "tingle_createGlowAroundLink", "impaOctoroks",
            "impaOctorokCode@substate0", "impaOctorokCode@substate1", "impaOctorokCode@countersAndAngles",
            "interactionCode32@animations", "moblinsAttackingMakuSprout",
            "aquamentus_fallingSpeeds", "aquamentus_projectileFireDelayCounters", "aquamentus_chargeProbabilities",
            "aquamentus_collisionBoxSizes", "aquamentus_animations", "aquamentus_horn_updateAnimation@animations",
            "aquamentus_hornXYOffsets", "paletteData4890", "paletteData4898", "paletteData48a0",
            "dodongo_state9@counter1Vals", "dodongo_state9@collisionRadii", "dodongo_checkTileInFront@positionOffsets",
            "dodongo_checkEatBomb@positionOffsets", "dodongo_initiateNextAttack@attackPattern",
            "dodongo_updateAnimationWhileSlimmingDown@counter2Vals", "table_70f3",
            "mothula_updateCounter1ForCirclingRoom@counterVals", "mothula_initializeStateB@var34Vals",
            "mothula_updateZPosAndOamFlagsForStateE@zPositions", "mothula_updateZPosAndOamFlagsForStateE@oamFlags",
            "enemyCode47@seasonsTable_0d_7017", "table_71fc", "enemyCode72@table_4c09", "table_4d0c",
            "applyDamageToLink@damageTypeTable", "applyDamageToEnemyOrPart@damageTypeTable", "applyDamageToLink@soundEffects",
            "interactionCodeb6@gashaTreasures", "interactionCodeb6@lowTextIndices", "interactionb6SubidData",
            "partCode39@state1", "partCode3b@subid0@func_6ebd", "interactionCode82@break" })
            if (symbols[key] is int address) bindings.Addresses.TryAdd(key, address);
        foreach (string id in new[] { "00", "02", "03", "04", "05", "06", "07", "08", "09", "0a", "0b", "0c", "0d", "0e", "13" })
        foreach (string suffix in new[] { "GfxPointers", "AnimationDataPointers", "OamDataPointers" })
        {
            string key = $"specialObject{id}{suffix}";
            if (symbols[key] is int address) bindings.Addresses.TryAdd(key, address);
        }
        var catalog = new VisualCatalog(game, repository, symbols, bindings, rom);
        catalog.Bind();
        BindNpcVisuals(game, symbols, bindings, rom, catalog);
        BindEnemyHandlers(game, repository, bindings);
        foreach (string key in new[] { "linkOnHorseCloseupSprites_2", "introTempleSprites", "linkOnHorseFacingCameraSprite",
            "linkOnHorseCloseupSprites_1", "seasonsOamData_03_7397", "oamData_7249", "oamData_714c", "oamData_718d",
            "oamData_71ce", "oamData_71f7", "oamData_7220", "oamData_4e37", "oamData_4d05", "oamData_4d9e",
            "oamData_4fec", "oamData_4f73", "oamData_4ed8", "oamData_4f21", "oamData_4f56" })
            if (symbols[key] is int address) bindings.Addresses.TryAdd(key, address);
        foreach (string id in new[] { "75", "4a", "73", "d2", "d3", "84", "de", "e2", "7e", "79", "e3",
            "36", "37", "5d", "39", "4c", "3e", "bb", "5e", "31", "3a", "44", "3b", "9f", "a0", "87",
            "66", "8b", "4e",
            "ae",
            "54", "64", "08", "8f", "8c", "57", "b8", "92",
            "18", "28", "4b", "3c", "3d", "60",
            "e1", "9e", "63", "a9", "81", "80", "32", "88", "96", "49", "6b", "61" })
        foreach (string suffix in new[] { "Animations", "OamDataPointers" })
        {
            string key = $"interaction{id}{suffix}";
            if (symbols[key] is int address) bindings.Addresses.TryAdd(key, address);
        }
    }
}
