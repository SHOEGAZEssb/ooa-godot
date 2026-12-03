namespace Oracle.Core;

/// <summary>Ordinary L1 sword taps. A new press can redirect and restart an active swing.</summary>
public sealed class LinkSwordSwing
{
    internal static ReadOnlySpan<byte> Durations => [3, 3, 8, 3];
    private bool _wasHeld;

    public bool Active => TicksRemaining > 0;
    public int Phase { get; private set; }
    public int TicksRemaining { get; private set; }

    /// <summary>Advance the tap latch and report when a new swing starts.</summary>
    public bool Tick(bool held, bool available, bool canStart = true)
    {
        var pressed = held && !_wasHeld;
        _wasHeld = held;
        if (!available)
        {
            TicksRemaining = 0;
            return false;
        }

        if (pressed && canStart)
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
    private readonly byte[] _hitboxes;

    private LinkSwordArtwork(byte[] poses, byte[] hitboxes) => (_poses, _hitboxes) = (poses, hitboxes);

    public static LinkSwordArtwork Read(Stream source, Game game = Game.Seasons)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORSW\x02"u8) || reader.ReadByte() != (byte)game ||
            !reader.ReadBytes(4).AsSpan().SequenceEqual(LinkSwordSwing.Durations))
            throw new InvalidDataException("Invalid sword swing capture header.");

        var hitboxes = reader.ReadBytes(16 * 5);
        var poses = reader.ReadBytes(16 * FrameSize);
        if (hitboxes.Length != 16 * 5 || poses.Length != 16 * FrameSize || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid sword swing capture size.");
        return new LinkSwordArtwork(poses, hitboxes);
    }

    public SwordBlade BladeAt(WalkingPosition link, int direction, int phase)
    {
        var offset = (direction * 4 + phase) * 5;
        var y = (link.Y >> 8) + unchecked((sbyte)_hitboxes[offset]);
        var x = (link.X >> 8) + unchecked((sbyte)_hitboxes[offset + 1]);
        var center = new WalkingPosition(unchecked((ushort)(x << 8)), unchecked((ushort)(y << 8)));
        return new SwordBlade(center, _hitboxes[offset + 2], _hitboxes[offset + 3], _hitboxes[offset + 4]);
    }

    public byte[] RenderRgba(int direction, int phase) => _poses.AsSpan((direction * 4 + phase) * FrameSize, FrameSize).ToArray();
}


public readonly record struct SwordBlade(WalkingPosition Center, byte RadiusY, byte RadiusX, byte Damage)
{
    internal bool HitsActor(WalkingPosition position, int radiusY, int radiusX, int actorHeight = 0)
        // The native grounded weapon item sits two pixels above Link's height.
        => Damage != 0 && ContactGeometry.OverlapsHeight(actorHeight, -2) &&
            ContactGeometry.Overlaps(position, Center, RadiusY + radiusY, RadiusX + radiusX);

    internal int HealthDamage => Damage == 0 ? 0 : 256 - Damage;
}

[Flags]
public enum SwordImpact { None = 0, Hit = 1, Clash = 2 }
