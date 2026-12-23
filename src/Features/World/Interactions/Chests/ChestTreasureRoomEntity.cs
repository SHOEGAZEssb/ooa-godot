namespace Oracles;

// nextToChestTile clears reserved INTERAC $d0. Its first visit loads
// treasureData and the native graphics header, then spawnMode3 owns the rise.
internal sealed class ChestTreasureRoomEntity(ChestTreasureEffect effect, ChestRecord chest,
    OracleRuntimeState memory, Func<bool> textActive, Action<ChestRecord, Player> grant,
    Action<ChestTreasureRoomEntity> retired)
    : RoomEntityAdapter<ChestTreasureEffect>(effect, effect.SetTransitionDrawOffset, NativeObjectPool.Interaction),
        IFixedRoomEntity, INativeInteractionRoomEntity, INativeObjectGraphicsInitialization,
        IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, IRoomEntityLifetime
{
    private int _setup = 2;
    private NativeInteractionState? _state;
    public bool NativeInitializationPending => _setup == 2;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => NativeInitializationPending
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(InteractionId.Treasure, chest.Graphic) : null;
    public bool UpdatesDuringDialogue => true;
    public bool UpdatesDuringRoomEntityFreeze => true;
    public bool Finished { get; private set; }
    internal ChestTreasureEffect Effect => Entity;

    public void BindNativeInteractionSlot(int slot)
    {
        if (slot != 0) throw new InvalidOperationException("The chest owns reserved INTERAC $d0.");
        _state = new(memory, slot);
        _state[0x40] = 1;
        _state[0x41] = InteractionId.Treasure;
        _state[0x42] = chest.TreasureId;
        _state[0x43] = chest.SubId;
        _state.Position = Entity.Position;
    }

    public void ReleaseNativeInteractionSlot()
    {
        _state?.Clear();
        retired(this);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        // state0 loads the record without performing the first rise update.
        if (_setup < 2) frame.Player.SetNativePushAnimationOverride(0x80);
        if (!Entity.Finished)
        {
            if (_setup > 0)
            {
                if (--_setup == 0)
                {
                    Entity.Visible = true;
                    memory.SetField("wDisableLinkCollisionsAndMenu", 1);
                    if (_state is not null)
                    {
                        _state[0x45] = 1;
                        _state[0x46] = ChestTreasureEffect.RiseFrames;
                        _state[0x50] = 0x0a;
                        _state[0x5a] = 0x80;
                    }
                }
                else if (_state is not null)
                {
                    _state[0x40] = 0x81;
                    _state[0x43] = 3;
                    _state[0x44] = 1;
                    _state[0x60] = 0x7f;
                    _state[0x70] = chest.TreasureId;
                    _state[0x42] = chest.Graphic;
                }
                return;
            }
            Entity.Advance(FixedUpdateClock.UpdateDelta);
            if (_state is not null)
            {
                _state.Position = Entity.PrecisePosition;
                _state[0x46] = Entity.RemainingUpdates;
                if (Entity.Finished) _state[0x45] = 2;
            }
            if (Entity.Finished) grant(chest, frame.Player);
            return;
        }
        if (textActive()) return;
        memory.SetField("wDisabledObjects", 0);
        memory.SetField("wDisableLinkCollisionsAndMenu", 0);
        Finished = true;
    }
}
