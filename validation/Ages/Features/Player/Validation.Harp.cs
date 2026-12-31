
namespace Oracles;

public sealed partial class ValidationRoot
{
    private const double HarpFrame = 1.0 / 60.0;

    [Godot.IgnoreMember]
    private void ValidateHarp()
    {
        byte[] originalSave = new byte[OracleSaveData.FileSize];
        _saveData.ReadWramBytes(AgesWramAddress.wFileStart, originalSave);
        OracleRandomValidationSnapshot originalRandom =
            CaptureOracleRandomForValidation();
        ValidateHarpInventorySubmenu();

        HarpItemRecord record = _harp.Database.Record;
        FailIf(
            record is not
            {
                Item: TreasureId.Harp,
                HarpTreasure: TreasureId.Harp,
                EchoesTreasure: TreasureId.TuneOfEchoes,
                CurrentsTreasure: TreasureId.TuneOfCurrents,
                AgesTreasure: TreasureId.TuneOfAges,
                SongFrames: 260,
                EmptySongFrames: 260,
                NoteInterval: 32,
                ProhibitedTilesetMask: 0x7e,
                PastMask: 0x80,
                PortalRoomFlag: OracleSaveData.RoomFlagPortalSpotDiscovered,
                EchoesSound: SoundId.SndTuneOfEchoes,
                CurrentsSound: SoundId.SndTuneOfCurrents,
                AgesSound: SoundId.SndTuneOfAges
            } ||
            _harp.Database.LinkFrames.Length != 17 ||
            !_harp.Database.LinkAnimationParameters.SequenceEqual(
                [0, 0, 0, 1, 1, 1, 0, 0, 0, 1, 1, 1, 1, 1, 1, 0x81, 0xff]),
            "Imported ITEM_HARP mechanics or full Link animation changed.");

        EnsureHarpAndSongs();
        ValidateHarpRejectsOtherEquippedItem();
        _dialogue.Close();
        _saveData.ClearTimePortalLocation();
        _saveData.SetRoomFlag(
            0, 0xcd,
            OracleSaveData.RoomFlagPortalSpotDiscovered,
            value: false);
        LoadValidationRoom(0, 0xcd);
        TimePortal dormant = _entities.Entities<TimePortal>().Single();
        FailIf(
            dormant.Active || dormant.Visible || dormant.Temporary,
            "Ordinary room 0:cd portal was not dormant before Echoes.");

        int randomBefore = _entities.RandomCalls;
        int notesBefore = _harp.NoteSpawnCount;
        _inventory.SelectHarpSong(1);
        _sound.ClearPlayRequestAudit();
        PlaySelectedHarpSong(validateNoteSides: true);
        FailIf(
            _player.IsUsingHarp || _player.HarpPoseActive ||
            _harp.PlayingSong != 0 || _entities.PlayingInstrumentSource() != 1 ||
            !dormant.Awakening || dormant.Active ||
            !_saveData.HasRoomFlag(
                0, 0xcd, OracleSaveData.RoomFlagPortalSpotDiscovered) ||
            _entities.RandomCalls != randomBefore + 8 ||
            _harp.NoteSpawnCount != notesBefore + 8 ||
            _harp.ActiveMusicNoteCount != 3 ||
            _sound.PlayRequestsFor(SoundId.SndTuneOfEchoes) != 1 ||
            _interactions.DialogueOpen,
            "Tune of Echoes did not run its 260-update/8-note parent, " +
            "mark the dormant portal, and finish without TX_5110.");
        _player.WarpTo(dormant.Position, recordSafe: false);
        _runtimeState.SetField("wLinkPlayingInstrument",0); // Link clears the preceding parent's instrument byte.
        _entities.AdvanceEntityFrames(HarpFrame, _player);
        FailIf(
            !dormant.Active ||
            _sound.PlayRequestsFor(SoundId.SndCtrlStopSfx) != 1 ||
            _sound.PlayRequestsFor(SoundId.SndTeleport) != 1 ||
            _transitions.TimeWarpActive,
            "Echoes portal did not activate with STOP_SFX/TELEPORT on " +
            "the first update after playback, or accepted contact before state 3.");
        _entities.AdvanceEntityFrames(HarpFrame, _player);
        FailIf(!_transitions.TimeWarpActive,
            "Room 0:cd's portal did not accept contact on the following state-3 update.");
        for (int update = 0;
            update < AgesRoomTransitionController.TimeWarpInitializeFrames +
                AgesRoomTransitionController.TimeWarpDissolveFrames;
            update++)
        {
            _transitions.UpdateWarp(HarpFrame);
        }
        FailIf(
            _harp.ActiveMusicNoteCount != 0,
            "Room 0:cd time-warp teardown retained a disposed ITEM_HARP " +
            "floating-note actor.");
        FinishTimeWarp();
        FailIf(
            _activeGroup != 1 || _currentRoom.Id != 0xcd,
            "Room 0:cd's portal did not complete its paired warp to 1:cd.");

        LoadValidationRoom(0, 0x06);
        _saveData.SetRoomFlag(
            0, 0x06,
            OracleSaveData.RoomFlagPortalSpotDiscovered,
            value: false);
        _dialogue.Close();
        _inventory.SelectHarpSong(1);
        PlaySelectedHarpSong();
        FailIf(
            !_interactions.DialogueOpen || IsTransitioning,
            "Echoes without a portal spot did not show imported TX_5110.");
        _dialogue.Close();

        _inventory.SelectHarpSong(2);
        PlaySelectedHarpSong();
        FailIf(
            !_interactions.DialogueOpen || IsTransitioning,
            "Tune of Currents in the present did not show TX_5110.");
        _dialogue.Close();

        LoadValidationRoom(1, 0x06);
        FailIf(
            (_currentRoom.TilesetFlags & 0x80) == 0 ||
            (_currentRoom.TilesetFlags & 0x7e) != 0,
            "Canonical past room 1:06 is no longer a valid Currents screen.");
        _inventory.SelectHarpSong(2);
        PlaceLinkOnSharedHarpLanding();
        _player.Face(Vector2I.Left);
        Vector2 currentsPosition = _player.Position;
        int currentsPacked = _currentRoom.GetPackedPosition(currentsPosition);
        PlaySelectedHarpSong();
        FailIf(
            !_transitions.TimeWarpActive || _player.FacingVector != Vector2I.Left ||
            _harp.ActiveMusicNoteCount == 0,
            "Tune of Currents in the past did not trigger CUTSCENE_TIMEWARP.");
        // Native warpTransition6 substate 0 publishes the menu lock,
        // then terminal substate 3 clears it before the portal's first visit.
        AdvanceTimeWarpToPhase("TimeWarpArrivalFlicker");
        _runtimeState.SetField("wMenuDisabled", 0xd0);
        FinishTimeWarp();
        TimePortal currentsReturn = _entities.Entities<TimePortal>()
            .Single(portal => portal.Temporary);
        FailIf(
            _activeGroup != 0 || _currentRoom.Id != 0x06 ||
            currentsReturn.Position != PackedPoint(currentsPacked) ||
            !currentsReturn.Active || currentsReturn.NativeInitializationPending ||
            !currentsReturn.Visible || _runtimeState.ReadField("wMenuDisabled") != 0 ||
            _saveData.TimePortalGroup != 0 ||
            _saveData.TimePortalRoom != 0x06 ||
            _saveData.TimePortalPosition != currentsPacked,
            "Direct Currents warp did not create and persist the destination " +
            "INTERAC_TIMEPORTAL at wWarpDestPos.");

        int initialPalette = currentsReturn.CurrentPalette;
        // resume the real Link/arrival handoff, then eligible portal palette
        // visits. A direct entity-only step retains the arrival freeze owner.
        StepGameplayUpdates(4, Vector2.Zero);
        FailIf(
            currentsReturn.CurrentPalette == initialPalette,
            "Temporary portal did not cycle its OAM palette on even updates.");
        _player.WarpTo(currentsReturn.Position + new Vector2(24, 0), recordSafe: false);
        _entities.AdvanceEntityFrames(HarpFrame, _player);
        _player.WarpTo(currentsReturn.Position, recordSafe: false);
        _entities.AdvanceEntityFrames(HarpFrame, _player);
        FailIf(
            !_transitions.TimeWarpActive ||
            _saveData.TimePortalGroup != 0xff,
            "Touching the persistent return portal did not clear wPortalGroup " +
            "and begin the paired time warp.");
        FinishTimeWarp();

        LoadValidationRoom(0, 0x06);
        _inventory.SelectHarpSong(3);
        PlaceLinkOnSharedHarpLanding();
        PlaySelectedHarpSong();
        FailIf(!_transitions.TimeWarpActive, "Tune of Ages did not time-warp from the present.");
        FinishTimeWarp();
        FailIf(
            _activeGroup != 1 ||
            !_entities.Entities<TimePortal>().Any(portal => portal.Temporary) ||
            _saveData.TimePortalGroup != 1 ||
            _saveData.TimePortalRoom != 0x06,
            "Tune of Ages did not create its past-era return portal.");

        _saveData.ClearTimePortalLocation();
        LoadValidationRoom(0, 0x06);
        if (_saveData.WriteWramBytes(AgesWramAddress.wFileStart, originalSave))
            _saveData.CommitInventoryChange();
        RestoreOracleRandomForValidation(originalRandom);
        GD.Print(
            "Validated ITEM_HARP's Tune-of-Echoes inventory award, 2/3-song " +
            "selection submenu, composite inventory/HUD graphics, 260-update " +
            "Link animation, eight parameter-sided shared-RNG floating notes, " +
            "source sounds, ITEM_SWORD parent exclusion and frozen-enemy " +
            "health, object freeze, dormant `$e1:$00 activation and " +
            "room flag, room 0:cd portal teardown with live notes, TX_5110 " +
            "failures, Currents past-only gate, Ages bidirectional warp, " +
            "source tile replacements, and persistent palette-cycling " +
            "INTERAC_TIMEPORTAL return point.");
    }

