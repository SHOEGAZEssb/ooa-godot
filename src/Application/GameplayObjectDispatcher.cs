
namespace Oracles;

/// <summary>A yield suspends bank0.updateAllObjects until the same interaction resumes.</summary>
internal sealed class GameplayObjectDispatcher(
    Player player, RoomEntityManager entities, RoomSession rooms, IGameplayObjectPhases phases, Action<double> complete)
{
    internal bool Suspended { get; private set; }
    private bool _nativeItemPostPending;

    internal void Cancel() { Suspended = false; _nativeItemPostPending = false; }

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
        if (player.BackgroundScrollActive)
            player.AdvanceBackgroundScroll(rooms.CurrentRoom.Id, transitions.WorldToGameplayScreen(player.Position));
        else if (!phases.HandleSpecialLinkUpdate())
            player.AdvanceApplicationUpdate(advanceElectricShock: phases.AdvanceShockDuringLinkUpdate);
        // specialObjects.s decrements this after Link, including frozen Link visits.
        byte instrumentLock = memory.ReadField("wInstrumentsDisabledCounter");
        if (instrumentLock != 0) memory.SetField("wInstrumentsDisabledCounter", (byte)(instrumentLock - 1));
        phases.AfterLinkUpdate();
        entities.ClearSignalsAfterPlayer();
        if (phases.AdvanceWarpEffects) transitions.UpdateWarpAndEffects(delta);
        _nativeItemPostPending = phases.EntityUpdatesAllowed;
        if (_nativeItemPostPending) entities.UpdateObjects(delta, player);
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
        if (!phases.UpdateRoomInteractions(delta, resuming: true)) return;
        Suspended = false;
        Finish(delta, transitions);
    }

    private void Finish(double delta, RoomTransitionController transitions)
    {
        phases.BeforeObjectTail(delta);
        if (phases.CanSampleRoomExit && !transitions.IsTransitioning) transitions.SampleRoomExit(player);
        // bank1.func_4000 advances only a scroll already active on entry, before rider copies.
        if (phases.ScrollOwnedUpdate) transitions.UpdateScroll(delta);
        entities.SynchronizeCompanionRiderAfterObjects(player);
        entities.UpdateHeldObjectPosition(player);
        player.PublishNativeWalkAnimation();
        entities.PublishCompanionGraphics();
        if (_nativeItemPostPending)
        {
            _nativeItemPostPending = false;
            entities.UpdateNativeItemsPost(player);
        }
        if (phases.TileGraphicsUpdateAllowed)
            rooms.UpdateChangedTileGraphics(rooms.RuntimeState.ReadField("wScrollMode"));
        phases.AfterObjectTail(delta);
        complete(delta);
    }
}
