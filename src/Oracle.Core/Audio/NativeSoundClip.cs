using System.IO.Compression;

namespace Oracle.Core;

/// <summary>PCM captured from a native audio command, with the original repeating section if present.</summary>
public sealed record NativeSoundClip(int LoopStart, byte[] Pcm)
{
    public const int SampleRate = 32768;
    public const int FirstEffect = 0x4c;
    private const int BytesPerSample = 4;
    public int Samples => Pcm.Length / BytesPerSample;
    public bool Loops => LoopStart >= 0;

    public static NativeSoundClip Read(Stream source, Game game, byte command)
    {
        using var header = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!header.ReadBytes(5).AsSpan().SequenceEqual("ORAU\x01"u8) ||
            header.ReadByte() != (byte)game || header.ReadByte() != command)
            throw new InvalidDataException("This audio clip does not match the requested game and command.");
        var loop = header.ReadInt32();
        var end = header.ReadInt32();
        if (end <= 0 || end > 180 * SampleRate || loop >= end ||
            (command < FirstEffect ? loop < 0 : loop != -1))
            throw new InvalidDataException("Invalid native audio playback bounds.");
        using var compressed = new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true);
        var pcm = new byte[end * BytesPerSample];
        compressed.ReadExactly(pcm);
        if (compressed.ReadByte() != -1)
            throw new InvalidDataException("Unexpected samples after the requested audio clip.");
        return new(loop, pcm);
    }
}
