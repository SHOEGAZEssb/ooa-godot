namespace Oracles;

// INTERAC_97:$00 emits ordinary INTERAC_PUFF children from a fixed point.
// Its own native slot owns both timers and the three random draws per puff.
internal sealed class DustPuffEmitterRoomEntity(RoomEntityManager owner, Vector2 position, int duration, int interval)
    : RoomEntityAdapter<Node2D>(new Node2D { Name = "DustPuffEmitter", Visible = false },
        static _ => { }, NativeObjectPool.Interaction), INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime
{
    private NativeInteractionState _state = null!;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && _state[0x44] == 0;
    internal int Counter => _state[0x46];

    public void BindNativeInteractionSlot(int slot)
    {
        _state = new(owner.RuntimeState, slot);
        _state.Clear();
        _state[0x40] = 1;
        _state[0x41] = 0x97;
        _state.Position = position;
    }

    public void ReleaseNativeInteractionSlot() => _state.Clear();

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        if (_state[0x44] == 0)
        {
            _state[0x44] = 1;
            _state[0x46] = duration;
            _state[0x47] = 1;
            return;
        }
        if (--_state[0x46] == 0) { Finished = true; return; }
        if (--_state[0x47] != 0) return;
        _ = owner.NextRandomValue() & 3;
        _state[0x47] = interval;
        int x = (owner.NextRandomValue() & 0x1f) - 0x10;
        int y = (owner.NextRandomValue() & 7) - 4;
        owner.TryCreateInteraction(new PuzzlePuffSpawn(_state.Position + new Vector2(x, y), SoundId.SndPoof));
    }
}
