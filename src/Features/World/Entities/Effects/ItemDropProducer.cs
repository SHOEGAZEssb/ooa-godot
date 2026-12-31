
namespace Oracles;

/// <summary>
/// ENEMY_ITEM_DROP_PRODUCER ($59), placed directly or by object opcode $fa. It is
/// invisible, captures its metatile on the first update, and
/// creates PART_ITEM_DROP only after that tile changes.
/// </summary>
public partial class ItemDropProducer : Node2D
{
    private OracleRoomData _room = null!;
    private OracleSaveData? _save;
    private InventoryState? _inventory;
    private OracleRandom _random = null!;
    private ItemDropDatabase _drops = null!;
    internal int SubId { get; private set; }
    // Room placement is grounded. The actual producer height is copied
    // to the spawned item by the native objectCopyPosition high-byte path.
    internal int ZFixed { get; set; }
    private byte _initialTile;
    private Func<RoomEntitySpawn, bool> _tryCreatePart = null!;

    internal bool Initialized { get; private set; }
    internal byte? NativeCapturedTile => Initialized ? _initialTile : null;
    internal byte? NativeStandardRandom { get; private set; }
    internal bool Finished { get; private set; }
    internal bool SpawnedDrop { get; private set; }
    // enemyCode59 never reads or writes counter1 before enemyDelete clears
    // the page, so inherited fireball-shooter residue is inert here.
    internal int Counter1 { get; set; }

    internal void Initialize(
        int subId,
        Vector2 position,
        OracleRoomData room,
        InventoryState? inventory,
        OracleSaveData? save,
        OracleRandom random, Func<RoomEntitySpawn, bool> tryCreatePart)
    {
        _tryCreatePart = tryCreatePart;
        SubId = subId;
        Position = position;
        ZFixed = 0;
        _room = room;
        _drops = ItemDropDatabase.For(room.AssetRoot);
        _inventory = inventory;
        _save = save;
        _random = random;
        Visible = false;
    }

    internal void UpdateFrame()
    {
        if (Finished)
            return;
        if (!Initialized)
        {
            CaptureInitialTile();
            return;
        }
        if (_room.GetMetatile(Position) == _initialTile)
            return;

        if (_drops.ResolveAvailableDrop(SubId, _inventory, _save) is int subId)
        {
            var spawn = new ItemDropSpawn(subId, OracleObjectMath.ToPixelPosition(Position),
                UpdateThisFrame: true, ZHigh: ZFixed >> 8, AllocatedByGetFreePartSlot: true);
            // enemyCode59 retries getFreePartSlot while the tile is changed.
            if (!_tryCreatePart(spawn)) return;
            SpawnedDrop = true;
        }
        Finished = true;
    }

    internal ScreenTransitionPresentation PrepareForScreenTransition()
    {
        if (!Initialized)
            CaptureInitialTile();
        return ScreenTransitionPresentation.Hidden;
    }

    private void CaptureInitialTile()
    {
        // ENEMY$59 still passes enemyStandardUpdate's state0 initializer,
        // including its shared var3d RNG draw, before capturing the tile.
        NativeStandardRandom = _random.Next().Value;
        _initialTile = _room.GetMetatile(Position);
        Initialized = true;
    }
}
