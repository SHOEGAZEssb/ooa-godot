namespace Oracle.Core;

/// <summary>Room-keyed reaction poses for an encounter NPC, without a test trace.</summary>
public sealed class EncounterObserverArtwork
{
    public const int SpriteSize = 24;
    private const int PoseBytes = SpriteSize * SpriteSize * 4;
    private const int ReactionPoses = 6;
    private readonly byte[] _pixels;

    public int PoseCount => ReactionPoses;
    public ReadOnlySpan<byte> Pose(int index) => _pixels.AsSpan(index * PoseBytes, PoseBytes);

    private EncounterObserverArtwork(byte[] pixels) => _pixels = pixels;

    public static string ResourceKey(LayoutAddress room) => $"encounter-observer-{room.Group:x2}{room.Index:x2}";

    public static EncounterObserverArtwork Read(Stream source, LayoutAddress room)
    {
        Span<byte> header = stackalloc byte[8];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORVO\x01"u8) || header[5] != room.Group ||
            header[6] != room.Index || header[7] != ReactionPoses)
            throw new InvalidDataException("Invalid encounter observer artwork header.");
        var pixels = new byte[ReactionPoses * PoseBytes];
        source.ReadExactly(pixels);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected trailing encounter observer artwork.");
        return new(pixels);
    }
}
