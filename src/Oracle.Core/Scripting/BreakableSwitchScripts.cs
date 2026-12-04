namespace Oracle.Core;

/// <summary>One shared part type, its persistent bit, and its ordinary/final response scripts.</summary>
public sealed record BreakableSwitchScripts(byte Part, byte Interaction, byte Subtype, byte RoomFlag,
    byte BaseTile, byte Collision, SceneProgram OnBreak, SceneProgram OnComplete)
{
    public void Write(Stream destination)
    {
        using var writer = new BinaryWriter(destination, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write("ORCX\x01"u8);
        writer.Write(new[] { Part, Interaction, Subtype, RoomFlag, BaseTile, Collision });
        OnBreak.Write(writer);
        OnComplete.Write(writer);
    }

    public static BreakableSwitchScripts Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORCX\x01"u8))
            throw new InvalidDataException("Invalid breakable switch scripts.");
        var scripts = new BreakableSwitchScripts(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(),
            reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), SceneProgram.Read(reader), SceneProgram.Read(reader));
        if (source.ReadByte() != -1 || scripts.RoomFlag == 0 || scripts.Collision > 15)
            throw new InvalidDataException("Invalid breakable switch resource.");
        return scripts;
    }
}
