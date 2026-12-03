namespace Oracle.Core;

/// <summary>Native block and stair trigger in the past Maku Road room $0409.</summary>
public sealed class MakuPushWalk
{
    public const int SourceTile = 0x2a;
    public const int DestinationTile = 0x2b;
    public const int StairTile = 0x1a;
    private const int ReleaseEnemyGateAt = 30;
    private const int MarkRoomSolvedAt = 32;
    private const int FirstPuffAt = 34;
    private const int PublishStairsAt = 49;
    public const int PuffTicks = 19;
    private static readonly WalkingPosition Arrival = new(0x9600, 0x2800);

    private readonly RoomTileState _tiles;
    private readonly PushBlockGround _ground;
    private int _roomUpdates;
    private int _sincePush = -1;
    private int _handoffUpdates;
    private readonly bool _stairsAlreadyOpen;
    private bool _onEnteredStair;

    public MakuPushWalk(GroundWalking walking, RoomCollision room, RoomTerrain terrain, WalkingPosition? start = null,
        bool returnedFromReward = false)
    {
        var position = start ?? Arrival;
        Camera = RoomCamera.CenterAt(position, MakuPathWalk.Width, MakuPathWalk.Height);
        _tiles = new RoomTileState(room);
        _stairsAlreadyOpen = _onEnteredStair = returnedFromReward;
        if (_stairsAlreadyOpen)
            _tiles.Replace(StairTile, 0x45, 0);
        _ground = new PushBlockGround(walking, _tiles, roomIndex: 9, position, facing: 1,
            new BlockPushRule(SourceTile, ScreenEdge.Right, Floor: 0xa0, Settled: 0x1d), terrain);
    }

    public OrdinaryPit Pit => _ground.Pit;
    public LinkVitality Vitality => _ground.Vitality;
    public WalkingPosition Position => _ground.Position;
    public WalkingPosition? BlockPosition => _ground.BlockSprite;
    public RoomCamera Camera { get; private set; }
    public byte Angle => _ground.Angle;
    public byte AdjacentWalls => _ground.Walls;
    public bool SourceFloored => _ground.HasMoved;
    public bool BlockPlaced => _ground.BlockPlaced;
    public bool StairsVisible => _stairsAlreadyOpen || _sincePush >= PublishStairsAt;
    public int? PuffFrame => _sincePush is >= FirstPuffAt and < FirstPuffAt + PuffTicks ? _sincePush - FirstPuffAt : null;
    public byte RoomFlags => _stairsAlreadyOpen || _sincePush >= MarkRoomSolvedAt ? (byte)0x90 : (byte)0x10;
    public byte EnemyGate => !_stairsAlreadyOpen && _roomUpdates > 0 && _sincePush < ReleaseEnemyGateAt ? (byte)1 : (byte)0;
    public byte SourceMetatile => _tiles.MetatileOr(SourceTile, _roomUpdates == 1 ? (byte)0x1d : (byte)0x19);
    public byte DestinationMetatile => _tiles.MetatileOr(DestinationTile, 0xa2);
    public byte StairMetatile => _tiles.MetatileOr(StairTile, 0x43);
    public ReadOnlySpan<byte> Collisions => _tiles.Collisions;
    public bool DescentRequested { get; private set; }
    public bool InRewardRoom => _handoffUpdates == 2;
    public ushort Room => InRewardRoom ? (ushort)0x0605 : (ushort)0x0409;
    public int Facing => _ground.Facing;

    /// <summary>Advance Link, the original one-way pushblock, then its room script.</summary>
    public void Tick(DPad input)
    {
        if (DescentRequested)
        {
            if (_handoffUpdates < 2 && ++_handoffUpdates == 2)
            {
                _ground.Position = new WalkingPosition(0x2800, 0x0800);
                Camera = RoomCamera.CenterAt(Position, MakuPathWalk.Width, MakuPathWalk.Height);
                _ground.Facing = 2;
            }
            _ground.Angle = 0xff;
            return;
        }
        _roomUpdates++;
        _ground.Tick(input);

        // These are this room's script delays, not part of moving a block.
        if (!_stairsAlreadyOpen && _ground.HasMoved && _sincePush < FirstPuffAt + PuffTicks && ++_sincePush == PublishStairsAt)
            _tiles.Replace(StairTile, 0x45, 0);

        if (!OnStairTile(Position))
            _onEnteredStair = false;
        if (StairsVisible && !_onEnteredStair && OnStairEntrance(Position))
            DescentRequested = true;
        Camera = Camera.Follow(Position, MakuPathWalk.Width, MakuPathWalk.Height);
    }

    private static bool OnStairTile(WalkingPosition position)
        => RoomTerrain.TileAt(position, yOffset: 4) == StairTile;

    private static bool OnStairEntrance(WalkingPosition position)
    {
        var y = (position.Y >> 8) + 4;
        var x = position.X >> 8;
        return OnStairTile(position) &&
            (y & 15) is >= 4 and <= 13 && (x & 15) is >= 4 and <= 13;
    }

}
