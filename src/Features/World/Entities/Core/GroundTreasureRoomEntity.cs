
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

    private int _address;
    private bool _retired;
    public bool Finished => _retired || Entity.Finished || _address!=0 && memory.ReadWramByte(_address)==0;
    public bool NativeInitializationPending => Entity.State==PickupState.Initializing;
    // loadTreasureData replaces the birth treasure index with the selected graphic.
    internal int NativeSubId => NativeInitializationPending ? item.TreasureId : item.Graphic;
    internal int NativeTreasureId => item.TreasureId;
    // GiveGroundTreasure and RequestGroundTreasureDialogue consume this
    // actual imported item and the explicit ring-parameter override.
    internal int NativeGrantParameter => Entity.Record.NativeRingGrantParameter ?? item.Parameter;
    internal int? NativeBirthParameterOverride => _address != 0 && Entity.Record.NativeRingGrantParameter.HasValue
        ? memory.ReadWramByte(_address + 0x38) : null;
    internal int NativeGrantText => unchecked((byte)item.TextId);
    internal int NativeGrantRoomFlag => Entity.Record.RoomFlagTiming == GroundTreasureRoomFlagTiming.OnActivation ? 8 : 0;
    internal int? NativeEnabled => _address == 0 ? null : memory.ReadWramByte(_address);
    private bool NativeAlwaysUpdates => (NativeEnabled.GetValueOrDefault() & 0x80) != 0;
    internal GroundTreasurePickup Pickup => Entity;
    // loadTreasureData.s overwrites Interaction.subid with the record's graphic before the header lookup.
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => NativeInitializationPending
        ? InteractionGraphicsHeaders.For(OracleAssetPack.ForGame(memory.Game)).Get(InteractionId.Treasure, item.Graphic)
        : null;
    public void BindNativeInteractionSlot(int slot)
    {
        _address=((0xd0+slot)<<8)|0x40;
        memory.SetWramByte(_address,1); memory.SetWramByte(_address+1,0x60);
        memory.SetWramByte(_address+2,checked((byte)item.TreasureId));
        memory.SetWramByte(_address+3,checked((byte)item.SubId));
        if (Entity.Record.NativeRingGrantParameter is int parameter)
            memory.SetWramByte(_address+0x38, checked((byte)parameter));
        memory.SetWramByte(_address+0x0b,(byte)Entity.Record.Y); memory.SetWramByte(_address+0x0d,(byte)Entity.Record.X);
        // placed obj_DoubleValue writes XY only; objectCreateInteraction copies XYZ highs.
        if(zHigh is byte value) memory.SetWramByte(_address+0x0f,value);
        Entity.SetNativeBirthZHigh(memory.ReadWramByte(_address+0x0f));
    }
    public void ReleaseNativeInteractionSlot()
    {
        if(!_retired && _address!=0 && memory.ReadWramByte(_address+1)==0x60 && memory.ReadWramByte(_address+2)==item.TreasureId)
            for(int offset=0;offset<64;offset++) memory.SetWramByte(_address+offset,0);
        _retired=true;
    }
    bool IUpdatesDuringDialogueRoomEntity.UpdatesDuringDialogue =>
        NativeAlwaysUpdates || Entity.UpdatesDuringDialogue;
    bool IUpdatesDuringRoomEntityFreeze.UpdatesDuringRoomEntityFreeze =>
        NativeAlwaysUpdates || Entity.UpdatesDuringDialogue;

    private void SetAlwaysUpdate()
    {
        if (NativeEnabled is int enabled && enabled != 0 && (enabled & 0x80) == 0)
            memory.SetWramByte(_address, (byte)(enabled | 0x80));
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
