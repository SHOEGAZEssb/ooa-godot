namespace Oracle.Core;

/// <summary>Compose imported block placement, stair reveal and a side-view descent for one room visit.</summary>
public sealed class StairPuzzleWalk
{
    private const byte SolvedFlag = 0x80;
    private const int HandoffUpdates = 2;

    private readonly LogicalRoomGround _room;
    private readonly RoomLayout _layout;
    private readonly GroundWalking _walking;
    private readonly IReadOnlyList<BlockPushRule> _blocks;
    private readonly RoomTileState _tiles;
    private readonly PushBlockGround _ground;
    private readonly BlockStairReveal _reveal;
    private readonly Func<BlockStairAdmission> _admitStair;
    private readonly byte _initialFlags;
    private int _handoffUpdates;
    private bool _onEnteredStair;

    public StairPuzzleWalk(LogicalRoomGround room, RoomLayout layout, GroundWalking walking, IReadOnlyList<BlockPushRule> blocks,
        Func<BlockStairAdmission> admitStair, SideViewStairLink passage, WalkingPosition position,
        int facing, byte roomFlags = 0,
        bool enteredOnStair = false, LinkVitality? vitality = null)
    {
        var puzzle = admitStair();
        var stair = puzzle.Rule;
        if (!layout.IsLarge || stair.Room != room.Address.Index || passage.Source != room.Address ||
            passage.SourceTile != stair.Stair || !blocks.Any(block => block.Source == stair.Block))
            throw new ArgumentException("The block, stair and passage must belong to the admitted room.", nameof(admitStair));

        (_room, _layout, _walking, _blocks, Passage, _initialFlags, _onEnteredStair) =
            (room, layout, walking, blocks, passage, roomFlags, enteredOnStair);
        Camera = RoomCamera.CenterAt(position, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight);
        _tiles = new RoomTileState(room.Collision);
        _admitStair = admitStair;
        _ground = new PushBlockGround(walking, _tiles, room.Address.Index, position, facing, blocks, room.Terrain, vitality);
        _reveal = new BlockStairReveal(_tiles, _ground.Blocks, puzzle, (roomFlags & SolvedFlag) != 0);
    }

    public SideViewStairLink Passage { get; }
    public OrdinaryPit Pit => _ground.Pit;
    public LinkVitality Vitality => _ground.Vitality;
    public WalkingPosition Position => _ground.Position;
    public WalkingPosition? BlockPosition => _ground.BlockSprite;
    public RoomCamera Camera { get; private set; }
    public byte Angle => _ground.Angle;
    public byte AdjacentWalls => _ground.Walls;
    public int SourceTile => _reveal.Rule.Block;
    public int StairTile => _reveal.Rule.Stair;
    public WalkingPosition StairPosition => _reveal.Position;
    public bool SourceFloored => _ground.HasMovedFrom(SourceTile);
    public bool BlockPlaced => _ground.SettledFrom(SourceTile);
    public bool StairsVisible => _reveal.Visible;
    public int? PuffFrame => _reveal.PuffFrame;
    public byte RoomFlags => (byte)(_initialFlags | (_reveal.Solved ? SolvedFlag : 0));
    public byte EnemyGate => _reveal.EnemyCount;
    public byte SourceMetatile => _reveal.SourceTile(InitialMetatile(SourceTile));
    public byte StairMetatile => MetatileAt(StairTile);
    public ReadOnlySpan<byte> Collisions => _tiles.Collisions;
    public bool DescentRequested { get; private set; }
    public bool InRewardRoom => _handoffUpdates == HandoffUpdates;
    public LayoutAddress Address => InRewardRoom ? Passage.Destination : Passage.Source;
    public ushort Room => (ushort)(Address.Group << 8 | Address.Index);
    public int Facing => _ground.Facing;

    public byte MetatileAt(int tile) => _tiles.MetatileOr(tile, InitialMetatile(tile));
    private byte InitialMetatile(int tile) => _layout.TileAt(tile & 15, tile >> 4);

    internal StairPuzzleWalk Return(DirectRoomLanding landing)
        => new(_room, _layout, _walking, _blocks, _admitStair, Passage, landing.Position, landing.Facing,
            RoomFlags, enteredOnStair: true, vitality: Vitality);

    /// <summary>Advance Link and the floor blocks, then let the room script and stair consume their results.</summary>
    public void Tick(DPad input)
    {
        if (DescentRequested)
        {
            if (_handoffUpdates < HandoffUpdates && ++_handoffUpdates == HandoffUpdates)
            {
                _ground.Position = Passage.Entrance.Position;
                Camera = RoomCamera.CenterAt(Position, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight);
                _ground.Facing = Passage.Entrance.Facing;
            }
            _ground.Angle = 0xff;
            return;
        }

        _ground.Tick(input);
        if (!_reveal.Restored)
            _reveal.Tick();
        if (!StairAperture.IsOver(Position, (byte)StairTile))
            _onEnteredStair = false;
        if (StairsVisible && !_onEnteredStair && StairAperture.Accepts(Position, (byte)StairTile))
            DescentRequested = true;
        Camera = Camera.Follow(Position, RoomLayout.LargePixelWidth, RoomLayout.LargePixelHeight);
    }
}