    [Godot.IgnoreMember]
    private void ValidateHarpRejectsOtherEquippedItem()
    {
        if (!_inventory.HasTreasure(TreasureId.Sword))
        {
            _inventory.GiveTreasure(
                _treasures.GetObject("TREASURE_OBJECT_SWORD_00"));
        }
        _inventory.EquipA(TreasureId.Harp);
        _inventory.EquipB(TreasureId.Sword);
        FailIf(
            _inventory.EquippedA != TreasureId.Harp ||
            _inventory.EquippedB != TreasureId.Sword,
            "Could not arrange ITEM_HARP on A and ITEM_SWORD on B for " +
            "parent-item exclusion validation.");

        // establish a deterministic down-facing sword arc before loading the
        // canonical overworld enemy room. The completed setup swing cannot
        // affect the target room or its actors.
        _player.StartSwordAttackForValidation(Vector2.Down);
        _player.AdvanceSwordForValidation(32, buttonHeld: false);
        FailIf(
            _player.IsAttacking || _player.FacingVector != Vector2I.Down,
            "Could not establish Link's down-facing idle state before the " +
            "ITEM_HARP parent exclusion case.");

        LoadValidationRoom(0, 0x74);
        // updateEnemies permits native state zero even during playback.
        // This parent-exclusion case measures already initialized targets.
        Application.StepLogicalUpdates(1, Vector2.Zero);
        OctorokCharacter target = _entities.Entities<OctorokCharacter>()[0];
        int firstSwingPhase = LinkItemDatabase.For(AgesGameContent.AssetRoot).SwingPhase(1);
        int firstDownArc = (int)Facing.Down + firstSwingPhase * 4;
        SwordArc arc = LinkItemDatabase.For(AgesGameContent.AssetRoot).SwordArc(firstDownArc);
        _player.WarpTo(
            target.Position - new Vector2(arc.OffsetX, arc.OffsetY),
            recordSafe: false);
        Rect2 targetBounds = target.CollisionBounds;
        Rect2 latentSwordBounds = new(
            target.Position - new Vector2(arc.RadiusX, arc.RadiusY),
            new Vector2(arc.RadiusX * 2, arc.RadiusY * 2));
        FailIf(
            !latentSwordBounds.Intersects(targetBounds),
            "Room 0:74 ENEMY_OCTOROK $09 was not inside the first down-facing " +
            "ITEM_SWORD collision arc for the Harp exclusion fixture.");

        _inventory.SelectHarpSong(1);
        _player.StartHarpActionForValidation();
        FailIf(
            !_player.IsUsingHarp || !_player.HarpPoseActive,
            "ITEM_HARP did not start before the other equipped-item input case.");

        int health = target.Health;
        int invincibility = target.InvincibilityCounter;
        int randomCalls = _random.Calls;
        _sound.ClearPlayRequestAudit();
        Input.BeginOriginalUpdate(new ApplicationInputSnapshot(
            pressed: ["item"], justPressed: ["item"], movement: Vector2.Zero));
        try
        {
            _player.AdvanceApplicationUpdate();
            _entities.AdvanceEntityFrames(HarpFrame, _player);
        }
        finally
        {
            Input.EndOriginalUpdate();
        }

        int swordSounds =
            _sound.PlayRequestsFor(SoundId.SndSwordSlash) +
            _sound.PlayRequestsFor(SoundId.SndUnknown5) +
            _sound.PlayRequestsFor(SoundId.SndBoomerang);
        FailIf(
            !_player.IsUsingHarp || _player.IsAttacking ||
            target.Health != health ||
            target.InvincibilityCounter != invincibility ||
            _random.Calls != randomCalls || swordSounds != 0,
            "Pressing ITEM_SWORD on B during ITEM_HARP playback allocated a " +
            "sword parent, consumed sword RNG/sound, or damaged frozen room " +
            $"0:74 ENEMY_OCTOROK $09 (health {target.Health}/{health}, " +
            $"invincibility {target.InvincibilityCounter}/{invincibility}, " +
            $"rng {_random.Calls - randomCalls}, sounds {swordSounds}).");

        while (_player.IsUsingHarp)
        {
            _entities.AdvanceEntityFrames(HarpFrame, _player);
            _player.AdvanceHarpForValidation(1);
        }
        FailIf(
            target.Health != health ||
            target.InvincibilityCounter != invincibility,
            "Room 0:74 ENEMY_OCTOROK $09 revealed deferred ITEM_SWORD " +
            "damage after ITEM_HARP playback completed.");
        _dialogue.Close();
    }

