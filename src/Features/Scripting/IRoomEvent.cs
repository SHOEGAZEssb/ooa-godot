namespace Oracles;

internal interface IRoomEvent
{
    bool HasState { get; }
    bool BlocksGameplay { get; }
    // a native game-state/cutscene handler replaces cutscene01. Ordinary
    // interaction scripts can lock Link without replacing that dispatch.
    bool OwnsGameLogic => false;
    bool SkipsObjectUpdate => false;
    bool DisablesLink => false;
    bool ObjectUpdateSuspended => false;
    void ResumeObjectUpdate() { }
    void UpdateSpecialObjectFrame() { }
    bool UpdatesInObjectPhases => false;
    bool UpdatesDuringWarpArrival => false;
    // resource owners dispatched by native slots or main-thread phases have
    // no additional turn in the legacy room-event update lane.
    bool RequiresRoomEventUpdate => true;
    void UpdatePartFrame() { }
    bool FreezesNonInteractionObjects => false;
    bool MenusDisabled => false;
    // some native cutscene callers omit updateStatusBar while still running
    // objects. Hidden presentation alone does not establish that eligibility.
    bool SuppressesStatusBar => false;
    bool SuppressesNormalMenuDispatch => false;
    bool ScreenTransitionsDisabled => false;
    bool AllScreenTransitionsDisabled => false;
    // composite sequences own their children's dispatch, including reduced
    // dialogue passes. Retained state alone must never silently lose updates.
    bool OwnsUpdatesOf(IRoomEvent other) => false;
    // native-slot-owned scripts may outlive room entry until their physical object retires.
    bool RetainsOutgoingState => false;
    void ReleaseOutgoingActors(int group, OracleRoomData room) { }
    void UpdateFrame();
    // safe before initialization, after entity retirement/native disposal and
    // after prior completion/cancellation. Detach scripts and actor references;
    // release only this owner's input, fade, registrations and restrictions.
    // Do not run source completion writes or unlock a successor's control.
    void Cancel();
}
