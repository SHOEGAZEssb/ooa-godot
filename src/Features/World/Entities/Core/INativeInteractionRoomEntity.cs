namespace Oracles;

internal interface INativeInteractionRoomEntity : IRoomEntity
{
    NativeObjectPool IRoomEntity.NativePool => NativeObjectPool.Interaction;
    /// <summary>Permits an initialization visit while ordinary destination interactions are frozen.</summary>
    bool NativeInitializationPending => false;
    int? NativeReconstructionSlot => null;
    void BindNativeInteractionSlot(int slot) { }
    void ReleaseNativeInteractionSlot() { }
}
