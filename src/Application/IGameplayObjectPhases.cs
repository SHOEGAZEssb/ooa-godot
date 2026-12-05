namespace Oracles;

// These are native caller/transition hooks around the shared object walk,
// including an interaction which yields and resumes within that same walk.
internal interface IGameplayObjectPhases
{
    bool PrepareObjectUpdate(double delta) => true;
    int? SampleSimulatedInput() => null;
    void BeforeLinkUpdate() { }
    bool HandleSpecialLinkUpdate();
    bool AdvanceShockDuringLinkUpdate => false;
    void AfterLinkUpdate() { }
    bool AdvanceWarpEffects { get; }
    bool EntityUpdatesAllowed => true;
    bool UpdateRoomInteractions(double delta, bool resuming) => true;
    void BeforeObjectTail(double delta) { }
    bool CanSampleRoomExit { get; }
    bool ScrollOwnedUpdate { get; }
    bool TileGraphicsUpdateAllowed => true;
    void AfterObjectTail(double delta);
}
