namespace Oracle.Core;

public readonly record struct StoneFlightFrame(WalkingPosition Position, short Z);

/// <summary>Ages ordinary weight-zero stone flight with native 8.8 coordinates.</summary>
internal sealed class StoneFlight
{
    internal const int DebrisFrames = 17;
    private const int Unit = 256;
    private const int Speed = 0x180;
    private const int Gravity = 0x1c;
    private short _verticalSpeed;
    private int _cliffLevel;
    private int _lastCliff = -1;
    private readonly bool _moving;
    private readonly int _direction;

    public StoneFlightFrame? Airborne { get; private set; }
    public (byte X, byte Y)? Debris { get; private set; }
    public int DebrisAge { get; private set; }

    public StoneFlight(WalkingPosition carried, sbyte carryZ, int direction, bool moving)
    {
        _direction = direction;
        _moving = moving;
        _verticalSpeed = moving ? (short)-0xf0 : (short)0;
        var (dx, dy) = Cardinal(direction);
        Airborne = new StoneFlightFrame(new WalkingPosition(
            unchecked((ushort)((carried.X & 0xff00) + dx * Unit)),
            unchecked((ushort)((carried.Y & 0xff00) + dy * Unit))), (short)(carryZ * Unit));
    }

    public void Tick(ReadOnlySpan<byte> collision, ReadOnlySpan<byte> metatiles)
    {
        if (Debris is not null && ++DebrisAge == DebrisFrames)
            Debris = null;
        if (Airborne is not { } frame)
            return;

        var position = frame.Position;
        if ((position.X >> 8) >= 240 || (position.Y >> 8) >= 192)
        {
            Airborne = null;
            return;
        }

        if (_moving)
        {
            if (HitsWall(position, collision, metatiles))
            {
                Break(position);
                return;
            }

            var (dx, dy) = Cardinal(_direction);
            position = new WalkingPosition(unchecked((ushort)(position.X + dx * Speed)),
                unchecked((ushort)(position.Y + dy * Speed)));
        }

        var z = (short)(frame.Z + _verticalSpeed);
        if (z >= 0)
        {
            // Only dry landings produce this debris effect. A pit landing does
            // not create the dry effect.
            var tile = TileAt(position.X >> 8, ((position.Y >> 8) + 5) & 255);
            if ((uint)tile < metatiles.Length && metatiles[tile] is >= 0xf3 and <= 0xf7 or >= 0x48 and <= 0x4b)
                Airborne = null;
            else
                Break(position);
            return;
        }

        _verticalSpeed += Gravity;
        Airborne = new StoneFlightFrame(position, z);
    }

    private void Break(WalkingPosition position)
    {
        Airborne = null;
        Debris = ((byte)(position.X >> 8), (byte)(position.Y >> 8));
        DebrisAge = 0;
    }

    private bool HitsWall(WalkingPosition position, ReadOnlySpan<byte> collision, ReadOnlySpan<byte> metatiles)
    {
        var (dx, dy) = Cardinal(_direction);
        var x = ((position.X >> 8) + dx * 3) & 255;
        var y = ((position.Y >> 8) + dy * (_direction == 2 ? 7 : 3)) & 255;
        if (y >= RoomLayout.LargePixelHeight)
            return false;

        var index = TileAt(x, y);
        var wall = collision[index];
        if (wall >= 16)
        {
            // Native checkGivenCollision_allowHoles, not Link's wall table.
            ReadOnlySpan<byte> patterns = [0, 0xc3, 0x03, 0xc0, 0, 0xc3, 0xc3, 0, 0, 0xc3, 0x03, 0xc0, 0xc0, 0xc1, 0xff, 0];
            var special = wall & 15;
            var bit = (((special < 8 ? x : y) >> 1) & 7);
            if ((patterns[special] & (1 << bit)) == 0)
                return false;
        }
        else
        {
            var quadrant = ((y & 8) == 0 ? 2 : 0) + ((x & 8) == 0 ? 1 : 0);
            if ((wall & (1 << quadrant)) == 0)
                return false;
        }

        var tile = metatiles[index];
        if (tile is >= 0x90 and <= 0x9b or 0x0a or 0x0b or 0x0e or 0x0f || index == _lastCliff)
            return false;

        // Ages dungeon item passability for the cardinal flight direction.
        var elevation = (_direction, tile) switch
        {
            (0, 0xb2 or 0xc3) or (1, 0xb3 or 0xc4) or (2, 0xb0 or 0xc1) or (3, 0xb1 or 0xc2) => 1,
            (0, 0xb0 or 0xc1) or (1, 0xb1 or 0xc2) or (2, 0xb2 or 0xc3) or (3, 0xb3 or 0xc4) => -1,
            _ => 0,
        };
        if (elevation == 0 || _cliffLevel + elevation < 0)
            return true;
        _cliffLevel += elevation;
        _lastCliff = index;
        return false;
    }

    private static int TileAt(int x, int y) => (y & 0xf0) | (x >> 4);

    private static (int X, int Y) Cardinal(int direction) => direction switch
    {
        0 => (0, -1), 1 => (1, 0), 2 => (0, 1), 3 => (-1, 0),
        _ => throw new ArgumentOutOfRangeException(nameof(direction)),
    };
}
