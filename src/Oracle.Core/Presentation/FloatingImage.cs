namespace Oracle.Core;

/// <summary>Artwork and movement parameters for the original floating image interaction.</summary>
public sealed class FloatingImageArtwork(byte life, byte left, byte right, byte speed, sbyte[] weave, byte[] rgba)
{
    public const int Size = 24;
    public byte[] Rgba => rgba;
    internal int Lifetime => life;

    internal WalkingPosition Step(ActorMotion motion, WalkingPosition position, bool veerRight, int frame)
    {
        var next = motion.StepAtNativeSpeed(position, veerRight ? right : left, speed);
        if ((frame & 7) == 0)
            next = next with { X = unchecked((ushort)(next.X + (weave[(frame >> 3) & 7] << 8))) };
        return next;
    }

    /// <summary>Read a floating image and native movement parameters for the selected game.</summary>
    public static FloatingImageArtwork Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORFI\x01"u8) || reader.ReadByte() != (byte)game)
            throw new InvalidDataException("This floating image does not match the requested game.");
        var lifespan = reader.ReadByte();
        var left = reader.ReadByte();
        var right = reader.ReadByte();
        var speed = reader.ReadByte();
        var weave = new sbyte[8];
        for (var index = 0; index < weave.Length; index++)
            weave[index] = reader.ReadSByte();
        var rgba = reader.ReadBytes(Size * Size * 4);
        if (lifespan == 0 || left >= 32 || right >= 32 || !ActorMotion.SupportsNativeSpeed(speed) ||
            rgba.Length != Size * Size * 4 || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid floating image data.");
        return new(lifespan, left, right, speed, weave, rgba);
    }
}

/// <summary>A transient non-colliding image that drifts with the original fixed-point velocity.</summary>
public sealed class FloatingImage(FloatingImageArtwork image, ActorMotion motion, WalkingPosition start, bool veerRight)
{
    private bool _initialized;
    private int _remaining = image.Lifetime;
    public WalkingPosition Position { get; private set; } = start;
    public bool Visible => _initialized && _remaining > 0;

    /// <summary>Initialize on the first update, then drift with the global oscillation phase.</summary>
    public void Tick(int frame)
    {
        if (!_initialized)
        {
            _initialized = true;
            return;
        }
        if (_remaining > 0 && --_remaining > 0)
            Position = image.Step(motion, Position, veerRight, frame);
    }
}
