using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Four directions of unencumbered Seasons Link, captured from the native OAM and VRAM.</summary>
public sealed class LinkWalkSprite
{
    public const int Size = 24;
    public const int Anchor = 12;
    private const int PoseBytes = 1 + 8 + 64;

    private readonly byte[][][] _poses;
    private readonly int[] _loops;
    private readonly byte[] _palette;

    private LinkWalkSprite(byte[][][] poses, int[] loops, byte[] palette)
        => (_poses, _loops, _palette) = (poses, loops, palette);

    public static LinkWalkSprite Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORLW"u8) ||
                reader.ReadByte() != 1 || reader.ReadByte() != (byte)Game.Seasons)
                throw new InvalidDataException("Not a Seasons Link walk capture.");

            var palette = reader.ReadBytes(8);
            var poses = new byte[4][][];
            var loops = new int[4];
            for (var direction = 0; direction < poses.Length; direction++)
            {
                var count = reader.ReadByte();
                loops[direction] = reader.ReadByte();
                if (count is 0 or > 16 || loops[direction] >= count)
                    throw new InvalidDataException("Invalid Link walk sequence.");

                poses[direction] = new byte[count][];
                for (var frame = 0; frame < count; frame++)
                {
                    var bytes = reader.ReadBytes(PoseBytes);
                    if (bytes.Length != PoseBytes || bytes[0] == 0)
                        throw new InvalidDataException("Invalid Link walk pose.");

                    for (var offset = 1; offset <= 5; offset += 4)
                        if (bytes[offset] > Size - 16 || bytes[offset + 1] > Size - 8 ||
                            bytes[offset + 2] is not (0x70 or 0x72) ||
                            (bytes[offset + 3] & ~0x60) != 8)
                            throw new InvalidDataException("Unsupported Link walk hardware sprite.");

                    poses[direction][frame] = bytes;
                    if (direction > 0 && (count != poses[0].Length || loops[direction] != loops[0] ||
                                          bytes[0] != poses[0][frame][0]))
                        throw new InvalidDataException("Link walk timing must agree across directions.");
                }
            }

            if (source.ReadByte() != -1)
                throw new InvalidDataException("Unexpected bytes after the Link walk capture.");
            return new LinkWalkSprite(poses, loops, palette);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated Link walk capture.", error);
        }
    }

    public int FrameCount => _poses[0].Length;
    internal int LoopStart => _loops[0];
    internal int Duration(int frame) => _poses[0][frame][0];

    /// <summary>Decode the two 8×16 CGB sprites into one transparent playfield-relative image.</summary>
    public byte[] RenderRgba(int direction, int frame)
    {
        var pose = _poses[direction][frame];
        var pixels = new byte[Size * Size * 4];
        // At equal priority the lower OAM entry wins; draw it last.
        for (var entry = 5; entry >= 1; entry -= 4)
        {
            var top = pose[entry];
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

    /// <summary>Update before the frame's draw, using the same game angle as ground movement.</summary>
    public void Tick(byte angle, bool scrolling)
    {
        if (scrolling)
            return;

        if ((angle & 0x80) != 0)
        {
            Frame = 0;
            _remaining = sprite.Duration(0);
            return;
        }

        if (--_remaining == 0)
        {
            Frame++;
            if (Frame == sprite.FrameCount)
                Frame = sprite.LoopStart;
            _remaining = sprite.Duration(Frame);
        }

        var octant = (angle & 0x1c) >> 2;
        var facing = octant >> 1;
        if ((octant & 1) == 0 || ((facing - Direction + 1) & 2) != 0)
            Direction = facing;
    }
}