    [Godot.IgnoreMember]
    private void ValidateHarpInventorySubmenu()
    {
        OracleSaveData save = OracleSaveData.CreateStandardGame(OracleGame.Ages);
        var inventory = new InventoryState(_treasures, save);
        inventory.GiveTreasure(TreasureId.Harp, 0);
        inventory.GiveTreasure(TreasureId.TuneOfEchoes, 0);
        inventory.GiveTreasure(TreasureId.TuneOfCurrents, 0);
        inventory.GiveTreasure(TreasureId.TuneOfAges, 0);
        FailIf(
            !inventory.HasTreasure(TreasureId.Harp) ||
            !inventory.HasTreasure(TreasureId.TuneOfEchoes) ||
            inventory.SelectedHarpSong != 1,
            "Tune of Echoes did not grant TREASURE_HARP parameter $01.");
        inventory.SwapStorageSlotWithButton(0, isA: false);

        var screen = new InventoryScreen
        { AssetRoot = AgesGameContent.AssetRoot,
            Name = "HarpInventoryValidation",
            Visible = false
        };
        AddChild(screen);
        screen.Initialize(_treasures, inventory);
        screen.Open();
        var menu = new InventoryMenuController(
            screen,
            _saveQuitScreen,
            _menuLifecycle,
            () => true,
            () => true,
            () => SaveResult.Succeeded,
            () => { },
            _sound.PlaySound);
        int selectRequests =
            _sound.PlayRequestsFor(SoundId.SndSelectItem);
        FailIf(
            menu.EquipToA() ||
            !screen.ItemSubmenuActive ||
            screen.ItemSubmenuReady ||
            screen.ItemSubmenuWidth != 0 ||
            screen.ItemSubmenuHeight != 1 ||
            _sound.PlayRequestsFor(SoundId.SndSelectItem) !=
                selectRequests,
            "Equipping a three-song Harp did not enter submenu opening " +
            "state without prematurely swapping or playing SND_SELECTITEM.");
        menu.UpdateItemSubmenuForValidation(HarpFrame);
        FailIf(
            screen.ItemSubmenuWidth != 2 ||
            screen.ItemSubmenuHeight != 1 ||
            screen.ItemSubmenuReady,
            "Three-song Harp submenu did not draw its first two columns " +
            "on inventoryMenuState2's first update.");
        for (int update = 1; update < 16; update++)
            menu.UpdateItemSubmenuForValidation(HarpFrame);
        FailIf(screen.ItemSubmenuReady, "Three-song Harp submenu opened before source update 17.");
        menu.UpdateItemSubmenuForValidation(HarpFrame);
        FailIf(
            !screen.ItemSubmenuReady ||
            screen.ItemSubmenuWidth != 10 ||
            screen.ItemSubmenuHeight != 4 ||
            screen.ItemSubmenuIndex != 0,
            "Three-song Harp submenu did not finish its width/height expansion.");
        int moveRequests =
            _sound.PlayRequestsFor(SoundId.SndMenuMove);
        FailIf(
            !menu.MoveItemSubmenu(-1) ||
            screen.ItemSubmenuIndex != 2 ||
            _sound.PlayRequestsFor(SoundId.SndMenuMove) !=
                moveRequests + 1 ||
            !menu.ConfirmItemSubmenu() ||
            screen.ItemSubmenuActive ||
            inventory.SelectedHarpSong != 3 ||
            inventory.EquippedA != TreasureId.Harp ||
            _sound.PlayRequestsFor(SoundId.SndSelectItem) !=
                selectRequests + 1,
            "Harp submenu did not wrap, select Tune of Ages, equip to A, " +
            "and request the source movement/selection sounds.");
        FailIf(
            !OracleSaveData.TryDeserialize(
                save.Serialize(), OracleGame.Ages, out OracleSaveData? restored) ||
            new InventoryState(_treasures, restored!).SelectedHarpSong != 3,
            "Selected Harp song did not persist in wSelectedHarpSong.");
        screen.QueueFree();

        var twoSongInventory = new InventoryState(
            _treasures, OracleSaveData.CreateStandardGame(OracleGame.Ages));
        twoSongInventory.GiveTreasure(TreasureId.Harp, 0);
        twoSongInventory.GiveTreasure(TreasureId.TuneOfEchoes, 0);
        twoSongInventory.GiveTreasure(TreasureId.TuneOfCurrents, 0);
        // TREASURE_TUNE_OF_ECHOES grants and initially equips ITEM_HARP.
        twoSongInventory.SwapStorageSlotWithButton(0, isA: false);
        var twoSongScreen = new InventoryScreen
        { AssetRoot = AgesGameContent.AssetRoot,
            Name = "TwoSongHarpInventoryValidation",
            Visible = false
        };
        AddChild(twoSongScreen);
        twoSongScreen.Initialize(_treasures, twoSongInventory);
        twoSongScreen.Open();
        var twoSongMenu = new InventoryMenuController(
            twoSongScreen,
            _saveQuitScreen,
            _menuLifecycle,
            () => true,
            () => true,
            () => SaveResult.Succeeded,
            () => { },
            _sound.PlaySound);
        FailIf(
            twoSongMenu.EquipToB(),
            "Equipping a two-song Harp bypassed inventoryMenuState2.");
        for (int update = 0; update < 14; update++)
            twoSongMenu.UpdateItemSubmenuForValidation(HarpFrame);
        FailIf(
            twoSongScreen.ItemSubmenuReady ||
            twoSongScreen.ItemSubmenuWidth != 8 ||
            twoSongScreen.ItemSubmenuHeight != 4,
            "Two-song Harp submenu reached input before source update 15.");
        twoSongMenu.UpdateItemSubmenuForValidation(HarpFrame);
        FailIf(!twoSongScreen.ItemSubmenuReady, "Two-song Harp submenu was not ready on source update 15.");
        twoSongScreen.QueueFree();
    }

