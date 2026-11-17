namespace Oracles;

internal interface INativeInteractionRoomEntity : IRoomEntity
{
    NativeObjectPool IRoomEntity.NativePool => NativeObjectPool.Interaction;
    bool NativeInitializationPending => false;
    int? NativeReconstructionSlot => null;
    void BindNativeInteractionSlot(int slot) { }
    void ReleaseNativeInteractionSlot() { }
}
