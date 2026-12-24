namespace Oracles;

/// <summary>Supplies native transition and interaction hooks within the shared object pass.</summary>
internal interface IGameplayObjectPhases
{
    bool PrepareObjectUpdate(double delta) => true;
    int? SampleSimulatedInput() => null;
    void BeforeLinkUpdate() { }
    /// <summary>True replaces Link's ordinary update for this pass.</summary>
    bool HandleSpecialLinkUpdate();
    bool AdvanceShockDuringLinkUpdate => false;
    void AfterLinkUpdate() { }
    bool AdvanceWarpEffects { get; }
    bool EntityUpdatesAllowed => true;
    /// <summary>
    /// False suspends this pass. Resume at the yielding interaction without replaying Link or entities.
    /// </summary>
    bool UpdateRoomInteractions(double delta, bool resuming) => true;
    void BeforeObjectTail(double delta) { }
    bool CanSampleRoomExit { get; }
    /// <summary>True only when scrolling already owned the update on entry.</summary>
    bool ScrollOwnedUpdate { get; }
    /// <summary>False selects bank0.updateSpecialObjectsAndInteractions instead of updateAllObjects.</summary>
    bool FullNativeObjectPass => true;
    bool TileGraphicsUpdateAllowed => true;
    void AfterObjectTail(double delta);
}
