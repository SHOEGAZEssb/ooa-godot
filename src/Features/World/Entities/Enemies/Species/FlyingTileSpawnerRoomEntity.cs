
namespace Oracles;

/// <summary>
/// The placed subid-$00-$02 form of ENEMY_FLYING_TILE. It owns the original
/// ordered packed-position stream and replaces itself with one active tile at
/// a time without consuming the room-placement RNG again.
/// </summary>
internal sealed partial class FlyingTileSpawnerRoomEntity : Node2D,
    IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IRoomEnemyCounterEntity, INativeEnemyRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization
{
    public bool UpdatesDuringDialogue => _state == FlyingTileSpawnerState.Uninitialized;
    public bool UpdatesDuringRoomEntityFreeze => _state == FlyingTileSpawnerState.Uninitialized;
    private readonly ImportedEnemyDefinition _definition;
    private FlyingTileBehaviorProfile _behavior =>
        FlyingTileBehaviorProfile.For(_definition.AssetRoot);
    private readonly FlyingTileLayout _layout;
    internal ImportedEnemyDefinition Definition => _definition;
    internal int NativeSubId { get; }
    internal int ChildSubId => _layout.ChildSubId;
    internal byte? NativeStandardRandom { get; private set; }
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => _state == FlyingTileSpawnerState.Uninitialized
        ? EnemyDefinitionDatabase.For(_definition.AssetRoot).GraphicsHeader(EnemyId.FlyingTile) : null;
    private readonly bool _countsAsEnemy;
    private readonly OracleRandom _random;
    private FlyingTileSpawnerState _state;
    private int _counter;
    private int _layoutIndex;

    public Node2D Node => this;
    public bool Finished { get; private set; }
    public bool CountsAsEnemy => _countsAsEnemy && !Finished;

    internal FlyingTileSpawnerState State => _state;
    internal int Counter => _counter;
    internal int LayoutIndex => _layoutIndex;

    internal FlyingTileSpawnerRoomEntity(
        int subId,
        ImportedEnemyDefinition definition,
        Vector2 position,
        bool countsAsEnemy,
        OracleRandom random)
    {
        _definition = definition;
        NativeSubId = subId;
        Position = position;
        if (subId < 0 || subId >= _behavior.Layouts.Length)
        {
            throw new ArgumentOutOfRangeException(
                nameof(subId), subId,
                "Missing selected-ROM ENEMY_FLYING_TILE layout.");
        }
        _layout = _behavior.Layouts[subId];
        _countsAsEnemy = countsAsEnemy;
        _random = random;
        _state = FlyingTileSpawnerState.Uninitialized;
        Name = $"FlyingTileSpawner_{subId:x2}";
        Visible = false;
    }

    private void Initialize()
    {
        if (_state != FlyingTileSpawnerState.Uninitialized) return;
        NativeStandardRandom = _random.Next().Value; // enemyStandardUpdate before enemyCode52.
        _state = FlyingTileSpawnerState.Initializing;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished)
            return;

        switch (_state)
        {
            case FlyingTileSpawnerState.Uninitialized:
                Initialize();
                return;

            case FlyingTileSpawnerState.Initializing:
                _counter = _behavior.InitialSpawnWaitFrames;
                _state = FlyingTileSpawnerState.Waiting;
                return;

            case FlyingTileSpawnerState.Waiting:
                _counter--;
                if (_counter != 0)
                    return;
                _counter = _behavior.SpawnWaitFrames;
                byte position = _layout.Positions[_layoutIndex++];
                spawns.Add(new FlyingTileSpawn(
                    _definition,
                    PackedCenter(position),
                    _countsAsEnemy, _layout.ChildSubId));
                if (_layoutIndex == _layout.Positions.Length)
                    Finished = true;
                return;
        }
    }

    public void SetTransitionDrawOffset(Vector2 offset) { }

    private static Vector2 PackedCenter(int packedPosition) => new(
        (packedPosition & 0x0f) * OracleRoomData.MetatileSize + 8,
        ((packedPosition >> 4) & 0x0f) * OracleRoomData.MetatileSize + 8);
}

internal enum FlyingTileSpawnerState
{
    Uninitialized,
    Initializing,
    Waiting
}

internal sealed record FlyingTileSpawn(
    ImportedEnemyDefinition Definition,
    Vector2 Position,
    bool CountsAsEnemy,
    int ChildSubId = 0x80)
    : RoomEntitySpawn(UpdateThisFrame: true);
