namespace Oracles;

// Physical register binding is independent of the handler's scheduling
// and initialization admission. Ordinary presenters may own only a byte.
internal interface INativeInteractionSlotBinding
{
    void BindNativeInteractionSlot(int slot) { }
    void ReleaseNativeInteractionSlot() { }
    // Some native handlers leave a managed NPC available to event scripts
    // after physical deletion. Their binding is cleared at deactivation.
    bool ReleaseBindingOnNpcDeactivation => false;
}

internal interface INativeInteractionRoomEntity : IRoomEntity, INativeInteractionSlotBinding
{
    NativeObjectPool IRoomEntity.NativePool => NativeObjectPool.Interaction;
    /// <summary>Permits an initialization visit while ordinary destination interactions are frozen.</summary>
    bool NativeInitializationPending => false;
    /// <summary>The dispatched native handler returns directly to the interaction pass caller.</summary>
    bool EndsInteractionPass => false;
    int? NativeReconstructionSlot => null;
}
