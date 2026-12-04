namespace Oracle.Core;

/// <summary>Native direction and replacement data keyed by a floor-block metatile.</summary>
public readonly record struct FloorBlockTile(byte Metatile, DPad Allowed, byte Floor, byte Settled);

/// <summary>Source tile, allowed directions, and metatiles published by a one-tile floor push.</summary>
public readonly record struct BlockPushRule(int Source, DPad Allowed, byte Floor, byte Settled, byte? Metatile = null)
{
    internal bool Repeatable => Metatile == Settled;

    public BlockPushRule(int source, ScreenEdge direction, byte Floor, byte Settled)
        : this(source, Button(direction), Floor, Settled) { }

    public static DPad Button(ScreenEdge direction) => direction switch
    {
        ScreenEdge.Up => DPad.Up,
        ScreenEdge.Right => DPad.Right,
        ScreenEdge.Down => DPad.Down,
        ScreenEdge.Left => DPad.Left,
        _ => throw new ArgumentOutOfRangeException(nameof(direction)),
    };

    public int DestinationFor(ScreenEdge direction) => Source + (direction switch
    {
        ScreenEdge.Up => -16,
        ScreenEdge.Right => 1,
        ScreenEdge.Down => 16,
        ScreenEdge.Left => -1,
        _ => throw new ArgumentOutOfRangeException(nameof(direction)),
    });
}

/// <summary>A one-tile floor block with original ground push timing, independent of room scripts.</summary>
internal sealed class PushBlock(BlockPushRule rule, RoomTileState room, RoomTerrain? terrain,
    Func<int, (byte Tile, byte Collision)?>? originalFloor = null,
    Func<byte, bool>? isWater = null, Action<WalkingPosition>? splash = null)
{
    private const int HoldUpdates = 20;
    private const int SlideUpdates = 32;
    private const int Speed = 0x80;
    private const int ActorSeparation = 12;

    private static (byte Walls, int X, int Y, int FaceX, int FaceY) Forward(ScreenEdge direction) => direction switch
    {
        ScreenEdge.Up => (0xc0, 0, -1, 0, -4),
        ScreenEdge.Right => (3, 1, 0, 7, 0),
        ScreenEdge.Down => (0x30, 0, 1, 0, 8),
        ScreenEdge.Left => (0x0c, -1, 0, -8, 0),
        _ => throw new ArgumentOutOfRangeException(nameof(direction)),
    };

    private ScreenEdge? _contact;
    private ScreenEdge _travel;
    private DirectionHold _hold = new(HoldUpdates);
    private int _slid;
    private int _cell = rule.Source;
    private bool _hasMoved;
    private bool _fell;

    public int Source => rule.Source;
    public byte? Metatile => rule.Metatile;
    public bool HasMoved => _hasMoved;
    public bool Settled => _slid == SlideUpdates;
    public WalkingPosition? Sprite => _slid is > 0 and < SlideUpdates ? AtStep(_slid) : null;

    /// <summary>Consume the last contact sample, update the block, and resolve this tick's overlap with Link.</summary>
    public WalkingPosition Tick(WalkingPosition before, WalkingPosition moved, DPad buttons, byte angle, int facing, byte walls)
    {
        if (_fell || Settled && !rule.Repeatable)
            return moved;
        if (Sprite is null)
        {
            var direction = (ScreenEdge)facing;
            var forward = Forward(direction);
            var prior = _contact;
            _contact = (rule.Allowed & buttons & BlockPushRule.Button(direction)) != 0 &&
                (walls & forward.Walls) == forward.Walls ? direction : null;

            // The held count belongs to one face; changing faces must reprime it.
            var pressure = prior is { } face && angle == (byte)((int)face << 3) && AtFace(before, face) ? prior : null;
            if (!_hold.Advance(pressure))
                return moved;
            _hold.Reset();
            _travel = pressure!.Value;
            var destination = Destination;
            if ((uint)destination >= room.Collisions.Length || (room.Collisions[destination] & 15) != 0)
                return moved;
            var uncovered = rule.Repeatable && originalFloor?.Invoke(_cell) is { } original &&
                (original.Collision == 0 || original.Collision >= 16) ? original : (rule.Floor, (byte)0);
            room.Replace(_cell, uncovered.Item1, uncovered.Item2);
            if (rule.Repeatable)
                _contact = null;
            _hasMoved = true;
            _slid = 0;
        }

        ++_slid;
        var actor = AtStep(_slid);
        var separated = ContactGeometry.Separate(actor, moved, ActorSeparation, ActorSeparation);
        if (Settled)
        {
            _cell = Destination;
            // The original moving actor disappears into a pit instead of leaving a solid tile.
            var water = isWater?.Invoke(room.MetatileOr(_cell, originalFloor?.Invoke(_cell)?.Tile ?? 0)) == true;
            _fell = water || terrain?.At(_cell) == LinkTerrain.Pit;
            if (water)
                splash?.Invoke(actor);
            else if (!_fell)
                room.Replace(_cell, rule.Settled, 15);
        }
        return separated;
    }

    private int Destination => _cell + rule.DestinationFor(_travel) - rule.Source;

    private bool AtFace(WalkingPosition link, ScreenEdge direction)
    {
        var x = link.X >> 8;
        var y = link.Y >> 8;
        var offsets = Forward(direction);
        var tile = (((y + offsets.FaceY) & 0xf0) | ((x + offsets.FaceX) >> 4));
        // The native probe only rejects a corner: either axis can be centered.
        return tile == _cell && ((x & 15) is >= 3 and <= 13 || (y & 15) is >= 3 and <= 13);
    }

    private WalkingPosition AtStep(int step)
    {
        var forward = Forward(_travel);
        var x = ((_cell & 15) * 16 + 8) * 256 + forward.X * step * Speed;
        // The native actor sits two pixels above the center of the metatile.
        var y = ((_cell >> 4) * 16 + 6) * 256 + forward.Y * step * Speed;
        return new((ushort)x, (ushort)y);
    }

}
