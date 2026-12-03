using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Walk and wall-push poses of unencumbered Link, captured from the native OAM and VRAM.</summary>
public sealed class LinkWalkSprite
{
    public const int Size = 24;
    public const int Anchor = 12;
    private const int PoseBytes = 1 + 8 + 64;

    private readonly byte[][][] _poses;
    private readonly int _loopStart;
    private readonly byte[] _palette;
    private readonly byte[][] _falling;

    private LinkWalkSprite(byte[][][] poses, int loopStart, byte[] palette, byte[][] falling)
        => (_poses, _loopStart, _palette, _falling) = (poses, loopStart, palette, falling);

    public static LinkWalkSprite Read(Stream source, Game game = Game.Seasons)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORLW"u8) ||
                reader.ReadByte() != 3 || reader.ReadByte() != (byte)game)
                throw new InvalidDataException($"Not a {game} Link walk capture.");

            var palette = reader.ReadBytes(8);
            var poses = new byte[8][][];
            var loopStart = 0;
            for (var sequence = 0; sequence < poses.Length; sequence++)
            {
                var count = reader.ReadByte();
                var loop = reader.ReadByte();
                if (sequence == 0)
                    loopStart = loop;
                if (count is 0 or > 16 || loop >= count ||
                    (sequence > 0 && (count != poses[0].Length || loop != loopStart)))
                    throw new InvalidDataException("Invalid Link walk sequence.");

                poses[sequence] = new byte[count][];
                for (var frame = 0; frame < count; frame++)
                {
                    var bytes = ReadPose(reader, allowSingle: false);
                    poses[sequence][frame] = bytes;
                    if (sequence > 0 && bytes[0] != poses[0][frame][0])
                        throw new InvalidDataException("Link walk timing must agree across sequences.");
                }
            }

            var falling = new byte[3][];
            for (var frame = 0; frame < falling.Length; frame++)
                falling[frame] = ReadPose(reader, allowSingle: true);

            if (source.ReadByte() != -1)
                throw new InvalidDataException("Unexpected bytes after the Link walk capture.");
            return new LinkWalkSprite(poses, loopStart, palette, falling);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated Link walk capture.", error);
        }
    }

    private static byte[] ReadPose(BinaryReader reader, bool allowSingle)
    {
        var bytes = reader.ReadBytes(PoseBytes);
        if (bytes.Length != PoseBytes || bytes[0] == 0)
            throw new InvalidDataException("Invalid Link pose.");

        for (var offset = 1; offset <= 5; offset += 4)
        {
            if (allowSingle && offset == 5 && bytes[offset] == 0xff)
                continue;
            if (bytes[offset] > Size - 16 || bytes[offset + 1] > Size - 8 ||
                bytes[offset + 2] is not (0x70 or 0x72) ||
                (bytes[offset + 3] & ~0x60) != 8)
                throw new InvalidDataException("Unsupported Link hardware sprite.");
        }

        return bytes;
    }

    public int FrameCount => _poses[0].Length;
    internal int LoopStart => _loopStart;
    internal int Duration(int frame) => _poses[0][frame][0];

    /// <summary>Decode the two 8×16 CGB sprites into one transparent playfield-relative image.</summary>
    public byte[] RenderRgba(int direction, int frame, bool pushing = false)
        => Render(_poses[(pushing ? 4 : 0) + direction][frame]);

    public byte[] RenderFallRgba(int frame) => Render(_falling[frame]);

    private byte[] Render(byte[] pose)
    {
        var pixels = new byte[Size * Size * 4];
        // At equal priority the lower OAM entry wins; draw it last.
        for (var entry = 5; entry >= 1; entry -= 4)
        {
            var top = pose[entry];
            if (top == 0xff)
                continue;
            var left = pose[entry + 1];
            var tile = 9 + (pose[entry + 2] - 0x70) * 16;
            var attributes = pose[entry + 3];
            for (var y = 0; y < 16; y++)
            {
                var row = tile + ((attributes & 0x40) == 0 ? y : 15 - y) * 2;
                for (var x = 0; x < 8; x++)
                {
                    var bit = (attributes & 0x20) == 0 ? 7 - x : x;
                    var color = ((pose[row] >> bit) & 1) | (((pose[row + 1] >> bit) & 1) << 1);
                    if (color == 0)
                        continue;

                    var rgb555 = BinaryPrimitives.ReadUInt16LittleEndian(_palette.AsSpan(color * 2, 2));
                    var pixel = ((top + y) * Size + left + x) * 4;
                    pixels[pixel] = (byte)((rgb555 & 31) << 3);
                    pixels[pixel + 1] = (byte)(((rgb555 >> 5) & 31) << 3);
                    pixels[pixel + 2] = (byte)(((rgb555 >> 10) & 31) << 3);
                    pixels[pixel + 3] = 255;
                }
            }
        }

        return pixels;
    }
}

/// <summary>Native ordinary walking clock: stand resets, walk advances, and scroll freezes.</summary>
public sealed class LinkWalkPose(LinkWalkSprite sprite, int direction)
{
    private int _remaining = sprite.Duration(0);

    public int Direction { get; private set; } = direction;
    public int Frame { get; private set; }
    public bool Pushing { get; private set; }

    public void Reset(int direction)
    {
        Direction = direction;
        Frame = 0;
        Pushing = false;
        _remaining = sprite.Duration(0);
    }

    public void SetFacing(int direction) => Direction = direction;

    internal static int FacingFromAngle(int previous, byte angle)
    {
        if ((angle & 0x80) != 0)
            return previous;
        var octant = (angle & 0x1c) >> 2;
        var facing = octant >> 1;
        return (octant & 1) == 0 || ((facing - previous + 1) & 2) != 0 ? facing : previous;
    }

    /// <summary>Update before the frame's draw, using the same game angle as ground movement.</summary>
    public void Tick(byte angle, bool scrolling, DPad buttons = DPad.None, byte adjacentWalls = 0)
    {
        Pushing = false;
        if (scrolling)
            return;

        if ((angle & 0x80) != 0)
        {
            Frame = 0;
            _remaining = sprite.Duration(0);
        }
        else
        {
            if (--_remaining == 0)
            {
                Frame++;
                if (Frame == sprite.FrameCount)
                    Frame = sprite.LoopStart;
                _remaining = sprite.Duration(Frame);
            }

            Direction = FacingFromAngle(Direction, angle);
        }

        // The native frame loader reads the pre-move probe mask but the new
        // facing. Both probes in that direction and its held key are required.
        var (key, mask) = Direction switch
        {
            0 => (DPad.Up, 0xc0),
            1 => (DPad.Right, 0x03),
            2 => (DPad.Down, 0x30),
            3 => (DPad.Left, 0x0c),
            _ => throw new InvalidOperationException("Invalid Link facing."),
        };
        Pushing = (buttons & key) != 0 && (adjacentWalls & mask) == mask;
    }
}
