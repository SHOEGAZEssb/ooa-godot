namespace Oracles;

// nextToChestTile clears reserved INTERAC $d0. Its first visit loads
// treasureData and the native graphics header, then spawnMode3 owns the rise.
internal sealed class ChestTreasureRoomEntity(ChestTreasureEffect effect, ChestRecord chest,
    OracleRuntimeState memory, Func<bool> textActive, Action<ChestRecord, Player> grant,
    Action<ChestTreasureRoomEntity> retired, Action<int> soundRequested, bool scripted)
    : RoomEntityAdapter<ChestTreasureEffect>(effect, effect.SetTransitionDrawOffset, NativeObjectPool.Interaction),
        IFixedRoomEntity, INativeInteractionRoomEntity, INativeObjectGraphicsInitialization,
        IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, IRoomEntityLifetime
{
    private int _setup = 2;
    private int _spawnMode, _delayedSubstate, _delayedCounter;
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
        // nextToChestTile sets always-update at allocation. INTERAC $62 waits for spawnMode3.
        _state[0x40] = scripted ? 1 : 0x81;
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
        if (_setup < 2 && _spawnMode != TreasureSpawnMode.FromChestB) frame.Player.SetNativePushAnimationOverride(0x80);
        if (!Entity.Finished)
        {
            if (_setup > 0)
            {
                if (--_setup == 0)
                {
                    if (_state is not null) _state[0x40] |= 0x80;
                    if (_spawnMode == TreasureSpawnMode.FromChestB)
                    {
                        AdvanceDelayedReward(frame.Player);
                        return;
                    }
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
                    var item = TreasureDatabase.For(AssetRoot).GetObject(chest.TreasureId, chest.SubId);
                    _state[0x44] = 1;
                    _state[0x60] = 0x7f;
                    _state[0x70] = chest.TreasureId;
                    // interactionLoadTreasureData consumes but does not replace var03.
                    // The imported flags drive the source spawn/collection/grant policy.
                    _spawnMode = (item.NativeFlags >> 4) & 7;
                    _state[0x71] = _spawnMode;
                    _state[0x72] = item.NativeFlags & 7;
                    _state[0x73] = item.NativeFlags & 8;
                    _state[0x74] = item.Parameter;
                    _state[0x75] = item.TextId;
                    _state[0x42] = chest.Graphic;
                }
                return;
            }
            if (_spawnMode == TreasureSpawnMode.FromChestB)
            {
                AdvanceDelayedReward(frame.Player);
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

    private void AdvanceDelayedReward(Player player)
    {
        TreasureSpawnMode.AdvanceDelayedChestWait(memory, ref _delayedSubstate, ref _delayedCounter);
        if (_state is { } state)
        {
            state[0x45] = _delayedSubstate;
            state[0x46] = _delayedCounter;
        }
        if (_delayedCounter != 0) return;
        _delayedSubstate = 2;
        grant(chest, player);
        var position = TreasureSpawnMode.BeginDelayedChestHold(player);
        Entity.PresentHeldReward(position);
        if (_state is { } held)
        {
            held[0x45] = 2;
            held.Position = position;
            held[0x5a] = 0x80;
        }
        // @m6State1 calls @setLinkAnimationAndDeleteIfTextClosed, then
        // requests SND_GETITEM again; the grant already requests the first.
        soundRequested(SoundId.SndGetItem);
    }
}
