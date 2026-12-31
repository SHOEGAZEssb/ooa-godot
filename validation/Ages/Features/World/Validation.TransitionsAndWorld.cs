using System.IO;

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateScreenTransitionSourceBoundaries()
    {
        LoadValidationRoom(0, 0x11);
        _player.WarpTo(new Vector2(4.75f, 4.25f));
        UpdatePushingStateForValidation(_player,Vector2.Left);
        // clear both corner probes so the test exercises axis order, not a pit.
        _currentRoom.SetPositionTileAndCollision(new Vector2(6, 11), 0x3a, 0, 0);
        CheckRoomExit(_player);
        FailIf(!_transitions.ScrollActive || _currentRoom.Id != 0x10 ||
            _transitions.ScrollDirection != Vector2I.Left ||
            _player.PrecisePosition != new Vector2(6.75f, 6.25f),
            "Room 0:11 corner did not clamp Y then accept the X exit with both fractions retained.");
        FinishActiveScrollingTransitionForValidation();

        foreach ((int source, Vector2I direction, int expected) in new[]
        {
            (0x00, Vector2I.Up, 0xf0), (0x0f, Vector2I.Right, 0x10),
            (0xff, Vector2I.Down, 0x0f), (0x00, Vector2I.Left, 0xff)
        })
        {
            FailIf(!_rooms.TryGetNeighbor(2, source, direction, out int actual) || actual != expected,
                $"updateActiveRoom byte addition from 2:{source:x2} {direction} gave ${actual:x2}, expected ${expected:x2}.");
        }

        foreach ((byte tile, bool flippers, bool mermaid, bool allowed) in new[]
        {
            ((byte)0xfa, false, false, false), ((byte)0xfa, true, false, true),
            ((byte)0xfc, true, false, false), ((byte)0xfc, false, true, true),
            ((byte)0xf3, true, true, false)
        })
        {
            LoadValidationRoom(0, 0x11);
            _inventory.LoseTreasure(TreasureId.Flippers);
            _inventory.LoseTreasure(TreasureId.MermaidSuit);
            if (flippers) _inventory.GiveTreasure(TreasureId.Flippers, 0);
            if (mermaid) _inventory.GiveTreasure(TreasureId.MermaidSuit, 0);
            _player.WarpTo(new Vector2(155, 56));
            UpdatePushingStateForValidation(_player,Vector2.Right);
            _currentRoom.SetPositionTileAndCollision(new Vector2(154, 61), tile, 0, 0);
            CheckRoomExit(_player);
            FailIf(_transitions.ScrollActive != allowed,
                $"Room 0:11 tile ${tile:x2}, flippers={flippers}, mermaid={mermaid}: expected transition={allowed}.");
            FinishActiveScrollingTransitionForValidation();
        }

        LoadValidationRoom(4, 0x04);
        _player.WarpTo(new Vector2(120, 6.25f));
        UpdatePushingStateForValidation(_player,Vector2.Zero);
        _currentRoom.SetPositionTileAndCollision(new Vector2(120, 11), 0x54, 0, 0);
        _player._PhysicsProcess(1.0 / 60.0);
        FailIf(!_transitions.ScrollActive || _currentRoom.Id != 0x03,
            "Room 4:04 up conveyor $54 did not bypass the input-angle gate into 4:03: " +
            $"position={_player.PrecisePosition}, terrainMotion={_player.ScreenTransitionTerrainMotion}, " +
            $"applicationOwned={_player.ApplicationUpdateOwned}, terrain={_terrain.GetTerrainInfo(_player.Position)}.");
        FinishActiveScrollingTransitionForValidation();

        LoadValidationRoom(0, 0x11);
        _transitions.ApplyWarpWithDelayedFadeOut(_player,
            new Warp(0, 0x11, -1, 0, WarpSourceTransition.FadeOut, 0, 0x12, 0x44, 0, WarpDestinationTransition.Basic));
        for (int tick = 1; tick < 125; tick++)
        {
            _transitions.UpdateWarp(1.0 / 60.0);
            float alpha = Math.Min(31, (tick + 3) / 4) / 31.0f;
            FailIf(_currentRoom.Id != 0x11 || !Mathf.IsEqualApprox(_warpFade.Color.A, alpha),
                $"fadeoutToWhiteWithDelay(4) update {tick} expected alpha={alpha} before the room load.");
        }
        // carry a batched update through both the load and the fade-in.
        _transitions.UpdateWarp(34.0 / 60.0);
        FailIf(_transitions.IsTransitioning || _currentRoom.Id != 0x12,
            "A batched warp dropped updates at the room-load phase boundary.");
    }

    [Godot.IgnoreMember]
    private void ValidateScreenTransitionSourceTiming()
    {
        foreach (bool large in new[] { false, true })
        foreach (Vector2I direction in new[] { Vector2I.Up, Vector2I.Right, Vector2I.Down, Vector2I.Left })
        {
            LoadValidationRoom(large ? 4 : 0, large ? 0x07 : 0x11);
            int sourceMinimap = _saveData.MinimapRoom;
            int width = _currentRoom.Width;
            int height = _currentRoom.Height;
            Vector2 start = new(
                direction.X < 0 ? 6.75f : direction.X > 0 ? width - 5.25f : 80.75f,
                direction.Y < 0 ? 6.25f : direction.Y > 0 ? height - 6.75f : 64.25f);
            _player.WarpTo(start);
            _player.Face(Vector2I.Down);
            _transitions.BeginValidationScroll(_player, direction, large ? 0x03 : 0x12);
            FailIf(_saveData.MinimapRoom != sourceMinimap,
                "Starting a scroll published the destination minimap before cutscene00 completed.");
            int motion = direction.X == 0 ? 32 : 40;
            // 0:11 -> 0:12 changes unique header $09 -> $08 (three entries
            // before motion). The dungeon pair has UNIQUE_GFXH_NONE.
            int setup = large ? 4 : 7;
            int cleanup = 2 + (direction.X == 0 ? (height - 128) / 8 : (width - 160) / 8);
            FailIf(_transitions.ScrollTotalFrames != setup + motion + cleanup,
                "The imported unique graphics wait did not compose with source scroll timing.");
            Vector2 step = new(direction.X * 0.375f, direction.Y * 0.5f);
            for (int tick = 1; tick <= setup + motion + cleanup; tick++)
            {
                UpdateScrollingTransition(1.0 / 60.0);
                int moved = Math.Clamp(tick - setup, 0, motion);
                bool finished = tick == setup + motion + cleanup;
                FailIf(_saveData.MinimapRoom != (finished ? (large ? 0x03 : 0x12) : sourceMinimap),
                    "The minimap marker did not retain the source room through scroll cleanup.");
                Vector2 expected = start + step * moved;
                if (finished) expected -= new Vector2(direction.X * width, direction.Y * height);
                FailIf(_player.PrecisePosition != expected ||
                    _transitions.ScrollActive == finished || _player.FacingVector != Vector2I.Down,
                    $"{(large ? "Large" : "Small")} scroll {direction} update {tick}: expected {expected}, active={!finished}; got {_player.PrecisePosition}, active={_transitions.ScrollActive}.");
            }
            Vector2 singleUpdateResult = _player.PrecisePosition;
            LoadValidationRoom(large ? 4 : 0, large ? 0x07 : 0x11);
            _player.WarpTo(start);
            _player.Face(Vector2I.Down);
            _transitions.BeginValidationScroll(_player, direction, large ? 0x03 : 0x12);
            UpdateScrollingTransition((setup + motion + cleanup) / 60.0);
            FailIf(_transitions.ScrollActive || _player.PrecisePosition != singleUpdateResult,
                "Batched scrolling lost a source update or coordinate fraction.");
        }

        LoadValidationRoom(0, 0x11);
        _player.WarpTo(new Vector2(80, 64));
        FailIf(!_player.ApplyEnemyContactDamage(new Vector2(72, 64), 1),
            "Could not arrange retained Link damage state for the scroll finisher.");
        float invincibility = _player.InvincibilityFrames;
        _transitions.BeginValidationScroll(_player, Vector2I.Up, 0x01);
        UpdateScrollingTransition(_transitions.ScrollTotalFrames / 60.0);
        FailIf(_player.InvincibilityFrames != invincibility,
            "finishScrollingTransition reset damage invincibility like a full warp.");

        foreach (bool batched in new[] { false, true })
        {
            ReinitializeGameplayForValidation();
            _saveData.SetRoomFlag(0,0x7a,0x40,false); // original Help controller still pending
            LoadValidationRoom(0, 0x8a);
            _player.WarpTo(new Vector2(0x48, 8));
            StepGameplayUpdates(3, Vector2.Up, batched: batched);
            FailIf(!_transitions.ScrollActive || _currentRoom.Id != 0x7a || _saveData.MinimapRoom != 0x8a,
                "Actual north exit failed to retain the source minimap while loading 0:$7a.");
            void CheckHelpAdmission()
            {
                var impa = _roomEvents.Get<ImpaIntroEvent>();
                FailIf(_dialogue.IsOpen || impa.MenusDisabled || !impa.HelpWaitingAtEdge,
                    $"Incoming INTERAC$6b:$00 started Help before ordinary north-edge input: room={_currentRoom.Id:x2}, scroll={_runtimeState.ReadField("wScrollMode"):x2}, Link={_player.PrecisePosition}.");
            }
            CheckHelpAdmission();
            int total = _transitions.ScrollTotalFrames;
            StepGameplayUpdates(total - 1, Vector2.Up, batched: batched, afterUpdate:CheckHelpAdmission);
            FailIf(!_transitions.ScrollActive || _saveData.MinimapRoom != 0x8a,
                "Actual scroll published its minimap before the final cleanup update.");
            StepGameplayUpdates(1, Vector2.Up, batched: batched, afterUpdate:CheckHelpAdmission);
            FailIf(_transitions.ScrollActive || _saveData.MinimapRoom != 0x7a,
                "Actual scroll completion failed to publish the destination minimap.");
            StepGameplayUpdates(5, Vector2.Down, batched: batched);
            FailIf(!_transitions.ScrollActive || _currentRoom.Id != 0x8a || _saveData.MinimapRoom != 0x7a,
                "Repeated reverse exit lost the source minimap lifetime.");
            LoadValidationRoom(0, 0x47);
            StepGameplayUpdates(1, Vector2.Zero, batched: batched);
            FailIf(_saveData.MinimapRoom != 0x47,
                "Cancelling a scroll overwrote the new room's minimap with a stale destination.");
        }
    }

    private void LoadValidationRoom(int group, int room)
    {
        LoadDebugRoom(group, room);
        // ROM fixtures start in the first viewport even in a 15-by-11 room.
        var origin = new Vector2(OracleRoomData.ViewportWidth / 2, OracleRoomData.ViewportHeight / 2);
        _player.WarpTo(DebugRoomTravel.FindLanding(_rooms.CurrentRoom, _collision, origin) ??
            throw new InvalidOperationException($"Fixture room ${group:x2}:${room:x2} has no starting tile."));
        _player.Face(Vector2I.Down);
    }

    private void LoadNayruIntroValidationRoom()
    {
        LoadValidationRoom(0, 0x39);
        var intro = _roomEvents.Get<NayruIntroEvent>();
        for (int visit = 0; visit < 20 && (intro.ActorRegistry.Count != 7 || _gameplaySession!.ObjectPassSuspended); visit++)
            StepHostGameplayUpdates(1, Vector2.Zero);
        FailIf(intro.ActorRegistry.Count != 7 || _gameplaySession!.ObjectPassSuspended,
            "The native gathering controller must initialize its seven actors before the isolated fixture begins.");
    }

    private void LoadSignValidationRoom()
    {
        LoadDebugRoom(0, 0x2a);
        _player.WarpTo(new Vector2(5 * OracleRoomData.MetatileSize + 8, 70));
        _player.Face(Vector2I.Up);
    }

    private void LoadBushValidationRoom()
    {
        LoadDebugRoom(0, 0x69);
        Vector2 bushPoint = new(24, 56);
        _rooms.CurrentRoom.ReplaceMetatile(
            bushPoint, 0x3a, 0xc5, (long)_animationTicks);
        _player.WarpTo(new Vector2(bushPoint.X, 70));
        _player.Face(Vector2I.Up);
    }

    private void LoadHouseValidationRoom()
    {
        LoadDebugRoom(0, 0x47);
        _player.WarpTo(new Vector2(5 * OracleRoomData.MetatileSize + 8, 54));
        _player.Face(Vector2I.Up);
    }

    private void LoadNpcValidationRoom()
    {
        LoadDebugRoom(0, 0x48);
        _player.WarpTo(new Vector2(0x38, 0x54));
        _player.Face(Vector2I.Up);
    }

    private void LoadChestValidationRoom()
    {
        LoadDebugRoom(0, 0x49);
        _interactions.ResetChestForTesting(0, 0x49, 0x51);
        _player.WarpTo(new Vector2(24, 100));
        _player.Face(Vector2I.Up);
    }

    [Godot.IgnoreMember]
    private void ValidateCrescentIslandPastStairs()
    {
        const int group = 1;
        const int room = 0xcd;
        const int stairPosition = 0x11;
        const int pointedDefaultPosition = 0x21;
        const int cavePosition = 0x34;
        LoadValidationRoom(group, room);

        var warps = new WarpDatabase(AgesGameContent.AssetRoot);
        Vector2 stairCenter = new(0x18, 0x18);
        Vector2 caveCenter = new(0x48, 0x38);
        byte stairTile = _currentRoom.GetMetatile(stairCenter);
        byte caveTile = _currentRoom.GetMetatile(caveCenter);
        bool hasStairWarp = TryGetResolvedTileWarp(warps,
            group, _currentRoom, stairPosition, stairTile, out Warp stairWarp);
        bool hasCaveWarp = TryGetResolvedTileWarp(warps,
            group, _currentRoom, cavePosition, caveTile, out Warp caveWarp);
        FailIf(
            stairTile != 0xdc || caveTile != 0xee ||
            !hasStairWarp || !hasCaveWarp ||
            stairWarp.SourcePosition != pointedDefaultPosition ||
            !stairWarp.SourceFallback ||
            stairWarp.DestinationGroup != 2 ||
            stairWarp.DestinationRoom != 0xce ||
            stairWarp.DestinationPosition != 0x11 ||
            stairWarp.DestinationTransition != 1 ||
            caveWarp.SourcePosition != cavePosition ||
            caveWarp.SourceFallback ||
            caveWarp.DestinationGroup != 2 ||
            caveWarp.DestinationRoom != 0xe3,
            "Room 1:cd did not resolve stair $11 through " +
            "warpSource786a's $21 default while preserving exact cave $34.");

        _player.WarpTo(stairCenter, recordSafe: false);
        bool stairStarted = InitializeInstantDoorway();
        FailIf(
            !stairStarted ||
            !IsTransitioning ||
            _activeGroup != 2 ||
            _currentRoom.Id != 0xce ||
            _transitions.ActiveWarpDestinationPosition != 0x11,
            "Room 1:cd/$11 down-stair tile $dc did not start its imported " +
            "warpSource786a default transition to 2:ce/$11 " +
            $"(started={stairStarted}, transitioning={IsTransitioning}, " +
            $"active={_activeGroup:x1}:{_currentRoom.Id:x2}, destination=" +
            $"${_transitions.ActiveWarpDestinationPosition:x2}).");

        UpdateRoomWarpTransition((RoomTransitionController.RoomLoadRevealCompletionFrame - 1) / 60.0);
        FailIf(IsTransitioning,
            "Room 1:cd/$11 stair transition did not finish its destination entry.");

        GD.Print("Validated room 1:cd/$11 stairs through " +
            "warpSource786a's final-position default and preserved exact $34 cave routing.");
    }

    [Godot.IgnoreMember]
    private void ValidateRoom5ccDiveWarp()
    {
        const int sourceGroup = 5;
        const int sourceRoom = 0xcc;
        const int sourcePosition = 0x12;
        Vector2 sourceCenter = new(0x28, 0x18);
        LoadValidationRoom(sourceGroup, sourceRoom);
        _sound.ClearPlayRequestAudit();

        var warps = new DiveWarpDatabase(AgesGameContent.AssetRoot);
        FailIf(
            _currentRoom.GetTerrainInfo(sourceCenter).Hazard != HazardType.Water ||
            !warps.TryGetDiveWarp(
                sourceGroup, sourceRoom, sourceCenter, out DiveWarp diveWarp) ||
            diveWarp.Order != 1 ||
            diveWarp.SourcePosition != sourcePosition ||
            diveWarp.RouteIndex != 1 ||
            diveWarp.CollisionRadius != 2 ||
            diveWarp.DestinationGroup != 7 ||
            diveWarp.DestinationRoom != 0x05 ||
            diveWarp.DestinationPosition != 0x03 ||
            diveWarp.DestinationTransition != 1 ||
            diveWarp.WarpTransition2 != 3 ||
            !diveWarp.Source.Contains(
                "mainData.s:group5MapccObjectData",
                StringComparison.Ordinal) ||
            warps.TryGetDiveWarp(
                sourceGroup,
                sourceRoom,
                sourceCenter + new Vector2(8, 0),
                out _),
            "Room 5:cc/$12 no longer resolves INTERAC_SPECIAL_WARP " +
            "$1f:$00 route $01 and its exact radius-$02 collision window.");

        _inventory.GiveTreasure(TreasureId.Flippers, 0);
        _player.WarpTo(sourceCenter, recordSafe: false);
        _player.AdvanceTopDownSwimmingUpdateForValidation(entryAngle: 0xff);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        SplashEffect? entrySplash = _entities.Entities<SplashEffect>().LastOrDefault();
        for (int update = 0; update < 10; update++)
        {
            _player.AdvanceTopDownSwimmingUpdateForValidation();
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        }
        FailIf(
            IsTransitioning ||
            entrySplash is null || entrySplash.Finished ||
            _entities.Entities<SplashEffect>().Count != 1,
            "Room 5:cc/$12 did not retain exactly the final source-water " +
            "entry-splash frame before Link dived.");

        _player.AdvanceTopDownSwimmingUpdateForValidation(
            diveJustPressed: true);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        SplashEffect? diveSplash = _entities.Entities<SplashEffect>().LastOrDefault();
        FailIf(
            !_player.TopDownDiving ||
            !IsTransitioning ||
            _activeGroup != sourceGroup || _currentRoom.Id != sourceRoom ||
            diveSplash is null || diveSplash.Finished ||
            ReferenceEquals(entrySplash, diveSplash) ||
            _entities.Entities<SplashEffect>().Count != 2,
            "Diving inside room 5:cc/$12's imported interaction did not " +
            "start wWarpTransition2 `$03 with the source dive splash.");

        UpdateRoomWarpTransition(RoomTransitionController.WarpFadeFrames / 60.0);
        FailIf(
            !IsTransitioning || _activeGroup != 7 ||
            _currentRoom.Id != 0x05 ||
            _player.Position != new Vector2(0x38, 0x08) ||
            _entities.Entities<SplashEffect>().Count != 0 ||
            !entrySplash.IsQueuedForDeletion() || !diveSplash.IsQueuedForDeletion(),
            "Room 5:cc/$12 did not clear both source-room splashes while " +
            "loading side-view room 7:05/$03 after its source fade.");

        UpdateRoomWarpTransition(RoomTransitionController.WarpFadeInFrames / 60.0);
        FailIf(IsTransitioning,
            "Room 5:cc/$12 did not finish destination transition `$01.");
        FailIf(_sound.PlayRequestsFor(SoundId.SndEnterCave) != 0,
            "INTERAC_SPECIAL_WARP's direct fade added a cave-entry sound to diving.");

        _player.AdvanceSideScrollUpdateForValidation(Vector2.Zero);
        SplashEffect? arrivalSplash = _entities.Entities<SplashEffect>().LastOrDefault();
        FailIf(
            !_player.SideScrollSwimming ||
            _entities.Entities<SplashEffect>().Count != 1 ||
            arrivalSplash is null || arrivalSplash.Finished ||
            ReferenceEquals(arrivalSplash, entrySplash) ||
            ReferenceEquals(arrivalSplash, diveSplash),
            "Room 7:05's first water update did not create exactly one new " +
            "arrival splash after the source effects were cleared.");

        GD.Print(
            "Validated room 5:cc/$12's INTERAC_SPECIAL_WARP diving " +
            "transition to side-view room 7:05/$03 without retaining its " +
            "two source splashes.");
    }

    [Godot.IgnoreMember]
    private void ValidateRoom5ccDiveContactRom()
    {
        LoadValidationRoom(5, 0xcc);
        _inventory.GiveTreasure(TreasureId.Flippers, 0);
        // stage the inclusive left edge and the packed $1f:$00 operands.
        Vector2 start = new(0x20, 0x18);
        _player.WarpTo(start, recordSafe: false);
        _player.Face(Vector2I.Down);
        var rom = new BraceletRom(_currentRoom, start, 2, 0xff);
        rom.LoadSave(_saveData);
        rom.InitializeWalkingAnimation();
        rom[0xd009] = 0xff; // no entry momentum
        rom[0xcc2d] = 5;
        rom[0xcd00] = 1;
        rom.ParseObjectAddress(NativeObjectStreamDatabase.For(AgesGameContent.AssetRoot).Root(5, 0xcc));
        const int diveSlot = 0xd340;
        void CompareSlot()
        {
            foreach (int offset in new[] { 0, 1, 2, 3, 4, 0x0b, 0x0d, 0x26, 0x27 })
                FailIf(_runtimeState.ReadWramByte(diveSlot + offset) != rom[diveSlot + offset],
                    $"Ages physical dive slot +${offset:x2} differs: {_runtimeState.ReadWramByte(diveSlot + offset):x2}/{rom[diveSlot + offset]:x2}.");
        }
        CompareSlot();
        int update = 0;
        StepGameplayUpdates(11, Vector2.Zero, afterUpdate: () => { rom.UpdateLinkItems(++update, 0, interactions: true); CompareSlot(); });

        // stage competing grab and death bytes at the interaction pass while submerged.
        rom.UpdateLinkItems(++update, 2);
        _runtimeState.SetField("wLinkGrabState", 0x83);
        rom[0xcc5a] = 0x83;
        rom.AdvanceInteractions(update);
        StepGameplayUpdates(1, Vector2.Zero, held: ["item"]);
        FailIf(!_player.TopDownDiving || IsTransitioning || rom[0xcc4b] != 0 || rom[diveSlot] == 0,
            "Ages $1f:$00 must remain armed during grab $83.");
        _runtimeState.SetField("wLinkGrabState", 0x41);
        rom[0xcc5a] = 0x41;
        _runtimeState.SetField("wLinkDeathTrigger", 1);
        rom[0xcdd5] = 1;
        rom.AdvanceInteractions(++update);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        CompareSlot();
        FailIf(IsTransitioning || rom[0xcc4b] != 0 || rom[diveSlot] == 0,
            "Ages $1f:$00 must wait for the death trigger to clear.");
        _runtimeState.SetField("wLinkDeathTrigger", 0);
        rom[0xcdd5] = 0;
        rom.AdvanceInteractions(++update);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        CompareSlot();
        _runtimeState.SetField("wLinkGrabState", 0);
        FailIf(!IsTransitioning || rom[0xcc47] != 0x87 || rom[0xcc48] != 0x05 || rom[0xcc49] != 1 ||
            rom[0xcc4a] != 3 || rom[0xcc4b] != 3 || rom[diveSlot] != 0,
            $"Ages $5:cc/$12 left edge must trigger $7:05/$03 with grab $41, Link={rom[0xd00d]},{rom[0xd00b]}, swim=${rom[0xcc5d]:x2}, warp=${rom[0xcc4b]:x2}.");
        rom[0xcc5a] = 0;
        rom.ApplyRequestedWarp();
        StepGameplayUpdates(32, Vector2.Zero, afterUpdate: () =>
        {
            update++;
            rom.AdvancePaletteThread();
            rom.UpdateFadeOutWarp();
            FailIf(_rooms.ActiveGroup != rom[0xcc2d] || _currentRoom.Id != rom[0xcc30],
                $"Ages $5:cc fade room {_rooms.ActiveGroup}:{_currentRoom.Id:x2} vs {rom[0xcc2d]}:{rom[0xcc30]:x2}.");
        });
        // cutscene03's LCD restoration admits the first palette-thread
        // visit. Every later graphics continuation advances that same
        // independent palette thread without sampling another Link input.
        rom.AdvancePaletteThread();
        rom.SetNativeByte(0xff40,0); // atomic native wrapper observes each source graphics yield.
        int completed = 0, pendingNativeYields = 0;
        for (int host = 0; completed < 60 && host < 240; host++)
        {
            // The native atomic object fixture executes the original loader
            // with LCD disabled. Each actual call of
            // resumeThreadNextFrameIfLcdIsOn accounts for one corresponding
            // LCD-on continuation before the next logical main visit.
            if (pendingNativeYields == 0)
            {
                int before = rom.GraphicsYieldRequests;
                rom.UpdateCombatFrame(++update, 0x80, interactions:true);
                rom.AdvanceScreenBoundary();
                rom.CheckTileWarps();
                pendingNativeYields = rom.GraphicsYieldRequests-before;
            }
            else pendingNativeYields--;
            StepHostGameplayUpdates(1, Vector2.Down);
            rom.AdvancePaletteThread();
            bool nativeSuspended = pendingNativeYields>0;
            FailIf(_gameplaySession!.ObjectPassSuspended!=nativeSuspended,
                $"Ages $7:05 host {host}: native graphics continuation {pendingNativeYields}, clone {_gameplaySession.ObjectPassSuspended}.");
            // Every host, including graphics-only waits, compares the
            // independently advancing native palette thread.
            FailIf(_transitions.NativeArrivalPaletteOffset!=(rom[0xc4ab]!=0?(int?)rom[0xc2ff]:null),
                $"Ages $7:05 host {host}: native palette {rom[0xc2ff]}, clone {_transitions.NativeArrivalPaletteOffset}.");
            if(nativeSuspended)continue;
            completed++;
            Vector2 expected = new Vector2(rom.Word(0xd00c), rom.Word(0xd00a)) / 256;
            FailIf(_player.PrecisePosition != expected || IsTransitioning != (rom[0xc4ab] != 0) ||
                _player.SideScrollSwimmingState != rom[0xcc5d] ||
                _player.SideScrollSwimming && (_player.SideScrollAngle != rom[0xd009] || _player.SideScrollSpeedRaw != rom[0xd010]),
                $"Ages $7:05 dive update {update} Link {_player.PrecisePosition}/{expected}, angle {_player.SideScrollAngle}/{rom[0xd009]}, " +
                $"swim {_player.SideScrollSwimmingState}/{rom[0xcc5d]}, fade {IsTransitioning}/{rom[0xc4ab]}, palette={_transitions.NativeArrivalPaletteOffset}/{rom[0xc2ff]}.");
        }
        FailIf(completed != 60, "Ages dive fixture must complete all sixty destination logical visits.");
        FailIf(IsTransitioning || !_player.SideScrollSwimming || _player.Position.Y <= 8,
            "Ages $7:05 must let Link swim down after the initial upward drift.");
    }

    [Godot.IgnoreMember]
    private void ValidateHouseWarp()
    {
        LoadHouseValidationRoom();
        OracleRoomData exteriorRoom = _currentRoom;
        FailIf(
            exteriorRoom.GetMetatile(new Vector2(0x58, 0x28)) != 0xde ||
            exteriorRoom.GetTerrainInfo(new Vector2(0x58, 0x28)).Collision != 0x0c ||
            !RoomTransitionController.LinkWithinTileWarpBounds(
                exteriorRoom, 0x25, new Vector2(0x50, 0x22)) ||
            !RoomTransitionController.LinkWithinTileWarpBounds(
                exteriorRoom, 0x25, new Vector2(0x5f, 0x2b)) ||
            RoomTransitionController.LinkWithinTileWarpBounds(
                exteriorRoom, 0x25, new Vector2(0x58, 0x21)) ||
            RoomTransitionController.LinkWithinTileWarpBounds(
                exteriorRoom, 0x25, new Vector2(0x58, 0x2c)),
            "Exterior door 0:47/$25 did not retain collision-$0c's " +
            "X-unbounded, Y=$22-$2b warp activation window.");

        for (float y = 54; y >= 43; y--)
        {
            FailIf(Collides(new Vector2(88, y)), $"The path into exterior door $25 is blocked at y={y}.");
        }
        _player.WarpTo(new Vector2(88, 43));
        FailIf(
            !InitializeInstantDoorway() || _activeGroup != 2 || _currentRoom.Id != 0xea,
            $"Expected exterior 0:47/$25 to enter house 2:ea, got {_activeGroup}:{_currentRoom.Id:x2}.");
        FailIf(
            !IsTransitioning || !Mathf.IsEqualApprox(_player.Position.Y, _currentRoom.Height),
            "House entry did not begin at the bottom edge of the interior.");
        UpdateRoomWarpTransition(63.0 / 60);
        FailIf(IsTransitioning || _player.Position.Y != _currentRoom.Height - 27,
            "The house entry must finish after 27 upward steps.");
        FailIf(
            _saveData.RespawnGroup != 2 || _saveData.RespawnRoom != 0xea ||
            _saveData.RespawnFacing != 0 || _saveData.RespawnY != 0x65 ||
            _saveData.RespawnX != 0x50,
            "TRANSITION_DEST_ENTERSCREEN did not record house 2:ea's final entry checkpoint.");

        for (float y = _player.Position.Y; y <= _currentRoom.Height + 2; y++)
        {
            FailIf(
                Collides(new Vector2(_currentRoom.Width / 2.0f, y)),
                $"The house's bottom exit is blocked at y={y}.");
        }
        _player.WarpTo(new Vector2(_currentRoom.Width / 2.0f, _currentRoom.Height + 2));
        StageAcceptedVerticalEdgeWarp(Vector2I.Down);
        FailIf(
            !IsTransitioning || _activeGroup != 2 || _currentRoom.Id != 0xea,
            "The house exit did not begin with its scripted walk offscreen.");
        AdvanceTopDownEdgeWarpToRoomLoad();
        FailIf(
            _activeGroup != 0 || _currentRoom.Id != 0x47 || !IsTransitioning,
            "The exterior was not loaded after the source walk and loadingRoom.");
        EraOrSeasonInfoDisplay eraInfo =
            _entities.Entities<EraOrSeasonInfoDisplay>().SingleOrDefault() ??
            throw new InvalidOperationException(
                "House 2:ea's exit did not create INTERAC_ERA_OR_SEASON_INFO $e0.");
        FailIf(
            eraInfo.SubId != 0 ||
            eraInfo.Stage != EraOrSeasonInfoStage.Initializing ||
            eraInfo.Visible ||
            eraInfo.ZIndex != ObjectDrawPriority.InFrontOfLinkZIndex ||
            eraInfo.TextureSize != Vector2I.Zero ||
            eraInfo.PixelHash != 0,
            "The era display must defer native graphics and variant selection until state zero.");

        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            eraInfo.Stage != EraOrSeasonInfoStage.Entering ||
            !eraInfo.Visible ||
            eraInfo.Position != new Vector2(0xb0, 0x0a) ||
            eraInfo.TextureSize != new Vector2I(32, 16) ||
            eraInfo.TextureOffset != new Vector2(-16, -8) || eraInfo.PixelHash == 0 ||
            WorldToScreen(eraInfo.Position) + eraInfo.TextureOffset !=
                new Vector2(160, 18),
            "INTERAC_ERA_OR_SEASON_INFO state 0 did not begin just off the right edge.");

        for (int update = 0; update < RoomTransitionController.WarpFadeInFrames; update++)
        {
            UpdateRoomWarpTransition(1.0 / 60.0);
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        }
        FailIf(
            _activeGroup != 0 || _currentRoom.Id != 0x47 ||
            _player.Position != new Vector2(0x58, 0x28) ||
            _currentRoom.GetPackedPosition(_player.Position) != 0x25,
            $"Expected house 2:ea bottom exit to land on 0:47/$25, got " +
            $"{_activeGroup}:{_currentRoom.Id:x2}/${_currentRoom.GetPackedPosition(_player.Position):x2}.");
        FailIf(
            eraInfo.Stage != EraOrSeasonInfoStage.Entering ||
            eraInfo.Position != new Vector2(0x2c, 0x0a),
            "The era display did not advance on all 33 tested destination updates.");
        UpdateRoomWarpTransition((RoomTransitionController.RoomLoadRevealCompletionFrame - RoomTransitionController.WarpFadeInFrames) / 60.0);
        FailIf(IsTransitioning, "The house arrival must release control after the column reveal.");
        FailIf(
            CheckTileWarp(_player),
            "The destination warp tile 0:47/$25 immediately reactivated before Link left it.");
        FailIf(
            _saveData.RespawnGroup != 0 || _saveData.RespawnRoom != 0x47 ||
            _saveData.RespawnFacing != 2 || _saveData.RespawnY != 0x28 ||
            _saveData.RespawnX != 0x58 ||
            !OracleSaveData.TryDeserialize(_saveData.Serialize(), OracleGame.Ages, out OracleSaveData? exteriorSave) ||
            exteriorSave!.RespawnGroup != 0 || exteriorSave.RespawnRoom != 0x47 ||
            exteriorSave.RespawnY != 0x28 || exteriorSave.RespawnX != 0x58,
            "TRANSITION_DEST_SET_RESPAWN did not persist exterior 0:47/$25's exact checkpoint.");

        for (int update = 0; update < 7; update++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            eraInfo.Stage != EraOrSeasonInfoStage.Holding ||
            eraInfo.Counter != 40 ||
            eraInfo.Position != new Vector2(0x10, 0x0a) ||
            WorldToScreen(eraInfo.Position) + eraInfo.TextureOffset !=
                new Vector2(0, 18),
            "The era display did not finish its 40-update, four-pixel fly-in at x=$10.");
        for (int update = 0; update < 39; update++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            eraInfo.Stage != EraOrSeasonInfoStage.Holding || eraInfo.Counter != 1,
            "The era display ended its 40-update hold early.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            eraInfo.Stage != EraOrSeasonInfoStage.Exiting || eraInfo.Counter != 6,
            "The era display did not arm its six-update exit.");
        for (int update = 0; update < 5; update++)
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            eraInfo.Stage != EraOrSeasonInfoStage.Exiting ||
            eraInfo.Counter != 1 ||
            eraInfo.Position != new Vector2(-14, 0x0a),
            "The era display finished its six-pixel exit early.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            _entities.Entities<EraOrSeasonInfoDisplay>().Count != 0 ||
            eraInfo.Position != new Vector2(-20, 0x0a),
            "The era display did not delete on the sixth fly-out update.");
        ulong presentEraHash = eraInfo.PixelHash;

        int checkpointGroup = _saveData.RespawnGroup;
        int checkpointRoom = _saveData.RespawnRoom;
        int checkpointY = _saveData.RespawnY;
        int checkpointX = _saveData.RespawnX;

        _activeGroup = 2;
        ClearDeactivatedWarp();
        _currentRoom = _world.LoadRoom(_activeGroup, 0xeb);
        _roomView.SetRoom(_currentRoom);
        _player.WarpTo(new Vector2(-2, _currentRoom.Height / 2.0f));
        UpdatePushingStateForValidation(_player,Vector2.Left);
        CheckRoomExit(_player);
        FailIf(
            _activeGroup != 2 || _currentRoom.Id != 0xea,
            $"Expected room 2:eb left edge to scroll to 2:ea, got {_activeGroup}:{_currentRoom.Id:x2}.");
        ValidateLinkScrollsForOneTransitionFrame();
        FinishActiveScrollingTransitionForValidation();
        FailIf(
            _currentRoom.GetPackedPosition(_player.Position) != 0x49,
            $"Expected Link to finish 2:eb -> 2:ea near the right edge, got " +
            $"${_currentRoom.GetPackedPosition(_player.Position):x2}.");
        FailIf(
            _saveData.RespawnGroup != checkpointGroup || _saveData.RespawnRoom != checkpointRoom ||
            _saveData.RespawnY != checkpointY || _saveData.RespawnX != checkpointX,
            "An ordinary scrolling transition incorrectly replaced the death checkpoint.");

        ValidateEraInfoDisplayPredicates(presentEraHash);

        GD.Print("Validated original house entry/exit fades, exact destination-tile placement, " +
            "destination warp deactivation, checkpoint updates, " +
            "save-image round trip, present/past era fly-in timing and predicates, " +
            "and non-checkpoint 2:eb -> 2:ea scrolling.");
    }

    [Godot.IgnoreMember]
    private void ValidateEraInfoDisplayPredicates(ulong presentEraHash)
    {
        LoadDebugRoom(1, 0x48);
        FailIf(
            (_currentRoom.TilesetFlags & 0x81) != 0x81 ||
            !_transitions.CheckDisplayEraInfoAfterFullRoomLoad(),
            "A full load of past overworld room 1:48 did not request its era display.");
        EraOrSeasonInfoDisplay past =
            _entities.Entities<EraOrSeasonInfoDisplay>().SingleOrDefault() ??
            throw new InvalidOperationException("The past-era display was not created.");
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            past.SubId != 1 ||
            past.PixelHash == 0 ||
            past.PixelHash == presentEraHash,
            "wTilesetFlags bit 7 did not select the distinct past-era OAM and palette.");

        FailIf(
            !_rooms.TryGetNeighbor(Vector2I.Right, out int scrollTarget),
            "Past overworld room 1:48 has no right neighbor.");
        _transitions.BeginValidationScroll(_player, Vector2I.Right, scrollTarget);
        _transitions.UpdateScroll(1.0 / 60.0);
        _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        FailIf(
            past.Stage != EraOrSeasonInfoStage.Entering ||
            past.Position != new Vector2(0xac, 0x0a) ||
            _entities.OutgoingEntities<EraOrSeasonInfoDisplay>().SingleOrDefault() != past,
            "The era display's native always-update bit did not advance during scrolling.");
        for (int update = 1; update < 80 && _transitions.ScrollActive; update++)
        {
            _transitions.UpdateScroll(1.0 / 60.0);
            _entities.AdvanceEntityFrames(1.0 / 60.0, _player);
        }
        FailIf(_transitions.ScrollActive, "The era always-update scroll did not finish.");

        LoadDebugRoom(2, 0xea);
        FailIf(
            _transitions.CheckDisplayEraInfoAfterFullRoomLoad() ||
            _entities.Entities<EraOrSeasonInfoDisplay>().Count != 0,
            "An indoor full room load incorrectly created the outdoor era display.");

        _saveData.SetGlobalFlag(AgesGlobalFlag.SuppressEraInfoOnce);
        FailIf(
            _transitions.CheckDisplayEraInfoAfterFullRoomLoad() ||
            _saveData.HasGlobalFlag(AgesGlobalFlag.SuppressEraInfoOnce),
            "GLOBALFLAG_16 did not suppress and clear one era-display check before tileset tests.");

        LoadDebugRoom(0, 0x47);
        _entities.RuntimeState.SetWramByte(
            AgesWramAddress.wSentBackByStrangeForce,
            1);
        FailIf(
            _transitions.CheckDisplayEraInfoAfterFullRoomLoad() ||
            _entities.Entities<EraOrSeasonInfoDisplay>().Count != 0,
            "wSentBackByStrangeForce=$01 did not suppress the era display.");
        _entities.RuntimeState.SetWramByte(
            AgesWramAddress.wSentBackByStrangeForce,
            0);
    }

    [Godot.IgnoreMember]
    private void ValidateCaveWarps()
    {
        // in an unlinked game the $f0 single-tile change covers position $28
        // with non-warp metatile $64. Declare the linked-game prerequisite that
        // leaves the underlying cave exposed instead of inheriting it from
        // another case.
        _saveData.SetLinkedGame(true);
        ValidateLargeRoomCaveWarp(0x21, 0x04);
        ValidateLargeDungeonTopTransition();
        ValidateLargeRoomCaveWarp(0x28, 0xce);
        GD.Print("Validated 0:48 cave entries and dungeon00 room 4:04 -> 4:03 top transition.");
    }

    [Godot.IgnoreMember]
    private void ValidateMakuTreeSouthExitReveal()
    {
        const int group = 0;
        const int sourceRoom = 0x38;
        const int destinationRoom = 0x48;
        var app = new ApplicationValidationFixture(this);

        LoadDebugRoom(group, sourceRoom);
        _player.WarpTo(new Vector2(0x50, 0x70));
        _player.Face(Vector2I.Down);

        var warps = new WarpDatabase(AgesGameContent.AssetRoot);
        FailIf(
            !warps.TryGetEdgeWarp(
            group,
            sourceRoom,
            Vector2I.Down,
            _player.Position,
            out Warp warp),
            "Room 0:38 is missing its imported south edge warp.");

        _transitions.ApplyWarp(_player, warp);
        FailIf(
            !IsTransitioning ||
            _transitions.RoomLoadColumnRevealActive ||
            _scene.RoomLoadReveal.Active ||
            _scene.RoomLoadReveal.Visible ||
            _warpFade.Color.A != 0.0f,
            "Room 0:38's south edge request must retain its unresolved index without starting destination presentation.");

        app.StepHostUpdates((int)RoomTransitionController.WarpLeaveFrames + 1, Vector2.Zero);
        FailIf(_currentRoom.Id != sourceRoom || !_transitions.NativeRoomLoadPending || _warpFade.Color.A != 0.0f,
            "The source walk must remain visible through the room-load request.");
        app.StepHostUpdates(1, Vector2.Zero);
        FailIf(
            _activeGroup != group ||
            _currentRoom.Id != destinationRoom ||
            !_transitions.RoomLoadColumnRevealActive ||
            !_scene.RoomLoadReveal.Active ||
            !_scene.RoomLoadReveal.Visible ||
            _scene.RoomLoadReveal.LoadedColumns != 0 ||
            !ReferenceEquals(
                _scene.RoomLoadReveal.ClearedTilemap,
                _currentRoom.ClearedTilemapTexture) ||
            _scene.RoomLoadReveal.GetParent() != _scene.InterfaceLayer ||
            _warpFade.Color.A != 0.0f ||
            _player.Position != new Vector2(0xf8, 0xf8),
            "Room 0:38's south exit did not load 0:48 at the packed destination behind the cleared VRAM map.");

        Image clearedTilemap = _currentRoom.ClearedTilemapTexture.GetImage();
        Color clearedColor = Color.Color8(255, 214, 140);
        FailIf(
            clearedTilemap.GetPixel(0, 0) != clearedColor ||
            clearedTilemap.GetPixel(7, 7) != clearedColor ||
            clearedTilemap.GetWidth() != 8 || clearedTilemap.GetHeight() != 8,
            "initializeVramMaps tile $00/attribute $80 did not repeat " +
            "GFXH_HUD tile 0's solid shade 2 through PALH_0f BG palette 0.");

        // loadingRoom returns before objects. The next update initializes
        // Link and queues Ralph's cold header on the first blank reveal visit.
        app.StepHostUpdates(1, Vector2.Zero);
        var session = _gameplaySession!;
        byte playtime = session.Rooms.SaveData.ReadField("wPlaytimeCounter");
        Vector2 position = _player.PrecisePosition;
        FailIf(!session.ObjectPassSuspended,
            "The cold arrival graphics must suspend the first object pass.");
        int graphicsWaits = 0;
        do
        {
            app.StepHostUpdates(1, Vector2.Zero);
            graphicsWaits++;
            FailIf(session.Rooms.SaveData.ReadField("wPlaytimeCounter") != playtime ||
                _player.PrecisePosition != position || _scene.RoomLoadReveal.LoadedColumns != 0,
                $"Arrival graphics continuation {graphicsWaits} must not advance Link, playtime or the reveal.");
        } while (session.ObjectPassSuspended && graphicsWaits < ObjectSlotPool.Capacity);
        FailIf(session.ObjectPassSuspended, "All native arrival graphics requests must complete.");

        app.StepHostUpdates(RoomTransitionController.RoomLoadRevealInitializationFrames - 1, Vector2.Zero);
        FailIf(
            _scene.RoomLoadReveal.LoadedColumns != 0 ||
            _warpFade.Color.A != 0.0f ||
            _player.Position != new Vector2(0x50, -0x10),
            "The room-load transition did not preserve its three blank initialization updates.");

        app.StepHostUpdates(1,Vector2.Zero);
        FailIf(
            _scene.RoomLoadReveal.LoadedColumns != 1 ||
            !RoomTransitionController.RoomLoadRevealIsClearedAtPixel(71, 1) ||
            RoomTransitionController.RoomLoadRevealIsClearedAtPixel(72, 1) ||
            RoomTransitionController.RoomLoadRevealIsClearedAtPixel(79, 1) ||
            !RoomTransitionController.RoomLoadRevealIsClearedAtPixel(80, 1),
            "The first room-load update did not draw only 8-pixel column 9.");

        app.StepHostUpdates(1,Vector2.Zero);
        FailIf(
            _scene.RoomLoadReveal.LoadedColumns != 2 ||
            RoomTransitionController.RoomLoadRevealIsClearedAtPixel(80, 2) ||
            RoomTransitionController.RoomLoadRevealIsClearedAtPixel(87, 2) ||
            !RoomTransitionController.RoomLoadRevealIsClearedAtPixel(88, 2),
            "The second room-load update did not draw 8-pixel column 10.");

        app.StepHostUpdates(18,Vector2.Zero);
        FailIf(
            _scene.RoomLoadReveal.LoadedColumns != 20 ||
            RoomTransitionController.RoomLoadRevealIsClearedAtPixel(0, 20) ||
            RoomTransitionController.RoomLoadRevealIsClearedAtPixel(159, 20) ||
            _player.Position != new Vector2(0x50, -0x10),
            "The first 20 alternating column updates did not fill the visible 160-pixel room.");

        app.StepHostUpdates(12,Vector2.Zero);
        FailIf(
            _scene.RoomLoadReveal.LoadedColumns != RoomTransitionController.RoomLoadRevealColumnUpdates ||
            !IsTransitioning ||
            _player.Position != new Vector2(0x50, -0x10),
            "The room-load transition did not finish all 32 VRAM-map column updates.");

        app.StepHostUpdates(1,Vector2.Zero);
        FailIf(
            !IsTransitioning ||
            _transitions.RoomLoadColumnRevealActive ||
            _scene.RoomLoadReveal.Active ||
            _scene.RoomLoadReveal.Visible ||
            _warpFade.Color.A != 0.0f ||
            _transitions.TimeWarpPhaseName != "EnterScreen" ||
            _player.Position != new Vector2(0x50, -0x10),
            "The completed column load did not release destination transition $03.");

        app.StepHostUpdates((int)RoomTransitionController.WarpEnterFrames - 1,Vector2.Zero);
        FailIf(
            !IsTransitioning ||
            _player.Position != new Vector2(0x50, 0x0b),
            "Link did not begin his 28-update destination walk after the column load.");

        app.StepHostUpdates(1,Vector2.Zero);
        FailIf(
            IsTransitioning ||
            _player.Position != new Vector2(0x50, 0x0b),
            "Room 0:38's destination transition did not finish after Link's 28th walk update.");

        LoadValidationRoom(0, 0x11);
        GD.Print(
            "Validated room 0:38 south exit exact HUD tile-$00/palette-0 priority map " +
            "and alternating 8-pixel VRAM-column reveal.");
    }

    [Godot.IgnoreMember]
    private void ValidateLargeDungeonTopTransition()
    {
        float exitX = -1.0f;
        for (float x = 8.0f; x < _currentRoom.Width; x++)
        {
            if (!Collides(new Vector2(x, -2.0f)))
            {
                exitX = x;
                break;
            }
        }
        FailIf(exitX < 0.0f, "Could not find 4:04's open northern dungeon exit.");

        _player.WarpTo(new Vector2(exitX, -2.0f));
        UpdatePushingStateForValidation(_player,Vector2.Up);
        CheckRoomExit(_player);
        FailIf(
            _activeGroup != 4 || _currentRoom.Id != 0x03 || !_scrollTransitionActive,
            $"Expected dungeon00 room 4:04 north to lead to 4:03, got {_activeGroup}:{_currentRoom.Id:x2}.");
        FailIf(
            _scrollTransitionFrames != 32 || !Mathf.IsEqualApprox(_scrollTransitionDistance, 128.0f),
            "Large-room vertical scrolling did not use the 128px playfield distance.");

        FinishActiveScrollingTransitionForValidation();
        FailIf(
            Mathf.Abs(WorldToScreen(_player.Position).Y - 134.0f) > 0.01f,
            "Link did not finish 4:04 -> 4:03 at the lower playfield edge.");
    }

    [Godot.IgnoreMember]
    private void ValidateLargeRoomCaveWarp(int sourcePosition, int destinationRoom)
    {
        LoadNpcValidationRoom();
        int tileX = sourcePosition & 0x0f;
        int tileY = (sourcePosition >> 4) & 0x0f;
        _player.WarpTo(new Vector2(
            tileX * OracleRoomData.MetatileSize + 8,
            tileY * OracleRoomData.MetatileSize + 8));
        FailIf(
            !InitializeInstantDoorway() || _activeGroup != 4 || _currentRoom.Id != destinationRoom,
            $"Expected 0:48/${sourcePosition:x2} to enter 4:{destinationRoom:x2}, got " +
            $"{_activeGroup}:{_currentRoom.Id:x2}.");
        int expectedWidth = OracleRoomData.LargeRoomWidthInTiles * OracleRoomData.MetatileSize;
        int expectedHeight = OracleRoomData.LargeRoomHeightInTiles * OracleRoomData.MetatileSize;
        FailIf(
            _currentRoom.Width != expectedWidth || _currentRoom.Height != expectedHeight ||
            _currentRoom.Texture.GetWidth() != expectedWidth ||
            _currentRoom.Texture.GetHeight() != expectedHeight,
            $"Expected 4:{destinationRoom:x2} to use the original 240x176 playable large-room dimensions.");
        FailIf(
            _player.Position != new Vector2(0x78, 0xb0),
            $"Expected the original large-room entry coordinate $b0/$78, got {_player.Position}.");

        var entranceCamera = LargeCaveEntranceCamera(_currentRoom, OracleGame.Ages);
        FailIf(-_transitions.WorldToGameplayScreen(Vector2.Zero) != entranceCamera,
            $"Ages $4:{destinationRoom:x2} must start its reveal at the ROM camera {entranceCamera}.");
        FailIf(
            WorldToScreen(_player.Position).DistanceSquaredTo(new Vector2(80, 144)) > 0.01f,
            $"Link did not begin the 4:{destinationRoom:x2} cave entry at screen position (80,144).");
        UpdateRoomWarpTransition(63.0 / 60);
        UpdateRoomCamera();
        FailIf(IsTransitioning || WorldToScreen(_player.Position).DistanceSquaredTo(new Vector2(80, 117)) > 0.01f,
            $"Link must finish the 4:{destinationRoom:x2} cave entry at screen position (80,117).");

        _player.WarpTo(new Vector2(_currentRoom.Width - 1, _currentRoom.Height / 2.0f));
        UpdateRoomCamera();
        FailIf(
            Mathf.Abs(WorldToScreen(new Vector2(_currentRoom.Width, 0)).X -
            OracleRoomData.ViewportWidth) > 0.01f,
            $"The 4:{destinationRoom:x2} camera exposed the padded 16th large-room column.");
        FailIf(
            !_collision.Collides(new Vector2(
            OracleRoomData.LargeRoomWidthInTiles * OracleRoomData.MetatileSize + 5,
            _currentRoom.Height / 2.0f)),
            $"The 4:{destinationRoom:x2} padded 16th large-room column allowed Link out of bounds.");
    }

    [Godot.IgnoreMember]
    private void ValidateStartupTransition()
    {
        FailIf(_currentRoom.Id != 0x11, "The transition validation expects startup room 11.");

        // room 11's top staircase is metatile $d0 at column 4. This position
        // crosses the same collision samples and room-exit code as player input.
        Vector2 exitPosition = new(4 * OracleRoomData.MetatileSize + 8, -2);
        for (float y = _player.Position.Y; y >= exitPosition.Y; y -= 2)
        {
            FailIf(
                Collides(new Vector2(exitPosition.X, y)),
                $"Room 11's path to the top staircase is blocked at y={y}.");
        }

        _player.WarpTo(exitPosition);
        UpdatePushingStateForValidation(_player,Vector2.Up);
        CheckRoomExit(_player);
        FailIf(
            _currentRoom.Id != 0x01,
            $"Expected room 01 after the startup transition, got {_currentRoom.Id:x2}.");
        ValidateLinkScrollsForOneTransitionFrame();
        FinishActiveScrollingTransitionForValidation();
        FailIf(
            _currentRoom.GetPackedPosition(_player.Position) != 0x74,
            $"Expected Link to finish the 11 -> 01 transition near $74, got " +
            $"${_currentRoom.GetPackedPosition(_player.Position):x2}.");
        GD.Print("Validated original-style transition 11 -> 01 through staircase collision $18.");
    }

    [Godot.IgnoreMember]
    private void ValidateSymmetryTransition()
    {
        FailIf(_currentRoom.Id != 0x22, "The Symmetry transition validation expects room 22.");

        int oldTileset = _currentRoom.TilesetId;
        Vector2 exitPosition = new(3 * OracleRoomData.MetatileSize + 8, -2);
        FailIf(Collides(exitPosition), "Room 22's north staircase is blocked.");

        _player.WarpTo(exitPosition);
        UpdatePushingStateForValidation(_player,Vector2.Up);
        CheckRoomExit(_player);
        FailIf(
            _currentRoom.Id != 0x12 || _currentRoom.TilesetId == oldTileset,
            $"Expected room 12 / a new tileset, got {_currentRoom.Id:x2} / {_currentRoom.TilesetId:x2}.");
        ValidateLinkScrollsForOneTransitionFrame();
        FinishActiveScrollingTransitionForValidation();
        GD.Print($"Validated cross-tileset transition 22 ({oldTileset:x2}) -> " +
            $"12 ({_currentRoom.TilesetId:x2}).");
    }

    [Godot.IgnoreMember]
    private void ValidateLinkScrollsForOneTransitionFrame()
    {
        if (!IsTransitioning)
            return;

        double animationTickBefore = _animationTicks;
        UpdateAnimatedTiles(1.0 / 60.0);
        FailIf(
            !Mathf.IsEqualApprox((float)_animationTicks, (float)animationTickBefore),
            "Animated tiles advanced during a room transition.");

        Vector2 position = _player.Position;
        // wait through setup and any imported pre-scroll unique graphics.
        for (int update = 0; update < 10 && _player.Position == position; update++)
            UpdateScrollingTransition(1.0 / 60.0);
        Vector2 moved = _player.Position - position;
        Vector2 scrollDirection = -(Vector2)_scrollTransitionDirection;
        FailIf(moved.Dot(scrollDirection) <= 0.0f, "Link did not scroll with the screen transition.");
    }

    private void FinishActiveScrollingTransitionForValidation()
    {
        for (int i = 0; i < 80 && IsTransitioning; i++)
            UpdateScrollingTransition(1.0 / 60.0);
        FailIf(IsTransitioning, "Scrolling transition did not finish within 80 frames.");
    }

    private int FinishActiveScrollingTransitionWithRoomEventsForValidation()
    {
        int frames = 0;
        for (; frames < 80 && IsTransitioning; frames++)
        {
            StepHostGameplayUpdates(1, Vector2.Zero);
        }
        FailIf(IsTransitioning, "Scrolling transition did not finish within 80 frames.");
        return frames;
    }
}
