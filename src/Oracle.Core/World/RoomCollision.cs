namespace Oracle.Core;

/// <summary>Native collision bytes after loading one logical entrance variant.</summary>
public sealed class RoomCollision
{
    private readonly byte[] _capture;

    private RoomCollision(byte[] capture) => _capture = capture;

    /// <summary>Native 16×12 buffer with a 16-byte row stride, including border sentinels.</summary>
    public ReadOnlySpan<byte> Tiles => _capture.AsSpan(12);

    internal static bool BlocksProbe(byte collision, int x, int y, ReadOnlySpan<byte> stripes)
    {
        if (collision < 16)
        {
            var quadrant = ((y & 8) == 0 ? 2 : 0) + ((x & 8) == 0 ? 1 : 0);
            return ((collision >> quadrant) & 1) != 0;
        }

        // Entries 0–7 select a column stripe, 8–15 select a row stripe.
        var index = collision & 15;
        var stripe = ((index < 8 ? x : y) >> 1) & 7;
        return ((stripes[index] >> stripe) & 1) != 0;
    }

    /// <summary>Loads collision data only when it matches the resolved entrance.</summary>
    public static RoomCollision Read(Stream source, Game game, RoomEntry entry)
    {
        var bytes = new byte[12 + 192];
        try
        {
            source.ReadExactly(bytes);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated room collision data.", error);
        }

        if (source.ReadByte() != -1 || !bytes.AsSpan(0, 4).SequenceEqual("ORCL"u8) || bytes[4] != 1 ||
            bytes[5] != (byte)game || bytes[6] != entry.Layout.Group || bytes[7] != entry.Layout.Index ||
            bytes[8] != entry.Variant || bytes[9] != entry.Tileset.Mapping ||
            bytes[10] != entry.Tileset.Graphics || bytes[11] != entry.Tileset.Palette)
            throw new InvalidDataException($"Room collision data does not match {game} {entry.Layout}, variant {entry.Variant}.");

        return new RoomCollision(bytes);
    }
}
