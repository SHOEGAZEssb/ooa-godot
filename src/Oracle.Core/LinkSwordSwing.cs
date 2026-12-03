namespace Oracle.Core;

/// <summary>Ordinary L1 sword taps. A new press can redirect and restart an active swing.</summary>
public sealed class LinkSwordSwing
{
    internal static ReadOnlySpan<byte> Durations => [3, 3, 8, 3];
    private bool _wasHeld;

    public bool Active => TicksRemaining > 0;
    public int Phase { get; private set; }
    public int TicksRemaining { get; private set; }

    internal bool Tick(bool held, bool available)
    {
        var pressed = held && !_wasHeld;
        _wasHeld = held;
        if (!available)
        {
            TicksRemaining = 0;
            return false;
        }

        if (pressed)
        {
            Phase = 0;
            TicksRemaining = Durations[Phase];
            return true;
        }
        if (Active && --TicksRemaining == 0 && ++Phase < Durations.Length)
        {
            TicksRemaining = Durations[Phase];
        }

        return false;
    }
}

/// <summary>Verbatim CGB Link and sword pixels for each facing and tap-swing phase.</summary>
public sealed class LinkSwordArtwork
{
    public const int Size = 48;
    public const int Anchor = 24;
    private const int FrameSize = Size * Size * 4;
    private readonly byte[] _poses;

    private LinkSwordArtwork(byte[] poses) => _poses = poses;

    public static LinkSwordArtwork Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(6).AsSpan().SequenceEqual("ORSW\x01\x02"u8) ||
            !reader.ReadBytes(4).AsSpan().SequenceEqual(LinkSwordSwing.Durations))
            throw new InvalidDataException("Invalid Seasons sword swing capture header.");

        var poses = reader.ReadBytes(16 * FrameSize);
        if (poses.Length != 16 * FrameSize || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid Seasons sword swing capture size.");
        return new LinkSwordArtwork(poses);
    }

    public byte[] RenderRgba(int direction, int phase) => _poses.AsSpan((direction * 4 + phase) * FrameSize, FrameSize).ToArray();
}
