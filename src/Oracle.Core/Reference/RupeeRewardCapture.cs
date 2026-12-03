namespace Oracle.Core;

public readonly record struct RupeeRewardSample(byte Keys, WalkingPosition Position, bool ProducerActive,
    byte TreasureState, byte RupeesBcd, byte RoomFlags, bool TextActive);

/// <summary>Source placement, original Rupee PPU image and native pickup trace for room $0405.</summary>
public sealed class RupeeRewardCapture
{
    public const int PictureSize = 24;
    private const int ReplayLength = 24;
    public WalkingPosition Treasure { get; }
    public byte Amount { get; }
    public byte[] Picture { get; }
    public IReadOnlyList<RupeeRewardSample> Trace { get; }

    private RupeeRewardCapture(WalkingPosition treasure, byte amount, byte[] picture, RupeeRewardSample[] trace)
        => (Treasure, Amount, Picture, Trace) = (treasure, amount, picture, trace);

    public GroundRupeeReward CreateReward(byte flags = 0) => new(Treasure, Amount, flags);

    /// <summary>Read the native pickup fixture and reject a pack from a different room.</summary>
    public static RupeeRewardCapture Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORRP"u8) || reader.ReadByte() != 1 ||
                reader.ReadByte() != 4 || reader.ReadByte() != 5)
                throw new InvalidDataException("Invalid Maku Road Rupee capture.");
            var x = reader.ReadByte();
            var y = reader.ReadByte();
            var amount = reader.ReadByte();
            if ((x, y, amount) != (0x88, 0x48, 30))
                throw new InvalidDataException("Unexpected source Rupee reward placement.");
            var picture = reader.ReadBytes(PictureSize * PictureSize * 4);
            var trace = new RupeeRewardSample[ReplayLength];
            for (var tick = 0; tick < trace.Length; tick++)
            {
                var keys = reader.ReadByte();
                var py = reader.ReadUInt16();
                var px = reader.ReadUInt16();
                trace[tick] = new(keys, new(px, py), reader.ReadBoolean(), reader.ReadByte(),
                    reader.ReadByte(), reader.ReadByte(), reader.ReadBoolean());
            }

            if (source.ReadByte() != -1)
                throw new InvalidDataException("Unexpected bytes after the Rupee capture.");
            return new(new((ushort)(x << 8), (ushort)(y << 8)), amount, picture, trace);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated Maku Road Rupee capture.", error);
        }
    }
}
