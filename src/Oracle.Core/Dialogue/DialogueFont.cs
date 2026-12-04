namespace Oracle.Core;

/// <summary>One-bit Latin font masks from the original Oracle textbox font table.</summary>
public sealed class DialogueFont
{
    private const int Rows = 16;
    private const int Glyphs = 52;
    private readonly byte[] _masks;
    private DialogueFont(byte[] masks) => _masks = masks;

    public static DialogueFont Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORNF\x01"u8) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid Oracle dialogue font.");
        var masks = reader.ReadBytes(Rows * Glyphs);
        if (masks.Length != Rows * Glyphs || source.ReadByte() != -1)
            throw new InvalidDataException("Incorrect Oracle dialogue font size.");
        return new(masks);
    }

    internal void Draw(char letter, ReadOnlySpan<byte> color, byte[] image, int x, int y)
    {
        if (letter == ' ')
            return;
        var index = letter switch
        {
            >= 'A' and <= 'Z' => letter - 'A',
            >= 'a' and <= 'z' => letter - 'a' + 26,
            _ => throw new InvalidDataException("Invalid letter in the file name."),
        };
        for (var row = 0; row < Rows; row++)
        {
            var dy = y + row;
            if ((uint)dy >= NativeTextbox.Height)
                continue;
            var mask = _masks[index * Rows + row];
            for (var column = 0; column < 8; column++)
                if ((mask & (0x80 >> column)) != 0)
                    color.CopyTo(image.AsSpan((dy * NativeTextbox.Width + x + column) * 3, 3));
        }
    }
}
