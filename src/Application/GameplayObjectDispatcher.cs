
namespace Oracles;

/// <summary>A yield suspends bank0.updateAllObjects until the same interaction resumes.</summary>
internal sealed class GameplayObjectDispatcher(
    Player player, RoomEntityManager entities, RoomSession rooms, IGameplayObjectPhases phases, Action<double> complete)
{
    internal bool Suspended { get; private set; }
    internal bool GraphicsSuspended => Suspended && (_entityPass is not null || _transitionOwner is not null || _arrivalRefresh is not null);
    private RoomTransitionController? _transitionOwner;
    private bool _nativeItemPostPending;
    private bool _initialRoomGraphicsAwaitingRefresh;
    private bool _arrivalPaletteAtTail;
    private IEnumerator<byte>? _arrivalRefresh;
    private bool _arrivalTreeRefresh;
    private IEnumerator<byte>? _entityPass;

    internal void Cancel()
    {
        _entityPass?.Dispose();
        _entityPass = null;
        _transitionOwner?.CancelTransitionObjectPass();
        _transitionOwner = null;
        Suspended = _nativeItemPostPending = _initialRoomGraphicsAwaitingRefresh = _arrivalPaletteAtTail = false;
        _arrivalRefresh?.Dispose();
        _arrivalRefresh = null;
        _arrivalTreeRefresh = false;
    }

    internal void Advance(double delta, RoomTransitionController transitions)
    {
        if (Suspended)
            throw new InvalidOperationException("A yielded object pass must resume before starting another update.");
        player.AdvanceDeathPrelude();
        if (!phases.PrepareObjectUpdate(delta)) return;
        OracleRuntimeState memory = rooms.RuntimeState;
        // updateSpecialObjects clears this before the companion and Link
        // publish their own bits, including when instruments freeze the companion.
        memory.SetField("wcc92",0);
        memory.SetField("wcc95", (byte)(memory.ReadField("wcc95") | 0x7f));
        int mode = memory.ReadField("wUseSimulatedInput");
        int? simulatedKeys = mode is not (0 or NativeSimulatedInput.ReverseDirections) && (mode & NativeSimulatedInput.HoldLastKeyMask) == 0 && memory.ReadField("wPaletteThread_mode") == 0 ?
            phases.SampleSimulatedInput() : null;
        Input.PublishGameKeys(memory, simulatedKeys, player.IsDying);
        entities.UpdateSpecialObjectsBeforePlayer(player);
        phases.BeforeLinkUpdate();
        transitions.BeginLinkUpdate();
        if (!phases.HandleSpecialLinkUpdate())
            player.AdvanceApplicationUpdate(advanceElectricShock: phases.AdvanceShockDuringLinkUpdate);
        // specialObjects.s decrements this after Link, including frozen Link visits.
        byte instrumentLock = memory.ReadField("wInstrumentsDisabledCounter");
        if (instrumentLock != 0) memory.SetField("wInstrumentsDisabledCounter", (byte)(instrumentLock - 1));
        phases.AfterLinkUpdate();
        entities.ClearSignalsAfterPlayer();
        // screenTransitionState1 runs at the object tail, after enemy/part/interaction passes.
        _arrivalPaletteAtTail = phases.AdvanceWarpEffects && transitions.DefersNativeArrivalPaletteUntilTail;
        if (_arrivalPaletteAtTail)
            transitions.AdvanceDeferredFallingArrivalBeforeObjects();
        else if (phases.AdvanceWarpEffects && !transitions.RoomLoadColumnRevealActive)
            transitions.UpdateWarpAndEffects(delta);
        if (transitions.TransitionObjectPassSuspended)
        {
            _transitionOwner = transitions;
            Suspended = true;
            return;
        }
        StartEntityPass(delta, transitions);
    }

    private void StartEntityPass(double delta, RoomTransitionController transitions)
    {
        _nativeItemPostPending = phases.EntityUpdatesAllowed && phases.FullNativeObjectPass;
        if (phases.EntityUpdatesAllowed)
        {
            bool arrivalGraphics = transitions.TakeRoomArrivalGraphicsInitialization();
            _initialRoomGraphicsAwaitingRefresh |= arrivalGraphics;
            _entityPass = entities.RunObjectPass(delta, player, loadArrivalGraphics: arrivalGraphics,
                interactionsOnly: !phases.FullNativeObjectPass);
            if (ContinueEntityPass(transitions)) return;
        }
        StartInteractionTail(delta, transitions);
    }

    private void StartInteractionTail(double delta, RoomTransitionController transitions)
    {
        if (!phases.UpdateRoomInteractions(delta, resuming: false))
        {
            Suspended = true;
            return;
        }
        Finish(delta, transitions);
    }

    /// <summary>Reuses game keys and finishes the pending object tail only when interactions complete.</summary>
    internal void Resume(double delta, RoomTransitionController transitions)
    {
        if (!Suspended)
            throw new InvalidOperationException("A room interaction yielded outside the shared object pass.");
        Input.UseGameKeys(rooms.RuntimeState);
        if (_transitionOwner is not null)
        {
            _transitionOwner.ResumeTransitionObjectPass();
            if (_transitionOwner.TransitionObjectPassSuspended) return;
            _transitionOwner = null;
            Suspended = false;
            StartEntityPass(delta, transitions);
            return;
        }
        if (_arrivalRefresh is not null)
        {
            if (!_arrivalPaletteAtTail) transitions.AdvanceRoomArrivalPaletteDuringGraphicsTransfer();
            if (_arrivalRefresh!.MoveNext())
            {
                if (_arrivalPaletteAtTail) transitions.AdvanceRoomArrivalPaletteDuringGraphicsTransfer();
                return;
            }
            _arrivalRefresh.Dispose();
            _arrivalRefresh = null;
            Suspended = false;
            FinishArrivalGraphicsAndComplete(delta, transitions);
            return;
        }
        if (_entityPass is not null)
        {
            if (!_arrivalPaletteAtTail) transitions.AdvanceRoomArrivalPaletteDuringGraphicsTransfer();
            if (ContinueEntityPass(transitions)) return;
            StartInteractionTail(delta, transitions);
            return;
        }
        if (!phases.UpdateRoomInteractions(delta, resuming: true)) return;
        Suspended = false;
        Finish(delta, transitions);
    }

    private bool ContinueEntityPass(RoomTransitionController transitions)
    {
        Suspended = _entityPass!.MoveNext();
        if (Suspended)
        {
            // A native stationary arrival palette visits the VBlank on which
            // this pass yields, before the next host resumes the same slot.
            if (_arrivalPaletteAtTail) transitions.AdvanceRoomArrivalPaletteDuringGraphicsTransfer();
            return true;
        }
        _entityPass.Dispose();
        _entityPass = null;
        return false;
    }

    private void Finish(double delta, RoomTransitionController transitions)
    {
        phases.BeforeObjectTail(delta);
        // updateAllObjects clamps a cleared w1Link even in a cutscene
        // that suppresses ordinary room exits. Partial object passes do not.
        bool clampRetiredLink = !player.NativeObjectSlotAllocated &&
            phases.FullNativeObjectPass && phases.EntityUpdatesAllowed;
        if ((phases.CanSampleRoomExit || clampRetiredLink) && !transitions.IsTransitioning)
            transitions.SampleRoomExit(player);
        // bank1.func_4000 advances only a scroll already active on entry, before rider copies.
        if (phases.ScrollOwnedUpdate) transitions.UpdateScroll(delta);
        if (transitions.RoomLoadColumnRevealActive) transitions.UpdateWarpAndEffects(delta);
        if (phases.FullNativeObjectPass)
        {
            entities.SynchronizeCompanionRiderAfterObjects(player);
            entities.UpdateHeldObjectPosition(player);
        }
        player.PublishNativeWalkAnimation();
        entities.PublishCompanionGraphics();
        if (_nativeItemPostPending)
        {
            _nativeItemPostPending = false;
            entities.UpdateNativeItemsPost(player);
        }
        if (phases.FullNativeObjectPass)
            entities.UpdateNativeFollowingLinkObject(player);
        if (phases.FullNativeObjectPass && phases.TileGraphicsUpdateAllowed)
            rooms.UpdateChangedTileGraphics(rooms.RuntimeState.ReadField("wScrollMode"));
        phases.AfterObjectTail(delta);
        // cutscene00 retires unused object graphics after updateAllObjects
        // returns and the room's scroll mode reaches 1. Cold uploads have
        // completed at this point, including actors that immediately delete.
        // cutscene00 refreshes the tree request after every object pass,
        // then calls refreshObjectGfx unconditionally when scroll mode is 1.
        // Either caller can own the pending extra-header VBlank chain.
        if (_initialRoomGraphicsAwaitingRefresh &&
            (rooms.RuntimeState.ReadField("wLoadedTreeGfxIndex") != 0 || rooms.RuntimeState.ReadField("wScrollMode") == 1))
        {
            _arrivalTreeRefresh = rooms.RuntimeState.ReadField("wLoadedTreeGfxIndex") != 0;
            _arrivalRefresh = entities.RunRoomObjectGraphicsRefresh().GetEnumerator();
            if (_arrivalRefresh.MoveNext())
            {
                Suspended = true;
                if (_arrivalPaletteAtTail) transitions.AdvanceRoomArrivalPaletteDuringGraphicsTransfer();
                return;
            }
            _arrivalRefresh.Dispose();
            _arrivalRefresh = null;
        }
        FinishArrivalGraphicsAndComplete(delta, transitions);
    }

    private void FinishArrivalGraphicsAndComplete(double delta, RoomTransitionController transitions)
    {
        if (_initialRoomGraphicsAwaitingRefresh)
        {
            // cutscene00 calls refreshLoadedTreeGfx after every object pass,
            // even while the column reveal still owns wScrollMode=$02.
            if (rooms.RuntimeState.ReadField("wScrollMode") == 1)
            {
                if (_arrivalTreeRefresh) entities.RefreshRoomObjectGraphicsOwners();
                _initialRoomGraphicsAwaitingRefresh = false;
            }
            _arrivalTreeRefresh = false;
        }
        if (_arrivalPaletteAtTail)
        {
            _arrivalPaletteAtTail = false;
            if (transitions.DefersNativeArrivalPaletteUntilTail)
                transitions.UpdateWarpAndEffects(delta);
        }
        complete(delta);
    }
}
