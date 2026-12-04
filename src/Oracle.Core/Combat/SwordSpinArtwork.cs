using System.IO.Compression;

namespace Oracle.Core;

/// <summary>Grounded sword charge palettes and every rotating blade step, captured from the active ROM.</summary>
public sealed class SwordSpinArtwork
{
    public const int Size = 64;
    private const int FrameSize = Size * Size * 4;
    private readonly ushort[,] _charging;
    private readonly SpinStep[,] _spinning;
    private readonly byte[][] _art;

    private SwordSpinArtwork(int chargeTicks, ushort[,] charging, SpinStep[,] spinning, byte[][] art)
        => (ChargeTicks, _charging, _spinning, _art) = (chargeTicks, charging, spinning, art);

    public int ChargeTicks { get; }
    public int SpinTicks => _spinning.GetLength(1);
    public int Frames => _art.Length;

    public int PoseIndex(int facing, LinkSwordSwing swing) => swing.SpinningTick >= 0
        ? _spinning[facing, swing.SpinningTick].Pose
        : _charging[facing, swing.ChargedTick < 0 ? 0 : 1 + swing.ChargedTick % (_charging.GetLength(1) - 1)];

    public byte[] Pose(int index) => _art[index].ToArray();

    public byte RotationAt(int facing, int tick) => _spinning[facing, tick].Rotation;

    public SpinBlade BladeAt(WalkingPosition link, int facing, int tick)
    {
        var step = _spinning[facing, tick];
        var center = new WalkingPosition(unchecked((ushort)(((link.X >> 8) + step.X) << 8)),
            unchecked((ushort)(((link.Y >> 8) + step.Y) << 8)));
        return new(step.Rotation, new(center, step.RadiusY, step.RadiusX, step.Damage));
    }

    public static SwordSpinArtwork Read(Stream source, Game game)
    {
        using var input = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!input.ReadBytes(5).AsSpan().SequenceEqual("ORQV\x01"u8) || input.ReadByte() != (byte)game)
                throw new InvalidDataException("Invalid grounded sword-spin pack identity.");
            var chargeTicks = input.ReadByte();
            var paletteTicks = input.ReadByte();
            var spinTicks = input.ReadByte();
            var frames = input.ReadUInt16();
            if (chargeTicks is < 1 or > 90 || paletteTicks is < 1 or > 16 || spinTicks is < 8 or > 64 || frames is < 1 or > 256)
                throw new InvalidDataException("Invalid grounded sword-spin timing.");
            var charging = new ushort[4, paletteTicks + 1];
            var spinning = new SpinStep[4, spinTicks];
            for (var facing = 0; facing < 4; facing++)
            {
                for (var tick = 0; tick <= paletteTicks; tick++)
                    charging[facing, tick] = ReadPose();
                for (var tick = 0; tick < spinTicks; tick++)
                {
                    var step = new SpinStep(input.ReadByte(), input.ReadSByte(), input.ReadSByte(),
                        input.ReadByte(), input.ReadByte(), input.ReadByte(), ReadPose());
                    if (step.Rotation >= 8 || Math.Abs((int)step.X) >= Size / 2 || Math.Abs((int)step.Y) >= Size / 2 ||
                        step is { RadiusY: 0 } or { RadiusX: 0 } or { Damage: 0 })
                        throw new InvalidDataException("Invalid grounded sword-spin blade.");
                    spinning[facing, tick] = step;
                }
            }

            using var compressed = new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true);
            var art = new byte[frames][];
            for (var frame = 0; frame < art.Length; frame++)
            {
                art[frame] = new byte[FrameSize];
                compressed.ReadExactly(art[frame]);
                if (!art[frame].Any(pixel => pixel != 0))
                    throw new InvalidDataException("Blank grounded sword-spin pose.");
            }
            if (compressed.ReadByte() != -1)
                throw new InvalidDataException("Unexpected grounded sword-spin artwork data.");
            return new(chargeTicks, charging, spinning, art);

            ushort ReadPose()
            {
                var index = input.ReadUInt16();
                return index < frames ? index : throw new InvalidDataException("Invalid grounded sword-spin pose index.");
            }
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated grounded sword-spin artwork.", error);
        }
    }

    private readonly record struct SpinStep(byte Rotation, sbyte Y, sbyte X, byte RadiusY, byte RadiusX, byte Damage, ushort Pose);
}

public readonly record struct SpinBlade(byte Rotation, SwordBlade Blade);
