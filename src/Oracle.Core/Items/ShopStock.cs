namespace Oracle.Core;

/// <summary>A native shelf entry's price, award parameter, and pickup message.</summary>
public readonly record struct ShopOffer(ushort Price, byte Treasure, byte Parameter, byte PickupText);

/// <summary>Stock definitions shared by shops; the rooms supply physical shelf placements.</summary>
public sealed class ShopStock
{
    private readonly ShopOffer[] _offers;
    private ShopStock(ShopOffer[] offers) => _offers = offers;

    public ShopOffer? Find(byte subtype) => subtype < _offers.Length ? _offers[subtype] : null;

    public static ShopStock Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORHS\x01"u8) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid shop stock header.");
        var count = reader.ReadByte();
        if (count is 0 or > 32)
            throw new InvalidDataException("Invalid shop stock count.");
        var offers = new ShopOffer[count];
        for (var index = 0; index < count; index++)
        {
            var price = reader.ReadUInt16();
            if (price > 999)
                throw new InvalidDataException("The native shop price is out of range.");
            offers[index] = new(price, reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
        }
        if (source.ReadByte() >= 0)
            throw new InvalidDataException("Unexpected bytes after the shop stock table.");
        return new(offers);
    }
}
