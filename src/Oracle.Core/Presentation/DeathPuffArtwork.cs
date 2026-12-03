namespace Oracle.Core;

/// <summary>Ordinary enemy death frames, with both native palette phases.</summary>
public sealed class DeathPuffArtwork
{
    public const int Size = 32;
    public const int FrameCount = 7;

    private const int PoseBytes = Size * Size * 4;
    private readonly byte[] _poses;

    private DeathPuffArtwork(byte[] poses) => _poses = poses;

    public byte[] RenderRgba(int frame, int palette)
        => _poses.AsSpan((frame * 2 + palette) * PoseBytes, PoseBytes).ToArray();

    public static DeathPuffArtwork Read(Stream source, Game game = Game.Seasons)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORDP\x01"u8) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("Not a native death-puff capture.");

        var poses = reader.ReadBytes(FrameCount * 2 * PoseBytes);
        if (poses.Length != FrameCount * 2 * PoseBytes || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid death-puff capture length.");
        return new DeathPuffArtwork(poses);
    }
}
