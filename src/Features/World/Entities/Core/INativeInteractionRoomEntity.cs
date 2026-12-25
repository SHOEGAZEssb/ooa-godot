namespace Oracles;

internal interface INativeInteractionRoomEntity : IRoomEntity
{
    NativeObjectPool IRoomEntity.NativePool => NativeObjectPool.Interaction;
    /// <summary>Permits an initialization visit while ordinary destination interactions are frozen.</summary>
    bool NativeInitializationPending => false;
    /// <summary>The dispatched native handler returns directly to the interaction pass caller.</summary>
    bool EndsInteractionPass => false;
    int? NativeReconstructionSlot => null;
    void BindNativeInteractionSlot(int slot) { }
    void ReleaseNativeInteractionSlot() { }
}
