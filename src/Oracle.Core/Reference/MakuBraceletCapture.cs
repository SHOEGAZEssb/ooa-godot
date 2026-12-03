namespace Oracle.Core;

public readonly record struct BraceletSample(byte Keys, BraceletStage Stage, byte Tile, byte Collision,
    byte X, byte Y, sbyte StoneHeight);

/// <summary>Native PPU images and independent item traces for the $0403 fixture.</summary>
public sealed class MakuBraceletCapture
{
    public const byte StoneTile = 0x37;
    public static WalkingPosition Start => new(0x7800, 0x4200);
    public const int PoseSize = 40;
    public const int Anchor = 20;
    public const int FloorSize = 16;
    public const int LiftFrames = 26;
    public const int CarryFrames = 13;
    private const int PoseBytes = PoseSize * PoseSize * 4;

    private MakuBraceletCapture(byte[] floor, byte[][] poses, BraceletSample[][] traces)
        => (FloorRgb, PosesRgba, Traces) = (floor, poses, traces);

    public LiftableStonePlacement Placement
    {
        get
        {
            var initial = Traces[0][0];
            var lifted = Traces.SelectMany(trace => trace).First(sample => sample.Stage == BraceletStage.Lifting && sample.Collision == 0);
            return new(StoneTile, initial.Tile, initial.Collision, lifted.Tile);
        }
    }

    public byte[] FloorRgb { get; }
    public byte[][] PosesRgba { get; }
    public IReadOnlyList<BraceletSample[]> Traces { get; }

    public static MakuBraceletCapture Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORBR"u8) ||
                reader.ReadByte() != 1 || reader.ReadByte() != 4 || reader.ReadByte() != 3 ||
                reader.ReadByte() != StoneTile ||
                reader.ReadByte() != PoseSize || reader.ReadByte() != Anchor ||
                reader.ReadByte() != LiftFrames || reader.ReadByte() != 4 * CarryFrames)
                throw new InvalidDataException("Invalid Maku Road bracelet capture header.");
            var traceCount = reader.ReadByte();
            if (traceCount is < 1 or > 16)
                throw new InvalidDataException("Invalid Maku Road bracelet trace count.");

            var floor = new byte[FloorSize * FloorSize * 3];
            source.ReadExactly(floor);
            var poses = new byte[LiftFrames + 4 * CarryFrames][];
            for (var i = 0; i < poses.Length; i++)
            {
                poses[i] = new byte[PoseBytes];
                source.ReadExactly(poses[i]);
            }

            var traces = new BraceletSample[traceCount][];
            for (var i = 0; i < traces.Length; i++)
            {
                var length = reader.ReadByte();
                if (length == 0)
                    throw new InvalidDataException("Empty Maku Road bracelet trace.");
                var samples = new BraceletSample[length];
                for (var tick = 0; tick < length; tick++)
                    samples[tick] = new BraceletSample(reader.ReadByte(), (BraceletStage)reader.ReadByte(),
                        reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadSByte());
                traces[i] = samples;
            }

            if (source.ReadByte() != -1)
                throw new InvalidDataException("Unexpected bytes after the Maku Road bracelet capture.");
            return new MakuBraceletCapture(floor, poses, traces);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated Maku Road bracelet capture.", error);
        }
    }
}
