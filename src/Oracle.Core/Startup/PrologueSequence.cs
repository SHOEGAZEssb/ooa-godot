using System.IO.Compression;

namespace Oracle.Core;

/// <summary>The playable state reached by completing the original opening.</summary>
public readonly record struct PrologueLanding(LayoutAddress Room, WalkingPosition Position, byte Facing, byte Variant);

/// <summary>Release-specific media and room handoff, consumed by a game-independent frontend.</summary>
public sealed record ProloguePresentation(byte SegmentCount, PrologueLanding Landing, byte[] Hud)
{
    public const int HudHeight = 16;

    public static ProloguePresentation Read(Stream source, Game game, byte speed)
    {
        using (source)
        using (var header = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            if (!header.ReadBytes(4).AsSpan().SequenceEqual("ORPR"u8) || header.ReadByte() != 1 ||
                header.ReadByte() != (byte)game || header.ReadByte() != speed || speed > 4)
                throw new InvalidDataException("Invalid Oracle prologue index.");
            var segments = header.ReadByte();
            var group = header.ReadByte();
            var room = header.ReadByte();
            var x = header.ReadByte();
            var y = header.ReadByte();
            var facing = header.ReadByte();
            var variant = header.ReadByte();
            if (segments is 0 or > 32 || group > 7 || x >= StartupClip.Width || y >= StartupClip.Height - HudHeight ||
                facing > 3 || variant > 3)
                throw new InvalidDataException("Invalid Oracle prologue landing.");
            using var compressedHud = new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true);
            var pixels = new byte[StartupClip.Width * HudHeight * 2];
            compressedHud.ReadExactly(pixels);
            if (compressedHud.ReadByte() != -1)
                throw new InvalidDataException("Unexpected bytes after the Oracle prologue HUD.");
            return new(segments, new(new(group, room), new((ushort)(x << 8), (ushort)(y << 8)), facing, variant), pixels);
        }
    }
}

/// <summary>Clips may wait for a fresh A/B press between native dialogue pages.</summary>
public sealed class PrologueSequence(IReadOnlyList<int> lengths)
{
    private const FrontendInput ConfirmButtons = FrontendInput.A | FrontendInput.B;
    private FrontendInput _previous = ConfirmButtons;
    public int Segment { get; private set; }
    public int Frame { get; private set; }
    public bool Waiting => !Complete && Segment < lengths.Count - 1 && Frame == lengths[Segment];
    public bool Complete { get; private set; }

    public void Tick(FrontendInput buttons)
    {
        var pressed = buttons & ~_previous & ConfirmButtons;
        _previous = buttons;
        if (Complete)
            return;
        if (Waiting)
        {
            if (pressed != 0)
            {
                Segment++;
                Frame = 1;
            }
        }
        else if (Frame < lengths[Segment])
            Frame++;
        else
            Complete = true;
    }
}