    private void EnsureHarpAndSongs()
    {
        if (!_inventory.HasTreasure(TreasureId.Harp))
            _inventory.GiveTreasure(TreasureId.Harp, 0);
        if (!_inventory.HasTreasure(TreasureId.TuneOfEchoes))
            _inventory.GiveTreasure(TreasureId.TuneOfEchoes, 0);
        if (!_inventory.HasTreasure(TreasureId.TuneOfCurrents))
            _inventory.GiveTreasure(TreasureId.TuneOfCurrents, 0);
        if (!_inventory.HasTreasure(TreasureId.TuneOfAges))
            _inventory.GiveTreasure(TreasureId.TuneOfAges, 0);
    }

    private void PlaySelectedHarpSong(bool validateNoteSides = false)
    {
        ReadOnlySpan<bool> expectedNoteSides =
            [false, true, true, false, true, true, true, true];
        _player.World.UpdateActiveLinkTile(_player.PrecisePosition, airborne: false);
        int firstNoteSerial = _harp.NoteSpawnCount;
        int expectedFrames = _harp.Database.FramesForSong(
            _inventory.SelectedHarpSong);
        _player.StartHarpActionForValidation();
        FailIf(
            !_player.IsUsingHarp || !_player.HarpPoseActive ||
            _harp.PlayingSong != _inventory.SelectedHarpSong,
            "ITEM_HARP did not allocate its parent and Link pose.");
        for (int update = 0; update < expectedFrames; update++)
        {
            _entities.AdvanceEntityFrames(HarpFrame, _player);
            _player.AdvanceHarpForValidation(1);
            if (validateNoteSides && (update + 1) % 32 == 0)
            {
                int noteIndex = (update + 1) / 32 - 1;
                NpcCharacter note = _entities.Entities<NpcCharacter>().Single(
                    actor => actor.Name ==
                        $"PlayableHarpMusicNote{firstNoteSerial + noteIndex}");
                float expectedX = _player.Position.X +
                    (expectedNoteSides[noteIndex] ? 8 : -8);
                FailIf(
                    !Mathf.IsEqualApprox(note.Position.X, expectedX),
                    $"ITEM_HARP note {noteIndex} spawned at x={note.Position.X} " +
                    $"instead of animation-parameter side x={expectedX}.");
            }
            FailIf(
                update + 1 < expectedFrames && !_player.IsUsingHarp,
                $"ITEM_HARP ended on update {update + 1}, before " +
                $"{expectedFrames}.");
        }
    }

