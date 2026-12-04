using System.IO.Compression;

namespace Oracle.Core;

/// <summary>Original file menu audio and the sample-accurate bounds of its repeating section.</summary>
public sealed record FileMenuMusic(int LoopStart, byte[] Pcm)
{
    public const int SampleRate = 32768;
    private const int BytesPerSample = 4;
    public int Samples => Pcm.Length / BytesPerSample;

    public static FileMenuMusic Read(Stream source, Game game)
    {
        using (source)
        using (var header = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            if (!header.ReadBytes(4).AsSpan().SequenceEqual("ORMS"u8) || header.ReadByte() != 1 || header.ReadByte() != (byte)game)
                throw new InvalidDataException("Invalid Oracle file menu soundtrack.");
            var start = header.ReadInt32();
            var end = header.ReadInt32();
            if (start <= 0 || end <= start || end > SampleRate * 30)
                throw new InvalidDataException("Invalid file menu loop bounds.");
            using var compressed = new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true);
            var pcm = new byte[end * BytesPerSample];
            compressed.ReadExactly(pcm);
            if (compressed.ReadByte() != -1)
                throw new InvalidDataException("Unexpected file menu sound samples.");
            return new(start, pcm);
        }
    }
}
