
namespace Oracles;

/// <summary>Spawner form of ENEMY_ARMOS $1d with bit 7 of subid clear.</summary>
internal sealed partial class ArmosSpawnerRoomEntity : Node2D,
    INativeEnemyRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IRoomEnemyCounterEntity,
    IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, INativeObjectGraphicsInitialization
{
    private readonly OracleRoomData _room;
    private readonly bool _blue;
    private readonly int _sourceTile;
    private readonly int _replacementTile;
    private readonly OracleRandom _random;
    private readonly System.Func<int, bool> _slotsAvailable;
    internal int SubId => _blue ? 1 : 0;
    internal int State { get; private set; }
    public bool UpdatesDuringDialogue => State == 0;
    public bool UpdatesDuringRoomEntityFreeze => State == 0;
    private ArmosBehaviorProfile _behavior => ArmosBehaviorProfile.For(_room.AssetRoot);
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => State == 0 ? EnemyDefinitionDatabase.For(_room.AssetRoot).GraphicsHeader(EnemyId.Armos) : null;

    public Node2D Node => this;
    public bool Finished { get; private set; }
    public bool CountsAsEnemy => !Finished;

    internal ArmosSpawnerRoomEntity(
        OracleRoomData room,
        int sourceTile,
        int replacementTile, OracleRandom random, System.Func<int, bool> slotsAvailable, bool blue = false)
    {
        Visible = false;
        _room = room;
        _blue = blue;
        _sourceTile = sourceTile;
        _replacementTile = replacementTile;
        _random = random;
        _slotsAvailable = slotsAvailable;
        Name = $"ArmosSpawner_{sourceTile:x2}_{replacementTile:x2}";
    }

    private void InitializeState()
    {
        _random.Next(); // enemyStandardUpdate before armos_uninitialized.
        State = 1;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (State == 0) InitializeState();
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished)
            return;
        if (State == 0)
        {
            InitializeState();
            return;
        }
        int requested = 0;
        for (int y = 0; y < _room.HeightInTiles; y++)
        for (int x = 0; x < _room.WidthInTiles; x++)
        {
            Vector2 center = new(
                x * OracleRoomData.MetatileSize + 8,
                y * OracleRoomData.MetatileSize + 8);
            if (_room.GetMetatile(center) != _sourceTile)
                continue;
            if (!_slotsAvailable(requested + 1)) continue;
            requested++;
            spawns.Add(new ArmosSpawn(
                new Vector2(
                    x * OracleRoomData.MetatileSize + _behavior.SpawnXOffset,
                    y * OracleRoomData.MetatileSize + _behavior.SpawnYOffset),
                _replacementTile, _blue));
        }
        if (_blue)
            for (int i = 0; i < 16; i++) frame.Player.Inventory.RuntimeState.SetWramByte(ArmosCharacter.KillOrder + i, 0);
        Finished = true;
    }

    public void SetTransitionDrawOffset(Vector2 offset) { }
}


internal sealed record ArmosSpawn(Vector2 Position, int ReplacementTile, bool Blue = false)
    : RoomEntitySpawn(UpdateThisFrame: true);

internal sealed record ArmosSpawnerSpawn(int SourceTile, int ReplacementTile, bool Blue = false)
    : RoomEntitySpawn(UpdateThisFrame: true);
