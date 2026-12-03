namespace Oracle.Core;

public readonly record struct BraceletThrowSample(byte Keys, byte Facing, bool Throwing, WalkingPosition Link,
    StoneFlightFrame? Flight, (byte X, byte Y)? Debris);

/// <summary>Native throw sprites, room metatiles and fixed-point input replays for Ages $0403.</summary>
public sealed class MakuBraceletThrowCapture
{
    internal const int RoomBytes = 192;
    public const int ThrowFrames = BraceletLift.ThrowFrames;
    public const int DebrisFrames = StoneFlight.DebrisFrames;
    private const int PoseBytes = MakuBraceletCapture.PoseSize * MakuBraceletCapture.PoseSize * 4;

    private MakuBraceletThrowCapture(byte[] metatiles, byte[][] art, BraceletThrowSample[][] traces)
        => (Metatiles, PosesRgba, Traces) = (metatiles, art, traces);

    public ReadOnlyMemory<byte> Metatiles { get; }
    public byte[][] PosesRgba { get; }
    public IReadOnlyList<BraceletThrowSample[]> Traces { get; }

    public static MakuBraceletThrowCapture Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORBT"u8) || reader.ReadByte() != 1 ||
                reader.ReadByte() != 4 || reader.ReadByte() != 3 ||
                reader.ReadByte() != MakuBraceletCapture.PoseSize || reader.ReadByte() != MakuBraceletCapture.Anchor)
                throw new InvalidDataException("Invalid Maku Road throw capture.");

            var count = reader.ReadByte();
            if (count is 0 or > 32)
                throw new InvalidDataException("Invalid Maku Road throw trace count.");
            var metatiles = new byte[RoomBytes];
            source.ReadExactly(metatiles);

            var art = new byte[1 + 4 * ThrowFrames + DebrisFrames][];
            for (var i = 0; i < art.Length; i++)
            {
                art[i] = new byte[PoseBytes];
                source.ReadExactly(art[i]);
            }

            var traces = new BraceletThrowSample[count][];
            for (var i = 0; i < count; i++)
            {
                var length = reader.ReadByte();
                if (length == 0)
                    throw new InvalidDataException("Empty Maku Road throw scenario.");
                var samples = new BraceletThrowSample[length];
                for (var tick = 0; tick < length; tick++)
                {
                    var keys = reader.ReadByte();
                    var direction = reader.ReadByte();
                    var throwing = reader.ReadBoolean();
                    var link = ReadPosition();
                    var flying = reader.ReadBoolean();
                    var item = ReadPosition();
                    var height = reader.ReadInt16();
                    var breaking = reader.ReadBoolean();
                    var impact = (reader.ReadByte(), reader.ReadByte());
                    samples[tick] = new(keys, direction, throwing, link,
                        flying ? new StoneFlightFrame(item, height) : null, breaking ? impact : null);
                }
                traces[i] = samples;
            }

            if (source.ReadByte() != -1)
                throw new InvalidDataException("Unexpected bytes after the Maku Road throw capture.");
            return new MakuBraceletThrowCapture(metatiles, art, traces);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated Maku Road throw capture.", error);
        }

        WalkingPosition ReadPosition()
        {
            var y = reader.ReadUInt16();
            return new WalkingPosition(reader.ReadUInt16(), y);
        }
    }
}
