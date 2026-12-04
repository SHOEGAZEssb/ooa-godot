namespace Oracle.Core;

/// <summary>A native direct warp's packed metatile landing and facing.</summary>
public readonly record struct DirectRoomLanding(byte Tile, byte Facing)
{
    public WalkingPosition Position => new((ushort)(((Tile & 15) * 16 + 8) << 8), (ushort)(((Tile & 0xf0) + 8) << 8));

    public static DirectRoomLanding? FromTiles(byte tile, RoomMetatileMap room, WarpSurfaces surfaces)
    {
        var x = tile & 15;
        var y = tile >> 4;
        return x < room.Layout.Width && y < room.Layout.Height &&
            surfaces.ArrivalFacing(room.CollisionIndex, room.Layout.TileAt(x, y)) is { } facing
            ? new(tile, (byte)facing) : null;
    }

    internal WalkingPosition LandAt(WalkingPosition source) => new((ushort)(Position.X | (source.X & 255)),
        (ushort)(Position.Y | (source.Y & 255)));
}

/// <summary>Divisor-four white exit and ordinary white entry for a direct scene warp.</summary>
public sealed class DirectRoomFade
{
    private int _age;
    public const int OutUpdates = 125;
    public const int InUpdates = 33;
    public int WhiteAmount => _age < OutUpdates ? (_age + 3) / 4 : Math.Clamp(32 - (_age - OutUpdates), 0, 31);
    public bool Landed => _age >= OutUpdates;
    public bool Complete => _age >= OutUpdates + InUpdates;

    public void Tick()
    {
        if (!Complete)
            _age++;
    }
}
