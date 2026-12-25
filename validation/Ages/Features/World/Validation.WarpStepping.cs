using System.Runtime.CompilerServices;

namespace Oracles;

public sealed partial class ValidationRoot
{
    private static readonly ConditionalWeakTable<AgesRoomTransitionController, ApplicationFixedUpdateScheduler> WarpComponentUpdates = new();

    private bool InitializeInstantDoorway()
    {
        if (!CheckTileWarp(_player)) return false;
        FailIf(_transitions.PhaseName != "InstantSource", "Expected a source $04 doorway.");
        UpdateRoomWarpTransition(3.0 / 60); // source $0a, loadingRoom, first destination Link visit.
        return true;
    }

    // Component fixtures own the accepted screen-boundary visit explicitly.
    // Tests for actual admission advance Link and the native boundary normally.
    private void StageAcceptedVerticalEdgeWarp(Vector2I direction)
    {
        int boundary = direction == Vector2I.Up ? 6 : ScreenBoundaryController.Bottom(_currentRoom);
        _player.SetScreenTransitionBoundaryCoordinate(false, boundary);
        _runtimeState.SetField("wScreenTransitionDirection", (byte)(direction == Vector2I.Up ? 0 : 2));
        _runtimeState.SetField("wScreenTransitionState", 3);
        _runtimeState.SetField("wScrollMode", 4);
        _transitions.CommitRoomExit(_player);
    }

    private void AdvanceTopDownEdgeWarpToRoomLoad()
    {
        // state-$0a initialization, sixteen countdown visits, then loadingRoom.
        UpdateRoomWarpTransition((RoomTransitionController.WarpLeaveFrames + 2) / 60.0);
    }

    private void FinishTopDownEdgeWarpArrival()
    {
        // Non-walking destinations finish at the final room-load column.
        UpdateRoomWarpTransition(RoomTransitionController.RoomLoadRevealCompletionFrame / 60.0);
    }

    private void UpdateRoomWarpTransition(double delta)
    {
        WarpComponentUpdates.GetValue(_transitions, _ => new()).Advance(delta, () =>
        {
            const double frame = FixedUpdateClock.UpdateDelta;
            MainThreadClock.Advance(_saveData, _runtimeState);
            _transitions.BeginLinkUpdate();
            bool wasTimeWarp = _transitions.TimeWarpActive;
            _transitions.UpdateWarp(frame);
            // Component checks count logical visits; graphics VBlanks must
            // finish the same transition-owned pass without another clock tick.
            for (int continuation = 0; _transitions.TransitionObjectPassSuspended; continuation++)
            {
                FailIf(continuation >= ObjectSlotPool.Capacity, "Transition object pass did not finish its graphics transfers.");
                _transitions.ResumeTransitionObjectPass();
            }
            if (wasTimeWarp && !_transitions.TimeWarpActive)
            {
                // The application admits the ordinary object pass on the
                // same update that warpTransition6 restores control.
                using var pass = _entities.RunObjectPass(frame, _player);
                for (int continuation = 0; pass.MoveNext(); continuation++)
                    FailIf(continuation >= ObjectSlotPool.Capacity, "Final time-warp object pass did not finish its graphics transfers.");
            }
            if (!_transitions.TimeWarpActive)
                _roomEvents.Update(frame);
            _transitions.CompleteWarpRequestAfterObjects();
        });
    }
}
