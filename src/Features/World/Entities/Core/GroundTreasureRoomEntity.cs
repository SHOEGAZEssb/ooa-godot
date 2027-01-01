
namespace Oracles;

internal sealed class GroundTreasureRoomEntity(
    GroundTreasurePickup treasure,
    OracleRuntimeState memory, TreasureObjectRecord item, byte? zHigh,
    Func<bool> collectionAllowed,
    Action<GroundTreasurePickup, Player> collected)
    : RoomEntityAdapter<GroundTreasurePickup>(
        treasure, treasure.SetTransitionDrawOffset, NativeObjectPool.Interaction),
        IFixedRoomEntity, IRoomEntityLifetime, INativeInteractionRoomEntity,
        IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
        IScreenTransitionPreloadRoomEntity, IAlwaysUpdateDuringScreenTransitionRoomEntity, INativeObjectGraphicsInitialization,
        IAttachedSparkleParent
{
    int IAttachedSparkleParent.SparkleParentId => InteractionId.Treasure;
    Vector2 IAttachedSparkleParent.SparkleParentPosition => Entity.Position;
    int IAttachedSparkleParent.SparkleParentZHigh => Entity.ZFixed >> 8;

    private NativeInteractionState? _slot;
    private bool _retired;
    public bool Finished => _retired || Entity.Finished || _slot is not null && _slot[0x40]==0;
    public bool NativeInitializationPending => Entity.State==PickupState.Initializing;
    // loadTreasureData replaces the birth treasure index with the selected graphic.
    internal int NativeSubId => NativeInitializationPending ? item.TreasureId : item.Graphic;
    internal int NativeTreasureId => item.TreasureId;
    // GiveGroundTreasure and RequestGroundTreasureDialogue consume this
    // actual imported item and the explicit ring-parameter override.
    internal int NativeGrantParameter => Entity.Record.NativeRingGrantParameter ?? item.Parameter;
    internal int? NativeBirthParameterOverride => _slot is not null && Entity.Record.NativeRingGrantParameter.HasValue
        ? _slot[0x78] : null;
    internal int NativeGrantText => unchecked((byte)item.TextId);
    internal int NativeGrantRoomFlag => Entity.Record.RoomFlagTiming == GroundTreasureRoomFlagTiming.OnActivation ? 8 : 0;
    internal int? NativeEnabled => _slot?[0x40];
    private bool NativeAlwaysUpdates => (NativeEnabled.GetValueOrDefault() & 0x80) != 0;
    internal GroundTreasurePickup Pickup => Entity;
    // loadTreasureData.s overwrites Interaction.subid with the record's graphic before the header lookup.
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => NativeInitializationPending
        ? InteractionGraphicsHeaders.For(OracleAssetPack.ForGame(memory.Game)).Get(InteractionId.Treasure, item.Graphic)
        : null;
    public void BindNativeInteractionSlot(int slot)
    {
        _slot = new(memory, slot);
        _slot[0x40] = 1; _slot[0x41] = 0x60;
        _slot[0x42] = checked((byte)item.TreasureId);
        _slot[0x43] = checked((byte)item.SubId);
        if (Entity.Record.NativeRingGrantParameter is int parameter)
            _slot[0x78] = checked((byte)parameter);
        _slot[0x4b] = (byte)Entity.Record.Y; _slot[0x4d] = (byte)Entity.Record.X;
        // placed obj_DoubleValue writes XY only; objectCreateInteraction copies XYZ highs.
        if(zHigh is byte value) _slot[0x4f] = value;
        Entity.SetNativeBirthZHigh((byte)_slot[0x4f]);
    }
    public void ReleaseNativeInteractionSlot()
    {
        if(!_retired && _slot is not null && _slot[0x41]==0x60 && _slot[0x42]==item.TreasureId)
            _slot.Clear();
        _retired=true;
    }
    bool IUpdatesDuringDialogueRoomEntity.UpdatesDuringDialogue =>
        NativeAlwaysUpdates || Entity.UpdatesDuringDialogue;
    bool IUpdatesDuringRoomEntityFreeze.UpdatesDuringRoomEntityFreeze =>
        NativeAlwaysUpdates || Entity.UpdatesDuringDialogue;

    private void SetAlwaysUpdate()
    {
        if (NativeEnabled is int enabled && enabled != 0 && (enabled & 0x80) == 0)
            _slot![0x40] = (byte)(enabled | 0x80);
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.InitializeGraphicsState();
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {
        if (NativeAlwaysUpdates || Entity.UpdatesDuringDialogue) AdvanceTreasure(frame.Player);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.State == PickupState.Spawning && Entity.Record.SpawnMode == TreasureSpawnMode.FromScreenTop)
        {
            // @spawnMode2 checks contact before gravity, and only after
            // the initialization visit has entered substate $02.
            if (Entity.SpawnSubstate != 2 || !TryCollect(frame.Player))
                AdvanceTreasure(frame.Player);
            return;
        }

        // buried treasure jumps to @gotoState2 on landing and tests contact on the next visit.
        bool touchAllowed = Entity.State == PickupState.Waiting
            ? (memory.ReadField("wScrollMode") & 1) != 0
            : Entity.Record.SpawnMode != TreasureSpawnMode.Buried;
        if (Entity.Record.SpawnMode == TreasureSpawnMode.FromUnderwater && NativeInitializationPending)
            touchAllowed = false;
        AdvanceTreasure(frame.Player);
        if (touchAllowed) TryCollect(frame.Player);
    }

    private bool TryCollect(Player player)
    {
        if (!Entity.TryCollectNativeGrant() && (!collectionAllowed() || !Entity.TryCollect(player)))
            return false;
        // treasure.s:@gotoState3,@gotoStateAndAlwaysUpdate sets bit 7
        // after the successful contact/grant, including grab-mode-zero items.
        SetAlwaysUpdate();
        collected(Entity, player);
        return true;
    }

    private void AdvanceTreasure(Player player)
    {
        var previous = Entity.State;
        Entity.UpdateFrame(player);
        // Both landing handlers enter @gotoState2. Mode $06 enters
        // @m6State0's retained wait before the delayed reward is granted.
        if (previous == PickupState.Spawning && Entity.State == PickupState.Waiting &&
            Entity.Record.SpawnMode is TreasureSpawnMode.FromScreenTop or TreasureSpawnMode.Buried ||
            Entity.Record.SpawnMode == TreasureSpawnMode.FromChestB && Entity.SpawnSubstate != 0)
            SetAlwaysUpdate();
        if (!Entity.TryCollectDelayedReward()) return;
        collected(Entity, player);
        Entity.PresentDelayedReward(player);
    }
}
