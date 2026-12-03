using Godot;

namespace Oracle.Desktop;

internal sealed record GroundTreasureArtwork(Texture2D Item, Texture2D Holding, sbyte HeldX, sbyte HeldY)
{
    internal static GroundTreasureArtwork Read(Stream source)
    {
        const int size = 24;
        const int frameBytes = size * size * 4;
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORHP\x01"u8))
            throw new InvalidDataException("Invalid ground treasure artwork.");
        var x = reader.ReadSByte();
        var y = reader.ReadSByte();
        var item = reader.ReadBytes(frameBytes);
        var holding = reader.ReadBytes(frameBytes);
        if (item.Length != frameBytes || holding.Length != frameBytes || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid ground treasure artwork size.");
        return new(Texture(item), Texture(holding), x, y);

        static Texture2D Texture(byte[] pixels)
            => ImageTexture.CreateFromImage(Image.CreateFromData(size, size, false, Image.Format.Rgba8, pixels));
    }
}
