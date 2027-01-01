namespace Oracles;

// PART $0a:$04. The first state-one visit falls through immediately, then
// the shared cracked-floor writer preserves the original item and tile queues.
internal sealed class AncientRuinsFloorTrap(RoomEntityManager owner, RoomSession rooms)
    : IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime
{
    private static readonly (int Delay, byte Position)[] Pattern = GeneratedTable.Load(
        SeasonsGameContent.AssetRoot + "objects/ancient_ruins_floortrap.tsv",
        new("Ancient Ruins cracked-floor sequence", GeneratedTableKeySemantics.Unique,
            ["delay", "position"], ["position"], headerRequired: true)).Rows
        .Select(row => (row.UnsignedDecimal(0), (byte)row.HexByte(1))).ToArray();
    private int _index, _counter;
    private byte _position;
    private bool _initialized;
    public bool Finished { get; private set; }
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        if (!_initialized) { _initialized = true; NextTile(); }
        if (Finished) return;
        owner.BeginScreenShake(60);
        if (_counter != 0 && --_counter != 0) return;
        owner.BreakCrackedFloor(rooms, _position, 0xf4);
        NextTile();
    }
    private void NextTile()
    {
        if (_index == Pattern.Length) { Finished = true; return; }
        (_counter, _position) = Pattern[_index++];
    }
}
