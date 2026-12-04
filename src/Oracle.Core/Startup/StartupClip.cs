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

    public StartupClip(Stream source, Game game, StartupStage stage)
    {
        try
        {
            using var header = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
            if (!header.ReadBytes(4).AsSpan().SequenceEqual("ORSV"u8) || header.ReadByte() != 1 ||
                header.ReadByte() != (byte)game || header.ReadByte() != (byte)stage || header.ReadByte() != 2 ||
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
        for (int i = 0, j = 0; i < _pixels.Length; i += 2, j += 3)
        {
            var value = _pixels[i] | _pixels[i + 1] << 8;
            var r = (value >> 11) & 31;
            var g = (value >> 5) & 63;
            var b = value & 31;
            rgb[j] = (byte)((r << 3) | (r >> 2));
            rgb[j + 1] = (byte)((g << 2) | (g >> 4));
            rgb[j + 2] = (byte)((b << 3) | (b >> 2));
        }
    }
}
