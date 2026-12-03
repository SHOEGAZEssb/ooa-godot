namespace Oracle.Core;

public enum WarpSurface : byte { None, Ordinary, Chimney }

/// <summary>Native metatile warp eligibility, before looking up an explicit destination.</summary>
public sealed class WarpSurfaces
{
    private const int ProfileCount = 6;
    private const int TilesPerProfile = 256;
    private readonly byte[] _values;

    public WarpSurfaces(Game game, ReadOnlySpan<byte> values)
    {
        if (values.Length != ProfileCount * TilesPerProfile || values.ContainsAnyExcept((byte)0, (byte)1, (byte)2))
            throw new InvalidDataException("Invalid warp surface data.");
        Game = game;
        _values = values.ToArray();
    }

    public Game Game { get; }

    public WarpSurface Find(byte collisionProfile, byte metatile)
        => collisionProfile < ProfileCount ? (WarpSurface)_values[collisionProfile * TilesPerProfile + metatile] : WarpSurface.None;

    public void Write(Stream destination)
    {
        destination.Write("ORWS"u8);
        destination.WriteByte(1);
        destination.WriteByte((byte)Game);
        destination.Write(_values);
    }

    public static WarpSurfaces Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        var values = new byte[ProfileCount * TilesPerProfile];
        try
        {
            source.ReadExactly(header);
            if (!header[..4].SequenceEqual("ORWS"u8) || header[4] != 1 || header[5] != (byte)game)
                throw new InvalidDataException("Invalid warp surface header.");
            source.ReadExactly(values);
            if (source.ReadByte() != -1)
                throw new InvalidDataException("Trailing data in warp surface table.");
            return new(game, values);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated warp surface table.", error);
        }
    }
}
