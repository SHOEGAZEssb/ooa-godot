using System.IO.Compression;

namespace Oracle.Core;

/// <summary>The native normal save screen, independent of the slot and the current room.</summary>
public sealed class SaveMenuArt
{
    private const int FrameBytes = StartupClip.Width * StartupClip.Height * 2;
    private readonly byte[] _images;

    private SaveMenuArt(byte[] images) => _images = images;

    public static SaveMenuArt Read(Stream source)
    {
        Span<byte> header = stackalloc byte[5];
        source.ReadExactly(header);
        if (!header.SequenceEqual("ORSM\x01"u8))
            throw new InvalidDataException("Invalid native save menu artwork.");
        using var decoded = new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true);
        var images = new byte[FrameBytes * 4];
        decoded.ReadExactly(images);
        if (decoded.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the save menu artwork.");
        return new(images);
    }

    internal ReadOnlySpan<byte> SourceFrame(SaveMenuChoice? cursor)
    {
        var index = cursor is { } choice ? (int)choice + 1 : 0;
        if ((uint)index >= 4u)
            throw new ArgumentOutOfRangeException(nameof(cursor));
        return _images.AsSpan(index * FrameBytes, FrameBytes);
    }

    public void CopyRgb(SaveMenuChoice? cursor, Span<byte> destination)
    {
        if (destination.Length != StartupClip.Width * StartupClip.Height * 3)
            throw new ArgumentException("Expected one native screen.", nameof(destination));
        StartupClip.DecodeRgb565(SourceFrame(cursor), destination);
    }
}
