using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Top-down normal ground movement at the native base speed.</summary>
public sealed class GroundWalking
{
    private const int Angles = 32;
    private const int HeaderSize = 6;
    private const int DirectionTable = HeaderSize + Angles * 6;
    private const int CollisionTable = DirectionTable + 16;
    private const int ThreeQuarterSpeedOffsets = CollisionTable + 16;
    private const int HalfSpeedOffsets = ThreeQuarterSpeedOffsets + Angles * 4;
    private const int KnockbackOffsets = HalfSpeedOffsets + Angles * 4;
    private readonly byte[] _tables;
    private readonly Game _game;

    private GroundWalking(Game game, byte[] tables) => (_game, _tables) = (game, tables);

    /// <summary>Loads the pinned directions, wall masks and speed offsets for one game.</summary>
    public static GroundWalking Read(Stream source, Game game)
    {
        if (game is not (Game.Ages or Game.Seasons))
            throw new ArgumentOutOfRangeException(nameof(game));

        var data = new byte[KnockbackOffsets + Angles * 4];
        try
        {
            source.ReadExactly(data);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated walking tables.", error);
        }

        if (source.ReadByte() != -1 || !data.AsSpan(0, 4).SequenceEqual("ORWK"u8) ||
            data[4] != 6 || data[5] != (byte)game)
            throw new InvalidDataException($"Invalid walking tables for {game}.");

        return new GroundWalking(game, data);
    }

    /// <summary>Maps the native held-button high nibble to a walking angle (bit 7 set means no movement).</summary>
    public byte AngleFor(DPad buttons) => _tables[DirectionTable + ((byte)buttons >> 4)];

    /// <summary>Advances one update while Link is standing on ordinary ground.</summary>
    public WalkingFrame Step(WalkingPosition position, byte angle, ReadOnlySpan<byte> collisionMap)
    {
        if (!IsOrdinaryGround(position, collisionMap))
            throw new NotSupportedException("Walking on special terrain requires its own movement behavior.");

        return StepWithMask(position, angle, ScanWalls(position, collisionMap));
    }

    /// <summary>Checks the center tile for terrain that the ordinary movement preview supports.</summary>
    public static bool IsOrdinaryGround(WalkingPosition position, ReadOnlySpan<byte> collisionMap)
    {
        RequireCollisionMap(collisionMap);
        var y = position.Y >> 8;
        return y < 192 && collisionMap[(y & 0xf0) | (position.X >> 12)] < 16;
    }

    /// <summary>Advances by one native update given an already computed directional wall mask.</summary>
    public WalkingFrame StepWithMask(WalkingPosition position, byte angle, byte walls)
        => StepAtSpeed(position, angle, walls, HeaderSize + 2 * Angles);

    internal WalkingFrame StepOnTerrain(WalkingPosition position, byte angle, byte walls, LinkTerrain terrain)
        => StepAtSpeed(position, angle, walls, terrain switch
        {
            LinkTerrain.Grass or LinkTerrain.Pit => ThreeQuarterSpeedOffsets,
            LinkTerrain.Stairs => HalfSpeedOffsets,
            _ => HeaderSize + 2 * Angles,
        });

    internal WalkingFrame StepKnockback(WalkingPosition position, byte angle, byte walls)
        => StepAtSpeed(position, angle, walls, KnockbackOffsets);

    internal WalkingFrame StepAtHalfSpeed(WalkingPosition position, byte angle, byte walls)
        => StepAtSpeed(position, angle, walls, HalfSpeedOffsets);

    public BoundaryFrame MoveInRoom(byte room, bool large, bool outdoors, ReadOnlySpan<byte> collision,
        WalkingPosition position, byte angle, out byte walls, RoomTerrain? terrain = null, bool allowWater = false, ReadOnlySpan<byte> velocity = default, bool allowLava = false, Func<WalkingPosition, bool>? additionalGround = null)
    {
        walls = ScanWalls(position, collision);
        var surface = terrain?.At(RoomTerrain.TileUnder(position)) ?? LinkTerrain.Normal;
        return MoveFromFloor(room, large, outdoors, collision, position, angle, walls, surface, terrain, allowWater: allowWater, velocity: velocity, allowLava: allowLava);
    }

    internal BoundaryFrame MoveFromFloor(byte room, bool large, bool outdoors, ReadOnlySpan<byte> collision,
        WalkingPosition position, byte angle, byte walls, LinkTerrain surface, RoomTerrain? terrain, bool allowPits = false, bool allowWater = false, ReadOnlySpan<byte> velocity = default, bool allowLava = false, Func<WalkingPosition, bool>? additionalGround = null)
    {
        var moved = velocity.IsEmpty ? StepOnTerrain(position, angle, walls, surface)
            : StepAtVelocity(position, angle, walls, velocity);
        var edge = RoomBoundary.Check(_game, room, large, outdoors, moved.Position, angle, delay: 0);
        return IsOrdinaryGround(edge.Position, collision) || additionalGround?.Invoke(edge.Position) == true ||
            (allowPits && terrain?.At(RoomTerrain.TileUnder(edge.Position)) == LinkTerrain.Pit) ||
            (allowWater && terrain?.At(RoomTerrain.TileUnder(edge.Position)) == LinkTerrain.Water) ||
            (allowLava && (terrain?.At(RoomTerrain.TileUnder(edge.Position)) == LinkTerrain.Lava ||
                terrain?.At(RoomTerrain.TileAt(edge.Position)) == LinkTerrain.Lava)) ||
            terrain?.At(RoomTerrain.TileAt(edge.Position)) == LinkTerrain.Stairs
            ? edge : new BoundaryFrame(position, 0, null);
    }

