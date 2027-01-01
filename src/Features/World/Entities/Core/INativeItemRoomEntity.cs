namespace Oracles;

internal interface INativeItemRoomEntity : IRoomEntity
{
    int NativeItemId { get; }
    /// <summary>Allows state zero to run during a scroll even when later item updates are frozen.</summary>
    bool NativeInitializationPending { get; }
    int? NativeReconstructionSlot => null;
    void BindNativeItemSlot(int page);
    void ReleaseNativeItemSlot();
    /// <summary>Runs after rider and held-object copies, independently of the main item update gate.</summary>
    void UpdateItemPost();
}

// companionCreateWeaponItem reserves ITEM $d6 independently of dynamic $d7-$db.
internal interface ICompanionWeaponRoomEntity : IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime
{
    bool InitializationPending { get; }
}
