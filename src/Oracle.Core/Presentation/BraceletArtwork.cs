namespace Oracle.Core;

/// <summary>Original Ages ordinary-stone item poses, without diagnostic room traces.</summary>
public sealed class BraceletArtwork
{
    public const int Size = 40;
    public const int Anchor = 20;
    public const int LiftFrames = 26;
    public const int CarryFrames = 13;
    public const int ThrowFrames = BraceletLift.ThrowFrames;
    public const int DebrisFrames = StoneFlight.DebrisFrames;
    private const int PoseBytes = Size * Size * 4;
    private const int PoseCount = LiftFrames + 4 * CarryFrames + 1 + 4 * ThrowFrames + DebrisFrames;
    private const int Airborne = LiftFrames + 4 * CarryFrames;
    private readonly byte[] _pixels;

    private BraceletArtwork(byte[] pixels) => _pixels = pixels;

    public ReadOnlySpan<byte> Lift(int frame) => Pose(frame);
    public ReadOnlySpan<byte> Carry(int facing, int frame) => Pose(LiftFrames + facing * CarryFrames + frame);
    public ReadOnlySpan<byte> Stone => Pose(Airborne);
    public ReadOnlySpan<byte> Throw(int facing, int frame) => Pose(Airborne + 1 + facing * ThrowFrames + frame);
    public ReadOnlySpan<byte> Debris(int frame) => Pose(Airborne + 1 + 4 * ThrowFrames + frame);
    private ReadOnlySpan<byte> Pose(int index) => _pixels.AsSpan(index * PoseBytes, PoseBytes);

    public static BraceletArtwork Read(Stream source)
    {
        Span<byte> header = stackalloc byte[7];
        source.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORBL\x01"u8) || header[5] != Size || header[6] != Anchor)
            throw new InvalidDataException("Invalid ordinary-stone bracelet artwork header.");
        var pixels = new byte[PoseCount * PoseBytes];
        source.ReadExactly(pixels);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected trailing ordinary-stone bracelet artwork.");
        return new(pixels);
    }
}