    private WalkingFrame StepAtSpeed(WalkingPosition position, byte angle, byte walls, int offsets)
        => StepAtVelocity(position, angle, walls, _tables.AsSpan(offsets, Angles * 4));

    internal WalkingFrame StepAtVelocity(WalkingPosition position, byte angle, byte walls, ReadOnlySpan<byte> velocity)
    {
        if ((angle & 0x80) != 0)
            return new WalkingFrame(position, walls, 0);
        if (angle >= Angles)
            throw new ArgumentOutOfRangeException(nameof(angle));

        var originalWalls = walls;
        var slide = SlideAngle(_tables[HeaderSize + Angles + angle], walls);
        if (slide is { } adjusted)
        {
            angle = adjusted;
            walls = 0;
        }

        var blocked = walls & _tables[HeaderSize + angle];
        var offset = 4 * angle;
        var dy = (blocked & 0xf0) == 0 ? BinaryPrimitives.ReadInt16LittleEndian(velocity.Slice(offset, 2)) : 0;
        var dx = (blocked & 0x0f) == 0 ? BinaryPrimitives.ReadInt16LittleEndian(velocity.Slice(offset + 2, 2)) : 0;
        var moved = (byte)((dy != 0 ? 1 : 0) | (dx != 0 ? 2 : 0));
        return new WalkingFrame(new WalkingPosition(
            unchecked((ushort)(position.X + dx)), unchecked((ushort)(position.Y + dy))), originalWalls, moved);
    }

    /// <summary>Produces the eight adjacent-wall bits from the native top-down probe positions.</summary>
    public byte ScanWalls(WalkingPosition position, ReadOnlySpan<byte> collisionMap)
    {
        RequireCollisionMap(collisionMap);

        ReadOnlySpan<sbyte> offsets = [-3, -3, 0, 5, 10, -5, 0, 5, -7, -7, 5, 0, -5, 9, 5, 0];
        var y = position.Y >> 8;
        var x = position.X >> 8;
        var walls = 0;
        for (var i = 0; i < offsets.Length; i += 2)
        {
            // The original additions each wrap in an eight-bit register.
            y = (y + offsets[i]) & 255;
            x = (x + offsets[i + 1]) & 255;
            if (y >= 192)
                throw new ArgumentOutOfRangeException(nameof(position), "The ground probe left the captured collision rows.");

            var collision = collisionMap[(y & 0xf0) | (x >> 4)];
            walls = (walls << 1) | (BlocksProbe(collision, x, y) ? 1 : 0);
        }

        // Ages rewrites these two masks for Link before applying movement.
        if (_game == Game.Ages)
            walls = walls switch { 0xdb => 0xc3, 0xee => 0xcc, _ => walls };

        return (byte)walls;
    }

    private static void RequireCollisionMap(ReadOnlySpan<byte> collisionMap)
    {
        if (collisionMap.Length != 192)
            throw new ArgumentException("Expected 16×12 collision bytes using the native row stride.", nameof(collisionMap));
    }

    /// <summary>Reads one pixel's native Link wall probe, not the tile's terrain behavior.</summary>
    public bool BlocksProbe(byte collision, int x, int y)
        => RoomCollision.BlocksProbe(collision, x, y, _tables.AsSpan(CollisionTable, 16));

    private static byte? SlideAngle(byte hint, byte walls)
    {
        if ((hint & 3) != 0)
            return null;

        return (hint & 0xe0) switch
        {
            0x80 when (walls & 0xc3) == 0x80 => 0x08,
            0x80 when (walls & 0xcc) == 0x40 => 0x18,
            0x40 when (walls & 0x33) == 0x20 => 0x08,
            0x40 when (walls & 0x3c) == 0x10 => 0x18,
            0x20 when (walls & 0xc3) == 0x01 => 0x00,
            0x20 when (walls & 0x33) == 0x02 => 0x10,
            0x00 when (walls & 0xcc) == 0x04 => 0x00,
            0x00 when (walls & 0x3c) == 0x08 => 0x10,
            _ => null,
        };
    }
}

/// <summary>Native 8.8 fixed-point room coordinates.</summary>
public readonly record struct WalkingPosition(ushort X, ushort Y);

/// <summary>Position, original adjacent walls, and moved-axis bits (Y=1, X=2).</summary>
public readonly record struct WalkingFrame(WalkingPosition Position, byte AdjacentWalls, byte MovedAxes);
