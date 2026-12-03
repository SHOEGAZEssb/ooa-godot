namespace Oracle.Core;

/// <summary>Native PPU captures of the visible rescued tree and its blossom.</summary>
public sealed class MakuTreeArtwork
{
    public const int Left = 56;
    public const int Top = 0;
    public const int Width = 72;
    public const int Height = 64;
    private const int PoseBytes = Width * Height * 4;

    private readonly byte[][] _poses;
    private readonly PoseFrame[] _frames;
    private readonly int _loop;
    private readonly record struct PoseFrame(byte Duration, byte Pose);

    private MakuTreeArtwork(byte[][] poses, PoseFrame[] frames, int loop)
        => (_poses, _frames, _loop) = (poses, frames, loop);

    public int PoseCount => _poses.Length;

    public ReadOnlySpan<byte> RenderRgba(int pose) => _poses[pose];

    public MakuTreeActor CreateActor() => new(this);

    public static MakuTreeArtwork Read(Stream source, byte storyState)
    {
        if (storyState is not (4 or 7))
            throw new ArgumentOutOfRangeException(nameof(storyState));

        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!reader.ReadBytes(9).AsSpan().SequenceEqual("ORMK\x01\x38\x00\x48\x40"u8))
                throw new InvalidDataException("Not a rescued Ages Maku artwork capture.");

            var quiet = ReadSequence(reader, 4);
            var frowning = ReadSequence(reader, 7);
            if (source.ReadByte() != -1)
                throw new InvalidDataException("Unexpected bytes after the rescued Maku capture.");
            return storyState == 4 ? quiet : frowning;
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated rescued Maku artwork capture.", error);
        }
    }

    private static MakuTreeArtwork ReadSequence(BinaryReader reader, byte expectedState)
    {
        var state = reader.ReadByte();
        var loop = reader.ReadByte();
        var frameCount = reader.ReadByte();
        var poseCount = reader.ReadByte();
        if (state != expectedState || frameCount is 0 or > 16 || loop >= frameCount ||
            poseCount is 0 || poseCount > frameCount)
            throw new InvalidDataException("Invalid Maku expression sequence.");

        var frames = new PoseFrame[frameCount];
        for (var index = 0; index < frames.Length; index++)
        {
            frames[index] = new PoseFrame(reader.ReadByte(), reader.ReadByte());
            if (frames[index].Duration == 0 || frames[index].Pose >= poseCount)
                throw new InvalidDataException("Invalid Maku expression frame.");
        }
        var poses = new byte[poseCount][];
        for (var index = 0; index < poses.Length; index++)
        {
            poses[index] = reader.ReadBytes(PoseBytes);
            if (poses[index].Length != PoseBytes)
                throw new InvalidDataException("Truncated Maku expression pose.");
        }
        return new MakuTreeArtwork(poses, frames, loop);
    }

    /// <summary>Room-local idle visuals, admitted with the room and reset on re-entry.</summary>
    public sealed class MakuTreeActor
    {
        private readonly MakuTreeArtwork _art;
        private int _frame;
        private int _ticks;

        internal MakuTreeActor(MakuTreeArtwork art) => _art = art;

        public bool IsVisible { get; private set; }
        public int? Pose => IsVisible ? _art._frames[_frame].Pose : null;

        public void Tick(byte room)
        {
            if (room != MakuWalk.TreeRoom)
            {
                IsVisible = false;
                return;
            }

            if (!IsVisible)
            {
                IsVisible = true;
                _frame = 0;
                _ticks = _art._frames[_frame].Duration;
                return;
            }

            if (--_ticks > 0)
                return;
            _frame++;
            if (_frame == _art._frames.Length)
                _frame = _art._loop;
            _ticks = _art._frames[_frame].Duration;
        }
    }
}
