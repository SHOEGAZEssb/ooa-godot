namespace Oracle.Core;

/// <summary>Native direction and replacement data keyed by a floor-block metatile.</summary>
public readonly record struct FloorBlockTile(byte Metatile, DPad Allowed, byte Floor, byte Settled);

/// <summary>Source tile, allowed directions, and metatiles published by a one-tile floor push.</summary>
public readonly record struct BlockPushRule(int Source, DPad Allowed, byte Floor, byte Settled)
{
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
internal sealed class PushBlock(BlockPushRule rule, RoomTileState room, RoomTerrain? terrain)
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
    private ScreenEdge? _pressure;
    private ScreenEdge _travel;
    private int _held;
    private int _slid;

    public int Source => rule.Source;
    public bool HasMoved => _slid != 0;
    public bool Settled => _slid == SlideUpdates;
    public WalkingPosition? Sprite => HasMoved && !Settled ? AtStep(_slid) : null;

    /// <summary>Consume the last contact sample, update the block, and resolve this tick's overlap with Link.</summary>
    public WalkingPosition Tick(WalkingPosition before, WalkingPosition moved, DPad buttons, byte angle, int facing, byte walls)
    {
        if (Settled)
            return moved;
        if (!HasMoved)
        {
            var direction = (ScreenEdge)facing;
            var forward = Forward(direction);
            var prior = _contact;
            _contact = (rule.Allowed & buttons & BlockPushRule.Button(direction)) != 0 &&
                (walls & forward.Walls) == forward.Walls ? direction : null;

            // The held count belongs to one face; changing faces must reprime it.
            var pressure = prior is { } face && angle == (byte)((int)face << 3) && AtFace(before, face) ? prior : null;
            _held = pressure is null ? 0 : pressure == _pressure ? _held + 1 : 1;
            _pressure = pressure;
            if (_held != HoldUpdates)
                return moved;
            _held = 0;
            _travel = pressure!.Value;
            var destination = rule.DestinationFor(_travel);
            if ((uint)destination >= room.Collisions.Length || (room.Collisions[destination] & 15) != 0)
                return moved;
            room.Replace(rule.Source, rule.Floor, 0);
        }

        ++_slid;
        var separated = SeparateLink(moved, AtStep(_slid));
        if (Settled)
        {
            var destination = rule.DestinationFor(_travel);
            // The original moving actor disappears into a pit instead of leaving a solid tile.
            if (terrain?.At(destination) != LinkTerrain.Pit)
                room.Replace(destination, rule.Settled, 15);
        }
        return separated;
    }

    private bool AtFace(WalkingPosition link, ScreenEdge direction)
    {
        var x = link.X >> 8;
        var y = link.Y >> 8;
        var offsets = Forward(direction);
        var tile = (((y + offsets.FaceY) & 0xf0) | ((x + offsets.FaceX) >> 4));
        // The native probe only rejects a corner: either axis can be centered.
        return tile == rule.Source && ((x & 15) is >= 3 and <= 13 || (y & 15) is >= 3 and <= 13);
    }

    private WalkingPosition AtStep(int step)
    {
        var forward = Forward(_travel);
        var x = ((rule.Source & 15) * 16 + 8) * 256 + forward.X * step * Speed;
        // The native actor sits two pixels above the center of the metatile.
        var y = ((rule.Source >> 4) * 16 + 6) * 256 + forward.Y * step * Speed;
        return new((ushort)x, (ushort)y);
    }

    private static WalkingPosition SeparateLink(WalkingPosition link, WalkingPosition block)
    {
        var x = block.X >> 8;
        var y = block.Y >> 8;
        var dx = (link.X >> 8) - x;
        var dy = (link.Y >> 8) - y;
        var overlapX = ActorSeparation - Math.Abs(dx);
        var overlapY = ActorSeparation - Math.Abs(dy);
        if (overlapX <= 0 || overlapY <= 0)
            return link;

        // Push along the lesser overlap. Native collision writes only the
        // integer coordinate, preserving the player's fractional byte.
        return overlapY < overlapX
            ? link with { Y = (ushort)(((y + (dy > 0 ? ActorSeparation : -ActorSeparation)) << 8) | (link.Y & 255)) }
            : link with { X = (ushort)(((x + (dx > 0 ? ActorSeparation : -ActorSeparation)) << 8) | (link.X & 255)) };
    }
}
