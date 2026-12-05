namespace Oracle.Core;

/// <summary>The native era or season emblem and its screen-space entrance and exit.</summary>
public sealed class RoomEntryBadge
{
    public const int Width = 32;
    public const int Height = 16;
    public const int FieldTop = 2;

    private readonly byte[] _centers;
    private readonly byte[][] _art;

    private RoomEntryBadge(byte[] centers, byte[][] art, int? openingPhase, int? resumePhase)
        => (_centers, _art, OpeningPhase, ResumePhase) = (centers, art, openingPhase, resumePhase);

    public int? OpeningPhase { get; }
    public int? ResumePhase { get; }

    /// <summary>Look up the screen position without making the emblem a world actor.</summary>
    public int? LeftAt(int phase) => (uint)phase >= _centers.Length ? null
        : (_centers[phase] >= 240 ? _centers[phase] - 256 : _centers[phase]) - Width / 2;

    public ReadOnlySpan<byte> Artwork(int variant) => _art[variant];

    public static RoomEntryBadge Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(4).AsSpan().SequenceEqual("OREB"u8) || reader.ReadByte() != 1 ||
            reader.ReadByte() != (byte)game)
            throw new InvalidDataException("Invalid entry badge header.");
        var variants = reader.ReadByte();
        var opening = reader.ReadByte();
        var resume = reader.ReadByte();
        var frames = reader.ReadByte();
        if (variants != (game == Game.Ages ? 2 : 4) || frames is 0 or > 120 ||
            opening != byte.MaxValue && opening >= frames || resume != byte.MaxValue && resume >= frames)
            throw new InvalidDataException("Invalid entry badge dimensions or timing.");
        var centers = reader.ReadBytes(frames);
        var artwork = Enumerable.Range(0, variants).Select(_ => reader.ReadBytes(Width * Height * 4)).ToArray();
        if (centers.Length != frames || artwork.Any(art => art.Length != Width * Height * 4) || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid entry badge payload.");
        return new(centers, artwork, Decode(opening), Decode(resume));

        static int? Decode(byte value) => value == byte.MaxValue ? null : value;
    }
}
