using System.IO.Compression;

namespace Oracle.Core;

public enum StartupStage : byte { Logo, Movie, Title }

/// <summary>One streaming presentation at the original 160×144 resolution.</summary>
public sealed class StartupClip : IDisposable
{
    public const int Width = 160;
    public const int Height = 144;
    public const int FrameBytes = Width * Height * 2;
    private readonly ZLibStream _frames;
    private readonly byte[] _pixels = new byte[FrameBytes];

    public StartupClip(Stream source, Game game, StartupStage stage) : this(source, game, (byte)stage) { }

    public StartupClip(Stream source, Game game, byte segment)
    {
        try
        {
            using var header = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
            if (!header.ReadBytes(4).AsSpan().SequenceEqual("ORSV"u8) || header.ReadByte() != 1 ||
                header.ReadByte() != (byte)game || header.ReadByte() != segment || header.ReadByte() != 2 ||
                header.ReadUInt16() != Width || header.ReadUInt16() != Height)
                throw new InvalidDataException("Invalid Oracle startup clip.");
            Length = header.ReadInt32();
            if (Length is <= 0 or > 10000)
                throw new InvalidDataException("Invalid Oracle startup clip length.");
            _frames = new ZLibStream(source, CompressionMode.Decompress);
        }
        catch
        {
            source.Dispose();
            throw;
        }
    }

    public int Length { get; }
    public int Position { get; private set; }
    public ReadOnlySpan<byte> Pixels => _pixels;

    public bool Advance()
    {
        if (Position >= Length)
            throw new InvalidOperationException("The startup clip is finished.");
        var command = _frames.ReadByte();
        if (command == 1)
            _frames.ReadExactly(_pixels);
        else if (command != 0 || Position == 0)
            throw new InvalidDataException("Invalid Oracle startup frame.");
        if (++Position == Length && _frames.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the Oracle startup clip.");
        return command == 1;
    }

    public void Dispose() => _frames.Dispose();

    /// <summary>Decode the original packed capture for a runtime texture.</summary>
    public void CopyRgb(Span<byte> rgb)
    {
        if (rgb.Length != Width * Height * 3)
            throw new ArgumentException("Expected a complete RGB frame.", nameof(rgb));
        DecodeRgb565(_pixels, rgb);
    }

    /// <summary>Apply a hardware white fade to original five-bit palette components.</summary>
    public void CopyWhiteFadeRgb(Span<byte> rgb, int offset)
    {
        if (offset == 0)
        {
            CopyRgb(rgb);
            return;
        }
        if (rgb.Length != Width * Height * 3 || offset is < 0 or > 31)
            throw new ArgumentException("Expected a complete RGB frame and a five-bit white offset.");
        for (int i = 0, j = 0; i < _pixels.Length; i += 2, j += 3)
        {
            var value = _pixels[i] | _pixels[i + 1] << 8;
            var r = Math.Min(31, (value >> 11) + offset);
            var g = Math.Min(31, ((value >> 6) & 31) + offset) << 1;
            var b = Math.Min(31, (value & 31) + offset);
            rgb[j] = (byte)((r << 3) | (r >> 2));
            rgb[j + 1] = (byte)((g << 2) | (g >> 4));
            rgb[j + 2] = (byte)((b << 3) | (b >> 2));
        }
    }

    /// <summary>Decode original full or partial RGB565 scanlines for display.</summary>
    public static void DecodeRgb565(ReadOnlySpan<byte> pixels, Span<byte> rgb)
    {
        if ((pixels.Length & 1) != 0 || rgb.Length != pixels.Length / 2 * 3)
            throw new ArgumentException("Expected an RGB destination matching the packed pixels.", nameof(rgb));
        for (int i = 0, j = 0; i < pixels.Length; i += 2, j += 3)
        {
            var value = pixels[i] | pixels[i + 1] << 8;
            var r = (value >> 11) & 31;
            var g = (value >> 5) & 63;
            var b = value & 31;
            rgb[j] = (byte)((r << 3) | (r >> 2));
            rgb[j + 1] = (byte)((g << 2) | (g >> 4));
            rgb[j + 2] = (byte)((b << 3) | (b >> 2));
        }
    }
}
