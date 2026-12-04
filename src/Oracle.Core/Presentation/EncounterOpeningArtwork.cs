namespace Oracle.Core;

/// <summary>Room-keyed cutscene poses and metatile artwork, independent of replay inputs.</summary>
public sealed class EncounterOpeningArtwork
{
    public const int SpriteSize = 24;
    private const int PoseBytes = SpriteSize * SpriteSize * 4;
    private const int TileBytes = 16 * 16 * 3;
    private readonly byte[] _pixels;

    public int PoseCount { get; }
    public ReadOnlySpan<byte> TilePatch => _pixels.AsSpan(0, TileBytes);
    public ReadOnlySpan<byte> Pose(int index) => _pixels.AsSpan(TileBytes + index * PoseBytes, PoseBytes);

    private EncounterOpeningArtwork(byte[] pixels, int poses) => (_pixels, PoseCount) = (pixels, poses);

    public static string ResourceKey(LayoutAddress room) => $"encounter-opening-{room.Group:x2}{room.Index:x2}";
    public static string TextResourceKey(LayoutAddress room, ushort line) => $"{ResourceKey(room)}-{line:x4}";

    public static EncounterOpeningArtwork Read(Stream source, LayoutAddress room)
    {
        Span<byte> header = stackalloc byte[8];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("OROA\x01"u8) || header[5] != room.Group ||
            header[6] != room.Index || header[7] == 0)
            throw new InvalidDataException("Invalid encounter opening artwork header.");
        var pixels = new byte[TileBytes + header[7] * PoseBytes];
        source.ReadExactly(pixels);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected trailing encounter opening artwork.");
        return new(pixels, header[7]);
    }
}
