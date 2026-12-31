
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedGashaHarvestRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            var root = new FrontendValidationRoot();
            AddChild(root);
            try
            {
                EnterGameplayCheckpoint(root, game, false);
                var session = root._gameplaySession!;
                var rooms = session.Rooms;
                var player = root._scene.Player;
                var inventory = session.Inventory;
                var memory = rooms.RuntimeState;
                var save = rooms.SaveData;
                var entities = session.Entities;
                var app = new ApplicationValidationFixture(root);
                var database = GashaSpotDatabase.For(rooms.AssetRoot);
                var spot = database.GetSpot(game == OracleGame.Ages ? 3 : 15);
                // the graveyard children take control on the first visit to Ages $0:7b.
                if (game == OracleGame.Ages) save.SetRoomFlag(0, spot.Room, OracleSaveData.RoomFlag40);
                void Enter()
                {
                    if (game == OracleGame.Ages) root.LoadDebugRoom(spot.Group, spot.Room);
                    else root._seasonsGameplay!.LoadRoom(spot.Room, 0, group: spot.Group);
                    player.WarpTo(spot.Position + new Vector2(0, 19));
                    player.Face(Vector2I.Up);
                    app.Step(1, Vector2.Zero);
                }

                inventory.SetScriptedActiveRing((int)RingId.Discovery);
                var sounds = new List<int>();
                entities.SoundRequested += sounds.Add;
                Enter();
                FailIf(sounds.Count(id => id == SoundId.SndCompass) != 1 ||
                    rooms.CurrentRoom.GetMetatile(spot.Position) != database.SoftSoilTile,
                    $"{game} INTERAC $b6:${spot.SubId:x2}: expected exposed soil and one Discovery Ring cue.");
                inventory.GiveTreasure(TreasureId.GashaSeed, 1);
                var soil = entities.Entities<GashaSpotInteraction>().Single();
                var soilSlot = entities.InteractionSlots.RequireIndex(
                    entities.EntityAdapters<GashaSpotRoomEntity>().Single());
                int soilAddress = 0xd040 + soilSlot * 0x100;
                var soilRom = new DialogueRom(save);
                soilRom[memory.FieldAddress("wLinkObjectIndex")] = 0xd0;
                soilRom[memory.FieldAddress("wActiveGroup")] = (byte)spot.Group;
                soilRom[memory.FieldAddress("wActiveRoom")] = (byte)spot.Room;
                soilRom[0xd008] = (byte)ObjectDirection.Up;
                soilRom[0xd00b] = (byte)(spot.Y + 19);
                soilRom[0xd00d] = (byte)spot.X;
                soilRom[0xcf00 + rooms.CurrentRoom.GetPackedPosition(spot.Position)] = (byte)database.SoftSoilTile;
                soilRom.AddNpc(soilSlot, InteractionId.GashaSpot, spot.SubId, spot.X, spot.Y);
                soilRom.InitializeNpcInteractions();
                FailIf(soilRom[soilAddress + 4] != 1 || soil.State != InteractionState.WaitingForPlant ||
                    soilRom[soilAddress + 0x26] != 10 || soilRom[soilAddress + 0x27] != 10,
                    $"{game} native soil initialization or A-button radii differ.");
                FailIf(!session.Interactions.TryInteract(player) || root._scene.Dialogue.ChoiceActive,
                    $"{game} Gasha soil did not queue the native A-button request.");
                app.Step(1, Vector2.Zero);
                int? opened = soilRom.AdvanceTalkInteractions(1, talk: true);
                FailIf(!root._scene.Dialogue.ChoiceActive ||
                    root._scene.Dialogue.SourceTextId != opened || opened != 0x3500 ||
                    (int)soil.State != soilRom[soilAddress + 4],
                    $"{game} Gasha soil did not open native TX_3500 on its interaction slot visit.");
                root._scene.Dialogue.SubmitChoiceForValidation(0);
                app.Step(1, Vector2.Zero);
                FailIf(inventory.GashaSeeds != 0 || !save.IsGashaSpotPlanted(spot.SubId) ||
                    !OracleSaveData.TryDeserialize(save.Serialize(), game, out var saved) ||
                    !saved!.IsGashaSpotPlanted(spot.SubId) || saved.GetGashaSpotKillCounter(spot.SubId) != 0,
                    $"{game} Gasha planting did not survive the native file round trip.");
                inventory.SetScriptedActiveRing((int)RingId.Gasha);
                for (int kills = 1; kills <= 20; kills++)
                {
                    inventory.RecordEnemyKill();
                    if (kills is not (9 or 10 or 19 or 20)) continue;
                    Enter();
                    FailIf(save.GetGashaSpotKillCounter(spot.SubId) != 2 * kills ||
                        rooms.CurrentRoom.GetMetatile(spot.Position) !=
                            (kills < 10 ? database.PlantedSoilTile : database.TreeTopLeftTile + 16) ||
                        entities.Entities<GashaSpotInteraction>().Count != (kills == 20 ? 1 : 0),
                        $"{game} Gasha Ring kill {kills}: sprout, mature tree or collectible nut differs.");
                }
                var nut = entities.Entities<GashaSpotInteraction>().Single();
                byte nutHeader = InteractionGraphicsHeaders.For(rooms.AssetRoot).Get(InteractionId.GashaSpot, 0x0a);
                _ = entities.ObjectGraphics.ResidentTileBase(nutHeader);
                inventory.GiveTreasure(TreasureId.Sword, 1);
                inventory.EquipA(TreasureId.Sword);
                inventory.EquipB(0);
                player.WarpTo(nut.Position + new Vector2(0, 22));
                player.Face(Vector2I.Up);
                app.Step(1, Vector2.Zero);
                app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                for (int i = 0; i < 50 && !root._scene.Dialogue.IsOpen; i++) app.Step(1, Vector2.Zero);
                FailIf(!root._scene.Dialogue.IsOpen || nut.State != InteractionState.AwaitingNutText,
                    $"{game} Gasha nut {nut.State} at {nut.Position}, Link {player.Position} vulnerable {player.NativePuzzleResetVulnerable}, " +
                    $"part {entities.EntityAdapters<GashaTreePart>().SingleOrDefault()?.State} did not open TX_3501 after catch.");

                var rng = entities.Random.CaptureState();
                var native = new BraceletRom(rooms.CurrentRoom, player.Position, 0, inventory.ActiveRing, game: game);
                native.LoadSave(save);
                native[0xff94] = rng.Rng1;
                native[0xff95] = rng.Rng2;
                native[0xd140] = 1;
                native[0xd141] = 0xb6;
                native[0xd143] = (byte)spot.SubId;
                native[0xd144] = 5;
                int nutSlot = entities.InteractionSlots.RequireIndex(
                    entities.EntityAdapters<GashaSpotRoomEntity>().Single());
                int nutAddress = 0xd040 + nutSlot * 0x100;
                foreach (int offset in new[] { 0x0a, 0x0c, 0x0e })
                    native[0xd140 + offset] = memory.ReadWramByte(nutAddress + offset);
                native.AdvanceInteractions(entities.FrameCounter);
                // A later physical slot must see the state5 writes in the
                // same pass (not after all interactions in a controller tail).
                int observedState = -1, observedForceState = -1;
                long observedRngCalls = -1;
                var observer = new NativeCategoryProbe(NativeObjectPool.Interaction, () =>
                {
                    observedState = (int)nut.State;
                    observedForceState = memory.ReadField("wLinkForceState");
                    observedRngCalls = entities.Random.Calls - rng.Calls;
                });
                int laterSlot = Enumerable.Range(nutSlot + 1, 16 - nutSlot - 1)
                    .First(index => entities.InteractionSlots.At(index) is null);
                entities.InteractionSlots.Bind(observer, laterSlot);
                entities.AddEntity(observer);
                root._scene.Dialogue.Close();
                app.Step(1, Vector2.Zero);
                FailIf(observedState != native[0xd144] || observedForceState != 4 ||
                    observedRngCalls != native.RandomCalls,
                    $"{game} later interaction did not observe Gasha state5's native reward and RNG writes in its pass.");
                FailIf(!save.HasHarvestedFirstGashaNut || native[0xd142] != 4 ||
                    inventory.UnappraisedRingAt(0) != native.ReadNativeByte(memory.FieldAddress("wUnappraisedRings")) ||
                    entities.Random.Calls - rng.Calls != native.RandomCalls || native.RandomCalls != 1,
                    $"{game} first harvest must use exactly one random draw and grant the same tier 3 ring as the ROM.");
                for (int offset = 0x0a; offset <= 0x0f; offset++)
                    FailIf(native[0xd140 + offset] != memory.ReadWramByte(nutAddress + offset),
                        $"{game} Gasha held item coordinate byte {offset:x2} differs from ROM.");
                byte rewardHeader = InteractionGraphicsHeaders.For(rooms.AssetRoot).Get(InteractionId.GashaSpot, 4);
                _ = entities.ObjectGraphics.ResidentTileBase(rewardHeader);
                FailIf(memory.ReadField("wLinkForceState") != 4 || player.IsHoldingItemTwoHands,
                    $"{game} Gasha state5 must queue Link state04 without cancelling item parents.");
                app.Step(1, Vector2.Zero);
                FailIf(player.NativeNormalStateForInteraction || player.IsHoldingItemTwoHands,
                    $"{game} Link must consume state04 before initializing its pose.");
                app.Step(1, Vector2.Zero);
                FailIf(!player.IsHoldingItemTwoHands,
                    $"{game} state04 must initialize the two-handed reward pose while text is active.");
                root._scene.Dialogue.Close();
                app.Step(1, Vector2.Zero);
                FailIf(observedState != (int)InteractionState.Disappearing ||
                    nut.State != InteractionState.Disappearing || !player.IsHoldingItemTwoHands,
                    $"{game} state6 starts disappearance immediately and retains state04 until objects are enabled.");
                app.Step(99, Vector2.Zero);
                int tile = rooms.CurrentRoom.GetMetatile(spot.TreeTopLeft);
                FailIf(save.IsGashaSpotPlanted(spot.SubId) || rooms.CurrentRoom.IsSolid(spot.TreeTopLeft) ||
                    entities.EntityAdapters<GashaTreePart>().Any() || memory.ReadField("wDisabledObjects") != 0 ||
                    memory.ReadField("wMenuDisabled") != 0 ||
                    tile != (game == OracleGame.Ages ? spot.ReplacementTile : database.TreeTopLeftTile),
                    $"{game} completed Gasha harvest left incorrect soil, collision or planted flag.");
                Enter();
                FailIf(rooms.CurrentRoom.GetMetatile(spot.Position) != database.SoftSoilTile,
                    $"{game} harvested Gasha soil did not return on room reload.");
            }
            finally { root.Free(); }
        }
    }

    [Godot.IgnoreMember]
    private void ValidateGashaSpots()
    {
        var database = new GashaSpotDatabase(AgesGameContent.AssetRoot);
        int[] expectedRanks =
            [1,2,2,1,4,1,1,0,3,2,2,1,4,3,1,0];
        FailIf(
            database.Count != 16 || Enumerable.Range(0, 16).Any(index =>
            database.GetSpot(index).SubId != index ||
            database.GetSpot(index).Rank != expectedRanks[index]),
            "The 16 imported Ages Gasha placements/ranks are incomplete or reordered.");
        for (int rank = 0; rank < 5; rank++)
        for (int maturityClass = 0; maturityClass < 5; maturityClass++)
        for (int random = 0; random < 256; random++)
        {
            int reward = database.SelectRewardType(rank, maturityClass, (byte)random);
            FailIf(reward is < 0 or >= 10, "A Gasha distribution left the reward table.");
        }
        FailIf(
            database.MaturityClass(0) != 4 || database.MaturityClass(39) != 4 ||
            database.MaturityClass(40) != 3 || database.MaturityClass(119) != 3 ||
            database.MaturityClass(120) != 2 || database.MaturityClass(199) != 2 ||
            database.MaturityClass(200) != 1 || database.MaturityClass(299) != 1 ||
            database.MaturityClass(300) != 0 || database.MaturityClass(0xffff) != 0,
            "Gasha maturity class boundaries changed.");

        OracleSaveData save = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        var treasures = new TreasureDatabase(AgesGameContent.AssetRoot);
        var inventory = new InventoryState(treasures, save, () => -1);
        long tick = 0;
        // This isolated fixture has no story-script owner. Use the exposed
        // grass spot in past room $55; the complete session test covers $7b.
        SpotRecord spot = database.GetSpot(12);
        var rooms = AgesRoomContent.CreateSession(spot.Group, spot.Room, () => tick, () => { }, save);
        if (save.GashaMaturity != 5 ||
            rooms.CurrentRoom.GetMetatile(spot.Position) != database.SoftSoilTile)
        {
            var soilPositions = new List<string>();
            for (int y = 0; y < rooms.CurrentRoom.HeightInTiles; y++)
            for (int x = 0; x < rooms.CurrentRoom.WidthInTiles; x++)
            {
                Vector2 point = new(x * 16 + 8, y * 16 + 8);
                if (rooms.CurrentRoom.GetMetatile(point) == database.SoftSoilTile)
                    soilPositions.Add($"${(y << 4 | x):x2}");
            }
            throw new InvalidOperationException(
                $"Entering a Gasha room did not add five maturity or retain its soft soil " +
                $"(maturity={save.GashaMaturity}, tile=${rooms.CurrentRoom.GetMetatile(spot.Position):x2}, " +
                $"soil={string.Join(',', soilPositions)}). ");
        }

        inventory.GiveTreasure(treasures.GetObject("TREASURE_OBJECT_RING_BOX_00"));
        inventory.GrantAppraisedRingForDebug((int)RingId.Discovery);
        FailIf(
            !inventory.SetRingBoxSlotFromList(0, (int)RingId.Discovery) ||
            !inventory.EquipRingAt(0),
            "Could not equip the Discovery Ring for Gasha validation.");
        var sounds = new List<int>();
        int roomRedraws = 0;
        var plantingRoot = new Node { Name = "GashaPlantingValidation" };
        var plantingWorld = new Node { Name = "World" };
        var plantingInterface = new Node { Name = "Interface" };
        var plantingView = new RoomView { Name = "RoomView" };
        var plantingDialogue = new DialogueBox { AssetRoot = AgesGameContent.AssetRoot, Name = "Dialogue" };
        plantingRoot.AddChild(plantingWorld);
        plantingRoot.AddChild(plantingInterface);
        plantingRoot.AddChild(plantingView);
        plantingRoot.AddChild(plantingDialogue);
        AddChild(plantingRoot);
        using var plantingFixture = RoomEntityValidationFixture.ForRoot(
            plantingWorld, new()
            {
                SaveData = save,
                Inventory = inventory,
                AnimationTick = () => tick
            });
        RoomEntityManager plantingManager = plantingFixture.Manager;
        plantingManager.SoundRequested += sounds.Add;
        plantingManager.RoomTileChanged += () => roomRedraws++;
        var plantingInteractions = AgesInteractionValidation.Create(
            rooms, plantingManager, _player, new SignDatabase(AgesGameContent.AssetRoot), new ChestDatabase(AgesGameContent.AssetRoot),
            treasures, plantingDialogue, plantingWorld, plantingView,
            static position => position, () => tick, inventory,
            plantingInterface, sounds.Add);
        plantingManager.LoadRoom(spot.Group, rooms.CurrentRoom);
        _player.WarpTo(spot.Position + new Vector2(0, 19), recordSafe: false);
        _player.Face(Vector2I.Down);
        void VisitPlantingSlot() => plantingManager.AdvanceEntityFrames(FixedUpdateClock.UpdateDelta, _player);
        VisitPlantingSlot();
        FailIf(plantingInteractions.TryInteract(_player), "Gasha accepted A facing away from the soil.");
        _player.Face(Vector2I.Up);
        FailIf(!plantingInteractions.TryInteract(_player) || plantingDialogue.IsOpen,
            "Gasha did not defer the registered A-button request.");
        VisitPlantingSlot();
        FailIf(
            sounds.Count(sound => sound == SoundId.SndCompass) != 1 ||
            DialogueBox.PlainText(plantingDialogue.CurrentMessage) !=
                DialogueBox.PlainText(database.Text(0x3509)),
            "Discovery detection or the no-Gasha-Seeds interaction failed.");
        plantingDialogue.Close();
        plantingInteractions.Update(1.0 / 60.0, _player);

        inventory.GiveTreasure(treasures.GetObject("TREASURE_OBJECT_GASHA_SEED_00"));
        FailIf(!plantingInteractions.TryInteract(_player), "Gasha did not accept A after the no-seeds text.");
        VisitPlantingSlot();
        FailIf(
            !plantingDialogue.ChoiceActive ||
            DialogueBox.PlainText(plantingDialogue.CurrentMessage) !=
                DialogueBox.PlainText(database.Text(0x3500)),
            "Gasha planting did not open its Yes/No prompt.");
        plantingDialogue.SubmitChoiceForValidation(1);
        VisitPlantingSlot();
        plantingInteractions.Update(1.0 / 60.0, _player);
        FailIf(
            inventory.GashaSeeds != 1 || save.IsGashaSpotPlanted(spot.SubId),
            "No planted a Gasha Seed or consumed its BCD count.");

        FailIf(
            !plantingInteractions.TryInteract(_player),
            "A declined Gasha spot did not become interactive again.");
        VisitPlantingSlot();
        plantingDialogue.SubmitChoiceForValidation(0);
        VisitPlantingSlot();
        plantingInteractions.Update(1.0 / 60.0, _player);
        FailIf(
            inventory.GashaSeeds != 0 ||
            !save.IsGashaSpotPlanted(spot.SubId) ||
            save.GetGashaSpotKillCounter(spot.SubId) != 0 ||
            rooms.CurrentRoom.GetMetatile(spot.Position) != database.PlantedSoilTile ||
            sounds.Count(sound => sound == SoundId.SndGetSeed) != 1 ||
            roomRedraws != 1,
            "Discovery detection or the Gasha plant/consume/persist transition failed.");
        plantingManager.Clear();
        RemoveChild(plantingRoot);
        plantingRoot.QueueFree();

        save.SetGashaSpotKillCounter(spot.SubId, 19);
        OracleRoomData sproutRoom = rooms.GetRoom(spot.Group, spot.Room);
        FailIf(
            sproutRoom.GetMetatile(spot.Position) != database.PlantedSoilTile ||
            sproutRoom.IsSolid(spot.Position),
            "A 19-kill Gasha seed did not remain a walkable sprout.");
        ulong sproutChecksum = sproutRoom.GetAnimationChecksum(tick);
        save.SetGashaSpotKillCounter(spot.SubId, 20);
        OracleRoomData treeRoom = rooms.GetRoom(spot.Group, spot.Room);
        FailIf(
            treeRoom.GetMetatile(spot.TreeTopLeft) != database.TreeTopLeftTile ||
            !treeRoom.IsSolid(spot.TreeTopLeft) ||
            treeRoom.GetAnimationChecksum(tick) == sproutChecksum,
            $"A 20-kill Gasha sprout did not become the imported solid 2x2 tree " +
            $"(top-left=${treeRoom.GetMetatile(spot.TreeTopLeft):x2}, " +
            $"spot=${treeRoom.GetMetatile(spot.Position):x2}, " +
            $"solid={treeRoom.IsSolid(spot.TreeTopLeft)}, " +
            $"tree-checksum={treeRoom.GetAnimationChecksum(tick)}, " +
            $"sprout-checksum={sproutChecksum}). ");

        save.SetGashaSpotKillCounter(spot.SubId, 40);
        OracleRoomData nutRoom = rooms.GetRoom(spot.Group, spot.Room);
        var transitionRoot = new Node
        {
            Name = "GashaTransitionValidation"
        };
        AddChild(transitionRoot);
        using (var transitionFixture = RoomEntityValidationFixture.ForRoot(
            transitionRoot, new()
            {
                SaveData = save,
                Inventory = inventory,
                AnimationTick = () => tick
            }))
        {
            RoomEntityManager transitionManager = transitionFixture.Manager;
            transitionManager.LoadRoom(
                spot.Group, rooms.GetRoom(spot.Group, spot.Room - 1));
            transitionManager.BeginScreenTransition(
                spot.Group,
                nutRoom,
                Vector2.Right * nutRoom.Width);
            GashaSpotInteraction incomingNut =
                transitionManager.Entities<GashaSpotInteraction>().Single();
            FailIf(!transitionManager.InteractionSlots.OccupiedSlots().Any(slot => slot.Entity.PresentationNode == incomingNut),
                "Incoming INTERAC $b6 must hold a physical interaction slot during scrolling.");
            Vector2 incomingNutPosition = spot.Position + new Vector2(8, -8);
            for (int frame = 0; frame < 8; frame++)
                transitionManager.AdvanceEntityFrames(1.0 / 60.0, _player);
            FailIf(
                !incomingNut.Visible ||
                incomingNut.State != InteractionState.NutReady ||
                incomingNut.Position != incomingNutPosition,
                "A mature incoming Gasha nut did not resolve visible state 0 " +
                "while remaining frozen throughout room scrolling.");
            transitionManager.FinishScreenTransition();
            transitionManager.Clear();
        }
        RemoveChild(transitionRoot);
        transitionRoot.QueueFree();

        bool nutCaught = false;
        using var harvestFixture = RoomEntityValidationFixture.Attach(this, "GashaFlightValidation", new()
        {
            SaveData = save, Inventory = inventory, AnimationTick = () => tick
        });
        var harvest = new GashaSpotInteraction();
        harvest.Initialize(
            harvestFixture.Manager, database, spot, nutRoom, save, inventory,
            (_, _) => throw new InvalidOperationException("A mature Gasha tree requested planting."),
            (_, _) => nutCaught = true,
            sounds.Add, () => roomRedraws++, () => tick);
        var harvestAdapter = new GashaSpotRoomEntity(harvest);
        harvestFixture.Manager.AddEntity(harvestAdapter);
        harvestFixture.Manager.AdvanceEntityFrames(2.0 / 60, _player);
        _player.WarpTo(harvest.Position + new Vector2(0, 11), recordSafe: false);
        Rect2 slash = new(harvest.Position - new Vector2(5, 5), new Vector2(10, 10));
        var tree = harvestFixture.Manager.EntityAdapters<GashaTreePart>().Single();
        FailIf(!tree.ApplySwordHit(slash, _player.Position, 1, EnemyKnockbackStrength.Normal, []) ||
            harvest.State != InteractionState.NutReady, "PART $17:$01 must defer contact until its next update.");
        harvestFixture.Manager.AdvanceEntityFrames(1.0 / 60, _player);
        FailIf(
            harvest.State != InteractionState.NutAirborne ||
            !harvest.RestrictsPlayer || !harvestAdapter.DisablesMenus,
            "The 40-kill Gasha nut was not slashable or did not disable Link/menus.");
        _player.WarpTo(harvest.Position + new Vector2(0, 30), recordSafe: false);
        harvestFixture.Manager.AdvanceEntityFrames(1.0 / 60, _player);
        AssertMovementPublication(harvestFixture.Manager.RuntimeState, 256, 0, "INTERAC $b6 nut flight");
        FailIf(nutCaught || harvest.State != InteractionState.NutAirborne,
            "Declared no-catch Gasha flight did not remain airborne.");
        _player.WarpTo(harvest.Position + new Vector2(0, 11), recordSafe: false);
        harvestFixture.Manager.AdvanceEntityFrames(1.0 / 60, _player);
        FailIf(
            !nutCaught || harvest.State !=
            InteractionState.AwaitingNutText,
            "The launched Gasha nut did not collide with Link.");

        int firstRandomCalls = 0;
        Result first = GashaRewardResolver.Give(
            database, spot, save, inventory,
            () => { firstRandomCalls++; return 0; });
        FailIf(
            first.RewardType != 4 || first.Parameter != (int)RingId.Cursed ||
            firstRandomCalls != 1 || !save.HasHarvestedFirstGashaNut ||
            save.GashaMaturity != 5 || inventory.UnappraisedRingCount != 1,
            "The first Gasha nut did not force a class-1 ring with one tier RNG call and no maturity debit.");
        harvest.BeginReward(first.RewardType, first.Reward, _player);
        FailIf(
            _player.IsHoldingItemTwoHands ||
            _runtimeState.ReadField("wLinkForceState") != 4 ||
            harvest.State != InteractionState.RewardHeld ||
            sounds.Count(sound => sound == SoundId.SndGetItem) != 1,
            "Gasha reward did not queue Link's native two-hand state.");
        _player.CancelGetItemState(); // isolated object fixture does not run Link's state04 dispatch
        harvest.BeginDisappearance();
        FailIf(
            sounds.Count(sound => sound == SoundId.SndFairyCutscene) != 1,
            "Gasha tree disappearance did not play its cue.");
        var disappearanceChecksums = new HashSet<ulong>
        {
            nutRoom.GetAnimationChecksum(tick)
        };
        for (int frame = 0; frame < 79; frame++)
        {
            tick++;
            harvest.UpdateFrame(_player);
            int expectedPhase = frame < 6 ? 0 : 1 + (frame - 6) / 8;
            FailIf(
                harvest.DisappearancePhase != expectedPhase,
                $"Gasha disappearance reached phase {harvest.DisappearancePhase} " +
                $"instead of {expectedPhase} on update {frame + 1}.");
            if (expectedPhase <= database.DisappearancePhases)
                disappearanceChecksums.Add(nutRoom.GetAnimationChecksum(tick));
        }
        FailIf(
            !harvest.Finished || save.IsGashaSpotPlanted(spot.SubId) ||
            nutRoom.GetMetatile(spot.TreeTopLeft) != spot.ReplacementTile ||
            nutRoom.GetMetatile(spot.TreeTopLeft + new Vector2(16, 16)) !=
                spot.ReplacementTile || disappearanceChecksums.Count < 7,
            "The nine Gasha shrink frames did not end on the spot-specific 2x2 replacement.");
        harvest.Free();

        OracleRoomData reusableRoom = rooms.Load(spot.Group, spot.Room);
        FailIf(
            reusableRoom.GetMetatile(spot.Position) != database.SoftSoilTile ||
            save.IsGashaSpotPlanted(spot.SubId),
            "A harvested Gasha spot did not restore reusable soft soil on re-entry.");

        OracleSaveData rewardSave = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        var rewardInventory = new InventoryState(treasures, rewardSave, () => -1);
        rewardSave.SetGashaHarvestFlag(0);
        rewardSave.AddGashaMaturity(136);
        rewardSave.SetGashaHarvestFlag(1);
        int repeatedCalls = 0;
        Result repeatedHeart = GashaRewardResolver.Give(
            database, database.GetSpot(7), rewardSave, rewardInventory,
            () => { repeatedCalls++; return 0; });
        FailIf(
            repeatedHeart.RewardType != 1 ||
            repeatedHeart.Parameter != (int)RingId.Experts || repeatedCalls != 2 ||
            rewardSave.GashaMaturity != 0,
            "A repeated Gasha Heart Piece did not become a tier-0 ring with two RNG calls and clamped maturity.");

        rewardInventory.GiveTreasure(TreasureId.Potion, 1);
        rewardInventory.ApplyDamage(4);
        int potionCalls = 0;
        Result potion = GashaRewardResolver.Give(
            database, database.GetSpot(7), rewardSave, rewardInventory,
            () => { potionCalls++; return 64; });
        FailIf(
            potion.RewardType != 6 || potionCalls != 1 ||
            rewardInventory.HealthQuarters != rewardInventory.MaxHealthQuarters,
            "An already-owned Gasha potion did not refill health without changing RNG use.");

        OracleSaveData maturitySave = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        var maturityInventory = new InventoryState(treasures, maturitySave, () => -1);
        maturityInventory.GiveTreasure(TreasureId.Essence, 1);
        maturityInventory.GiveTreasure(TreasureId.HeartPiece, 1);
        maturityInventory.GiveTreasure(TreasureId.TradeItem, 1);
        maturityInventory.GiveTreasure(TreasureId.HeartRefill, 0x18);
        FailIf(
            maturitySave.GashaMaturity != 150 + 36 + 100 + 0x18,
            "Essence, Heart Piece, trade-item, and heart-refill maturity sources diverged from giveTreasure.");

        SpotRecord mapSpot = database.GetSpot(0);
        bool mapSpotWasPlanted = _saveData.IsGashaSpotPlanted(mapSpot.SubId);
        _saveData.SetGashaSpotPlanted(mapSpot.SubId, false);
        int hiddenPopup = _mapScreen.ResolvePopupTypeForValidation(
            9, mapSpot.Group, mapSpot.Room);
        _saveData.SetGashaSpotPlanted(mapSpot.SubId, true);
        int plantedPopup = _mapScreen.ResolvePopupTypeForValidation(
            9, mapSpot.Group, mapSpot.Room);
        _saveData.SetGashaSpotPlanted(mapSpot.SubId, mapSpotWasPlanted);
        FailIf(hiddenPopup != 0 || plantedPopup != 9, "Gasha map popup did not follow the planted bit.");

        GD.Print("Validated all 16 Gasha spots, Discovery Ring cue, no-seed/Yes/No dialogue, " +
            "BCD planting, 20/40-kill growth, slash/launch/catch and menu lock, first and repeated " +
            "reward RNG, potion/Heart Piece exceptions, maturity sources/debit, two-hand " +
            "presentation, nine timed shrink frames, ground-sheet rendering, reusable re-entry, " +
            "and map popup state.");
    }
}
