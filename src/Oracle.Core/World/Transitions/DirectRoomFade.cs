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

/// <summary>A white exit and ordinary white entry for a direct room handoff.</summary>
public sealed class DirectRoomFade(int stepsPerShade = 4)
{
    private int _age;
    public const int OutUpdates = 125;
    public const int InUpdates = 33;
    private readonly int _stepsPerShade = stepsPerShade > 0 ? stepsPerShade : throw new ArgumentOutOfRangeException(nameof(stepsPerShade));
    private int DepartureUpdates => 31 * _stepsPerShade + 1;
    public int WhiteAmount => _age < DepartureUpdates ? (_age + _stepsPerShade - 1) / _stepsPerShade
        : Math.Clamp(32 - (_age - DepartureUpdates), 0, 31);
    public bool Landed => _age >= DepartureUpdates;
    public bool Complete => _age >= DepartureUpdates + InUpdates;

    public void Tick()
    {
        if (!Complete)
            _age++;
    }
}
