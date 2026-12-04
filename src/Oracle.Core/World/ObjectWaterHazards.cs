namespace Oracle.Core;

/// <summary>Native collision-profile lookup for water hazards under room objects.</summary>
public sealed class ObjectWaterHazards
{
    private const int TableBytes = 6 * 256;
    private readonly byte[] _values;

    public ObjectWaterHazards(Game game, ReadOnlySpan<byte> values)
    {
        if (game is not (Game.Ages or Game.Seasons) || values.Length != TableBytes ||
            values.ContainsAnyExcept((byte)0, (byte)1))
            throw new InvalidDataException("Invalid object water-hazard lookup.");
        Game = game;
        _values = values.ToArray();
    }

    public Game Game { get; }

    public bool IsWater(byte collisionProfile, byte metatile)
        => collisionProfile < 6 && _values[collisionProfile * 256 + metatile] != 0;

    public void Write(Stream destination)
    {
        destination.Write("ORHZ\x01"u8);
        destination.WriteByte((byte)Game);
        destination.Write(_values);
    }

    public static ObjectWaterHazards Read(Stream source, Game game)
    {
        using var buffer = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!buffer.ReadBytes(5).AsSpan().SequenceEqual("ORHZ\x01"u8) || source.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid object water-hazard lookup header.");
        var values = buffer.ReadBytes(TableBytes);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Trailing object water-hazard data.");
        return new(game, values);
    }
}
