namespace Oracle.Core;

public readonly record struct MakuPushSample(DPad Keys, WalkingPosition Link, WalkingPosition? Block,
    byte Source, byte Destination, byte Stair, byte SourceCollision, byte DestinationCollision,
    byte StairCollision, byte EnemyGate, byte RoomFlags, bool Puff, bool DescentRequested);

/// <summary>Original PPU patches and gameplay traces for the past Maku Road stairs.</summary>
public sealed class MakuPushCapture
{
    public const int PatchSize = 16;
    public const int ActorSize = RoomRevealPuff.Size;
    private const int ActorBytes = ActorSize * ActorSize * 4;

    private MakuPushCapture(byte[][] patches, byte[][] actors, MakuPushSample[][] traces,
        ushort room, WalkingPosition position, byte facing)
        => (PatchesRgb, ActorsRgba, Traces, ArrivalRoom, ArrivalPosition, ArrivalFacing) =
            (patches, actors, traces, room, position, facing);

    public byte[][] PatchesRgb { get; }
    public byte[][] ActorsRgba { get; }
    public IEnumerable<byte[]> RevealPuffRgba => ActorsRgba.Skip(1);
    public IReadOnlyList<MakuPushSample[]> Traces { get; }
    public ushort ArrivalRoom { get; }
    public WalkingPosition ArrivalPosition { get; }
    public byte ArrivalFacing { get; }

    /// <summary>Load the original push-and-stair fixture, rejecting unknown versions and identities.</summary>
    public static MakuPushCapture Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORPB"u8) ||
                reader.ReadByte() != 1 || reader.ReadByte() != 4 || reader.ReadByte() != 9)
                throw new InvalidDataException("Invalid Maku Road push capture header.");
            var count = reader.ReadByte();
            if (count is 0 or > 16)
                throw new InvalidDataException("Invalid Maku Road trace count.");
            var patches = ReadImages(3, PatchSize * PatchSize * 3);
            var actors = ReadImages(1 + RoomRevealPuff.Duration, ActorBytes);
            var traces = new MakuPushSample[count][];
            for (var index = 0; index < count; index++)
            {
                var length = reader.ReadByte();
                if (length == 0)
                    throw new InvalidDataException("Empty Maku Road push trace.");
                var samples = new MakuPushSample[length];
                for (var tick = 0; tick < length; tick++)
                {
                    var keys = (DPad)reader.ReadByte();
                    var link = ReadPosition();
                    var block = ReadPosition();
                    samples[tick] = new(keys, link, block == default ? null : block,
                        reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte(),
                        reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadBoolean(), reader.ReadBoolean());
                }
                traces[index] = samples;
            }
            var room = (ushort)((reader.ReadByte() << 8) | reader.ReadByte());
            var position = ReadPosition();
            var facing = reader.ReadByte();
            if (source.ReadByte() != -1)
                throw new InvalidDataException("Unexpected bytes after the Maku Road push capture.");
            return new MakuPushCapture(patches, actors, traces, room, position, facing);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated Maku Road push capture.", error);
        }

        byte[][] ReadImages(int count, int size)
        {
            var frames = new byte[count][];
            for (var i = 0; i < count; i++)
            {
                frames[i] = new byte[size];
                source.ReadExactly(frames[i]);
            }
            return frames;
        }

        WalkingPosition ReadPosition()
        {
            var y = reader.ReadUInt16();
            return new WalkingPosition(reader.ReadUInt16(), y);
        }
    }
}
