namespace Oracle.Core;

/// <summary>The eight bytes copied or decoded by the native tileset loader.</summary>
public readonly record struct TilesetFields(
    byte DungeonAndCollision, byte Flags, byte UniqueGraphics, byte Graphics,
    byte Palette, byte Mapping, byte LayoutGroup, byte Animation)
{
    public static TilesetFields Decode(ReadOnlySpan<byte> data)
    {
        if (data.Length != 8 || data[0] == 0xff)
            throw new InvalidDataException("Expected one resolved eight-byte tileset record.");

        return new TilesetFields(data[0], data[1], data[2], data[3], data[4], data[5], data[6], data[7]);
    }

    internal void Write(BinaryWriter writer)
    {
        writer.Write(DungeonAndCollision);
        writer.Write(Flags);
        writer.Write(UniqueGraphics);
        writer.Write(Graphics);
        writer.Write(Palette);
        writer.Write(Mapping);
        writer.Write(LayoutGroup);
        writer.Write(Animation);
    }
}
