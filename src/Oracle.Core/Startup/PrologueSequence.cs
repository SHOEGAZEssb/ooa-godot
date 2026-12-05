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
public sealed class PrologueSequence
{
    // Prologue captures retain one full cursor cycle, but its first frame already accepts A/B.
    public const int CapturedWaitFrames = 31;
    private const FrontendInput ConfirmButtons = FrontendInput.A | FrontendInput.B;
    private readonly IReadOnlyList<int> _lengths;
    private FrontendInput _previous = ConfirmButtons;

    public PrologueSequence(IReadOnlyList<int> lengths)
    {
        if (lengths.Count == 0 || lengths[^1] <= 0 ||
            lengths.Take(lengths.Count - 1).Any(length => length <= CapturedWaitFrames))
            throw new ArgumentException("Expected a complete prologue with captured wait frames.", nameof(lengths));
        _lengths = lengths;
    }

    public int Segment { get; private set; }
    public int Frame { get; private set; }
    public bool Waiting => !Complete && Segment < _lengths.Count - 1 &&
        Frame >= _lengths[Segment] - CapturedWaitFrames;
    public bool Complete { get; private set; }

    public void Tick(FrontendInput buttons)
    {
        var pressed = buttons & ~_previous & ConfirmButtons;
        _previous = buttons;
        if (Complete)
            return;
        if (Waiting && pressed != 0)
        {
            Segment++;
            Frame = 1;
        }
        else if (Frame < _lengths[Segment])
            Frame++;
        else if (!Waiting)
            Complete = true;
    }
}
