namespace Oracle.Core;

/// <summary>Original sign messages indexed by logical room and the sign's short tile position.</summary>
public sealed class SignTextCatalog
{
    public const ushort WrongSide = 0x510e;
    public const ushort Unmapped = 0x0901;
    internal const byte SignMetatile = 0xf2;
    private readonly Dictionary<(LayoutAddress Room, byte Tile), byte> _text;
    private SignTextCatalog(Dictionary<(LayoutAddress, byte), byte> text) => _text = text;

    /// <summary>Unique native sign lines to prepare for this game.</summary>
    public IEnumerable<ushort> TextIds => _text.Values.Distinct().Select(index => (ushort)(0x2e00 | index));

    public ushort At(LayoutAddress room, byte tile)
        => _text.TryGetValue((room, tile), out var line) ? (ushort)(0x2e00 | line) : Unmapped;

    public static SignTextCatalog Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORSG\x01"u8) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid sign text header.");
        var messages = new Dictionary<(LayoutAddress, byte), byte>();
        for (byte group = 0; group < 8; group++)
        {
            var count = reader.ReadByte();
            for (var index = 0; index < count; index++)
            {
                var tile = reader.ReadByte();
                var room = reader.ReadByte();
                if (tile == 0)
                    throw new InvalidDataException("Invalid sign tile.");
                messages.TryAdd((new(group, room), tile), reader.ReadByte());
            }
        }
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the sign text table.");
        return new(messages);
    }
}