    // direct-request fixtures omit Link's normal active-terrain publication.
    private static void StageHarpWarpRequest(AgesRoomTransitionController transitions, Player player, Vector2 position)
    {
        player.World.UpdateActiveLinkTile(position, airborne: false);
        transitions.ApplyHarpTimeWarp(player, position);
    }

    private void FinishTimeWarp()
    {
        for (int update = 0; update < 1000 && IsTransitioning; update++)
            UpdateRoomWarpTransition(HarpFrame);
        FailIf(IsTransitioning, "Harp time warp did not finish within its source timing bound.");
    }

    private void PlaceLinkOnSharedHarpLanding()
    {
        var landing = new TimeWarpLandingDatabase();
        OracleRoomData destination = _rooms.GetRoom(_activeGroup ^ 1, _currentRoom.Id);
        for (int y = 1; y < 7; y++)
        for (int x = 1; x < 9; x++)
        {
            Vector2 point = PackedPoint(y * 16 + x);
            if (landing.CanStandOnTile(_currentRoom, point, false) &&
                landing.CanStandOnTile(destination, point, false))
            {
                _player.WarpTo(point, recordSafe: false);
                return;
            }
        }
        throw new InvalidOperationException("Room $06 lacks a shared safe Harp landing.");
    }

    private static Vector2 PackedPoint(int packed) => new(
        (packed & 0x0f) * OracleRoomData.MetatileSize + 8,
        (packed >> 4) * OracleRoomData.MetatileSize + 8);
}
