namespace Oracle.Core;

/// <summary>Base background music commands indexed by logical room in the native assignments.</summary>
public sealed class RoomMusicCatalog
{
    private readonly byte[] _commands;

    private RoomMusicCatalog(byte[] commands) => _commands = commands;

    public byte ForRoom(LayoutAddress room) => _commands[(room.Group << 8) | room.Index];

    public static RoomMusicCatalog Read(Stream source, Game game)
    {
        using var pack = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!pack.ReadBytes(5).AsSpan().SequenceEqual("ORMU\x01"u8) || pack.ReadByte() != (byte)game)
            throw new InvalidDataException("This gameplay music catalog is for a different game.");
        var commands = pack.ReadBytes(8 * 256);
        if (commands.Length != 8 * 256 || commands.Any(value => value >= 0x4c) || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid gameplay music assignments.");
        return new(commands);
    }
}
