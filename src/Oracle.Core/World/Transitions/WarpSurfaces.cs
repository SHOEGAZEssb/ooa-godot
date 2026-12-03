namespace Oracle.Core;

public enum WarpSurface : byte { None, Ordinary, Chimney }

/// <summary>Native metatile warp eligibility, before looking up an explicit destination.</summary>
public sealed class WarpSurfaces
{
    private const int ProfileCount = 6;
    private const int TilesPerProfile = 256;
    private readonly byte[] _values;
    private readonly byte[] _facing;

    public WarpSurfaces(Game game, ReadOnlySpan<byte> values, ReadOnlySpan<byte> facing = default)
    {
        if (values.Length != ProfileCount * TilesPerProfile || values.ContainsAnyExcept((byte)0, (byte)1, (byte)2))
            throw new InvalidDataException("Invalid warp surface data.");
        if (!facing.IsEmpty && (facing.Length != ProfileCount * TilesPerProfile || facing.IndexOfAnyInRange((byte)5, byte.MaxValue) >= 0))
            throw new InvalidDataException("Invalid warp arrival facing data.");
        Game = game;
        _values = values.ToArray();
        _facing = facing.ToArray();
    }

    public Game Game { get; }

    public WarpSurface Find(byte collisionProfile, byte metatile)
        => collisionProfile < ProfileCount ? (WarpSurface)_values[collisionProfile * TilesPerProfile + metatile] : WarpSurface.None;

    /// <summary>Resolve the native arrival orientation; absent entries face South.</summary>
    public ScreenEdge? ArrivalFacing(byte collisionProfile, byte metatile)
    {
        if (collisionProfile >= ProfileCount || _facing.Length == 0)
            return null;
        var value = _facing[collisionProfile * TilesPerProfile + metatile];
        return value == 0 ? ScreenEdge.Down : (ScreenEdge)(value - 1);
    }

    public void Write(Stream destination)
    {
        destination.Write("ORWS"u8);
        destination.WriteByte(_facing.Length == 0 ? (byte)1 : (byte)2);
        destination.WriteByte((byte)Game);
        destination.Write(_values);
        destination.Write(_facing);
    }

    public static WarpSurfaces Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        var values = new byte[ProfileCount * TilesPerProfile];
        try
        {
            source.ReadExactly(header);
            if (!header[..4].SequenceEqual("ORWS"u8) || header[4] is not (1 or 2) || header[5] != (byte)game)
                throw new InvalidDataException("Invalid warp surface header.");
            source.ReadExactly(values);
            var facing = new byte[header[4] == 2 ? ProfileCount * TilesPerProfile : 0];
            source.ReadExactly(facing);
            if (source.ReadByte() != -1)
                throw new InvalidDataException("Trailing data in warp surface table.");
            return new(game, values, facing);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated warp surface table.", error);
        }
    }
}
