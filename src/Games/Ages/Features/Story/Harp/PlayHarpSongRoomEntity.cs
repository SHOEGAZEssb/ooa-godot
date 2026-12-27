namespace Oracles;

// shared INTERAC_PLAY_HARP_SONG $c5:$00-$02. The source slot owns the
// animation cadence and signals completion to its requesting script.
internal sealed class PlayHarpSongRoomEntity(RoomEventContext context, int subId, HarpOfAgesEventRecord data)
    : IRoomEntity, INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime
{
    private NativeInteractionState _state = null!;
    private bool _retired;
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public Node2D Node { get; } = new() { Name = "PlayHarpSong", Visible = false };
    public bool Finished => _retired;
    internal int NotesSpawned { get; private set; }
    public bool NativeInitializationPending => !Finished && (_state is null || _state[0x44] == 0);

    public void BindNativeInteractionSlot(int slot)
    {
        if (subId is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(subId));
        _state = new(context.Entities.RuntimeState, slot);
        _state.Clear();
        _state[0x40] = 1;
        _state[0x41] = AgesInteractionId.PlayHarpSong;
        _state[0x42] = subId;
    }

    public void ReleaseNativeInteractionSlot()
    {
        if (!_retired) _state.Clear();
        _retired = true;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        int state = _state[0x44];
        if (state == 0)
        {
            context.Player.RequestNativeState08Control(this);
            _state.Position = OracleObjectMath.ToPixelPosition(context.Player.Position);
            _state[0x4f] = context.Player.ObjectZHigh;
            _state[0x46] = data.SongInitialDelay;
            _state[0x44] = 1;
            return;
        }
        if (state == 1)
        {
            if (--_state[0x46] != 0) return;
            _state[0x46] = data.SongPhaseFrames;
            _state[0x44] = 2;
            context.Entities.RuntimeState.SetField("wcc50", Player.NativeHarpSongAnimation);
            context.Player.BeginHarpPose();
            context.Sound.PlaySound(subId switch
            {
                0 => data.SongSound,
                1 => SoundId.SndTuneOfCurrents,
                _ => SoundId.SndTuneOfAges
            });
            return;
        }
        if (state == 2 + data.SongPhases)
        {
            var memory = context.Entities.RuntimeState;
            memory.SetField("wTmpcfc0", (byte)(memory.ReadField("wTmpcfc0") | 0x80));
            memory.SetField("wcc50", 0x10);
            context.Player.EndHarpPose();
            ReleaseNativeInteractionSlot();
            return;
        }

        if ((frame.Counter & 0x1f) == 0)
        {
            bool left = (state & 1) == 0;
            if (FloatingMusicNoteRoomEntity.Spawn(context.Entities,
                _state.Position + new Vector2(left ? -8 : 8, -8), left, zHigh: _state[0x4f]) is not null) NotesSpawned++;
        }
        context.Player.AdvanceHarpPose();
        if (--_state[0x46] != 0) return;
        _state[0x46] = data.SongPhaseFrames;
        _state[0x44] = state + 1;
    }

    public void SetTransitionDrawOffset(Vector2 offset) { }
}
