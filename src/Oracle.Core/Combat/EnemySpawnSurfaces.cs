namespace Oracle.Core;

/// <summary>Native enemy-spawn exclusions indexed by collision profile and metatile ID.</summary>
public sealed class EnemySpawnSurfaces
{
    private const int ProfileCount = 6;
    private const int TilesPerProfile = 256;
    private readonly byte[] _excluded;

    public EnemySpawnSurfaces(Game game, ReadOnlySpan<byte> excluded)
    {
        if (excluded.Length != ProfileCount * TilesPerProfile || excluded.ContainsAnyExcept((byte)0, (byte)1))
            throw new InvalidDataException("Invalid enemy spawn surface data.");
        Game = game;
        _excluded = excluded.ToArray();
    }

    public Game Game { get; }

    /// <summary>Check both the working collision byte and the metatile exclusion table.</summary>
    public bool CanSpawn(byte collisionProfile, byte metatile, byte collision)
        => collisionProfile < ProfileCount && collision == 0 &&
            _excluded[collisionProfile * TilesPerProfile + metatile] == 0;

    /// <summary>Evaluate an enemy spawn cell in the native 16-byte row address space.</summary>
    public bool CanSpawn(byte collisionProfile, RoomLayout layout, RoomCollision collision, int cell)
    {
        var x = cell & 15;
        var y = cell >> 4;
        return x < layout.Width && (uint)y < layout.Height &&
            CanSpawn(collisionProfile, layout.TileAt(x, y), collision.Tiles[cell]);
    }

    public void Write(Stream destination)
    {
        destination.Write("ORSP"u8);
        destination.WriteByte(1);
        destination.WriteByte((byte)Game);
        destination.Write(_excluded);
    }

    public static EnemySpawnSurfaces Read(Stream source, Game game)
    {
        Span<byte> header = stackalloc byte[6];
        var excluded = new byte[ProfileCount * TilesPerProfile];
        try
        {
            source.ReadExactly(header);
            if (!header[..4].SequenceEqual("ORSP"u8) || header[4] != 1 || header[5] != (byte)game)
                throw new InvalidDataException("Invalid enemy spawn surface header.");
            source.ReadExactly(excluded);
            if (source.ReadByte() != -1)
                throw new InvalidDataException("Trailing data in enemy spawn surface table.");
            return new(game, excluded);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated enemy spawn surface table.", error);
        }
    }
}
