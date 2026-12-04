using System.IO.Compression;

namespace Oracle.Core;

/// <summary>PCM captured from a native audio command, with the original repeating section if present.</summary>
public sealed record NativeSoundClip(int LoopStart, byte[] Pcm)
{
    public readonly record struct Voice(byte Channel, byte Priority, byte HeldUpdates);

    public const int SampleRate = 32768;
    public const int FirstEffect = 0x4c;
    private const int BytesPerSample = 4;
    public int Samples => Pcm.Length / BytesPerSample;
    public bool Loops => LoopStart >= 0;
    public Voice? EffectVoice { get; private init; }

    public static NativeSoundClip Read(Stream source, Game game, byte command)
    {
        using var header = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!header.ReadBytes(4).AsSpan().SequenceEqual("ORAU"u8))
            throw new InvalidDataException("This is not a native audio clip.");
        var version = header.ReadByte();
        if (version is not (1 or 2) || header.ReadByte() != (byte)game || header.ReadByte() != command)
            throw new InvalidDataException("This audio clip does not match the requested game and command.");
        var loop = header.ReadInt32();
        var end = header.ReadInt32();
        if (end <= 0 || end > 180 * SampleRate || loop >= end ||
            (command < FirstEffect ? loop < 0 : loop != -1))
            throw new InvalidDataException("Invalid native audio playback bounds.");
        Voice? voice = null;
        if (version == 2)
        {
            voice = new Voice(header.ReadByte(), header.ReadByte(), header.ReadByte());
            if (command < FirstEffect || voice.Value.Channel is not (2 or 3 or 5 or 7) ||
                voice.Value.Priority is 0 or > 16 || voice.Value.HeldUpdates == 0)
                throw new InvalidDataException("Invalid native effect voice.");
        }
        using var compressed = new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true);
        var pcm = new byte[end * BytesPerSample];
        compressed.ReadExactly(pcm);
        if (compressed.ReadByte() != -1)
            throw new InvalidDataException("Unexpected samples after the requested audio clip.");
        return new(loop, pcm) { EffectVoice = voice };
    }
}
