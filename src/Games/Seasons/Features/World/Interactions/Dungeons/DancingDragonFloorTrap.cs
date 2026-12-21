namespace Oracles;

// interactionCodec5 uses a fixed chest position and the interaction coordinates for the puff.
internal sealed partial class DancingDragonFloorTrap(RoomEntityManager owner, RoomSession rooms,
    CommonRoomEntityFactory common, OracleRoomData room, NativeObjectInstruction source, byte[] pattern)
    : Node2D, IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime
{
    private const byte ChestPosition = 0x2c, BlankHole = 0xf4;
    private const int InitialDelay = 16, FirstInterval = 32, MinimumInterval = 8;
    private int _index, _counter, _interval = FirstInterval;
    private bool _initialized;
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public Node2D Node => this;
    public bool Finished { get; private set; }
    public void SetTransitionDrawOffset(Vector2 offset) { }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized)
        {
            _initialized = true;
            Finished = rooms.SaveData.HasRoomFlag(room.Group, room.Id, OracleSaveData.RoomFlagItem);
            return;
        }
        if (_counter == 0)
        {
            if (owner.ActiveTriggers == 0) return;
            common.SetPuzzleTile(room, ChestPosition, ChestDatabase.ClosedTile);
            owner.TryCreatePuzzlePuff(new(source.X, source.Y));
            owner.OnSoundRequested(SoundId.SndSolvePuzzle);
            _counter = InitialDelay;
            return;
        }
        if ((owner.FrameCounter & 1) != 0 || --_counter != 0) return;
        _counter = _interval;
        _interval = Math.Max(MinimumInterval, _interval >> 1);
        if (_index == pattern.Length) { Finished = true; return; }
        owner.BreakCrackedFloor(rooms, pattern[_index++], BlankHole);
    }
}
