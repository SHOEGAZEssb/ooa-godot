using System.IO.Compression;

namespace Oracle.Core;

/// <summary>Four synchronized stereo tracks and their note onsets from the original sound driver.</summary>
public sealed class NativeMusicVoices
{
    public const int Count = 4;

    public sealed record Track(NativeSoundClip Clip, int[] NoteStarts);

    public IReadOnlyList<Track> Tracks { get; }
    public int LoopStart { get; }
    public int Samples { get; }

    private NativeMusicVoices(Track[] tracks, int loopStart, int samples)
        => (Tracks, LoopStart, Samples) = (tracks, loopStart, samples);

    /// <summary>Read a score whose four stems share a sample count and optional loop.</summary>
    public static NativeMusicVoices Read(Stream input, Game game, byte command)
    {
        using var reader = new BinaryReader(input, System.Text.Encoding.UTF8, leaveOpen: true);
        if (command is 0 or >= NativeSoundClip.FirstEffect ||
            !reader.ReadBytes(5).AsSpan().SequenceEqual("ORAV\x01"u8) ||
            reader.ReadByte() != (byte)game || reader.ReadByte() != command)
            throw new InvalidDataException("This music voice pack does not match the requested game and command.");
        var loop = reader.ReadInt32();
        var samples = reader.ReadInt32();
        if (loop < -1 || samples <= 0 || samples <= loop || samples > 180 * NativeSoundClip.SampleRate)
            throw new InvalidDataException("Invalid music playback bounds.");

        var tracks = new Track[Count];
        for (var voice = 0; voice < Count; voice++)
        {
            var noteStarts = new int[reader.ReadUInt16()];
            var prior = -1;
            for (var index = 0; index < noteStarts.Length; index++)
            {
                var sample = reader.ReadInt32();
                if (sample <= prior || sample >= samples)
                    throw new InvalidDataException("Invalid note positions in a native music voice.");
                noteStarts[index] = prior = sample;
            }

            var compressed = reader.ReadInt32();
            if (compressed <= 0 || compressed > samples * 4 + 0x10000)
                throw new InvalidDataException("Invalid encoded length for a native music voice.");
            var block = reader.ReadBytes(compressed);
            if (block.Length != compressed)
                throw new EndOfStreamException("Truncated native music voice.");
            using var packed = new MemoryStream(block, writable: false);
            using var zlib = new ZLibStream(packed, CompressionMode.Decompress);
            var pcm = new byte[samples * 4];
            zlib.ReadExactly(pcm);
            if (zlib.ReadByte() != -1)
                throw new InvalidDataException("Unexpected samples after the requested music voice.");
            tracks[voice] = new Track(new NativeSoundClip(loop, pcm), noteStarts);
        }

        if (input.ReadByte() != -1)
            throw new InvalidDataException("Unexpected data after the native music voices.");
        return new(tracks, loop, samples);
    }

    /// <summary>Find a note onset between successive score positions, including a loop wrap.</summary>
    public bool HasNoteSince(int voice, int before, int now)
    {
        var notes = Tracks[voice].NoteStarts;
        if (now >= before)
            return HasNoteBetween(before, now);
        return LoopStart >= 0 && (HasNoteBetween(before, Samples - 1) || HasNoteBetween(LoopStart - 1, now));

        bool HasNoteBetween(int after, int through)
        {
            var index = Array.BinarySearch(notes, after + 1);
            if (index < 0)
                index = ~index;
            return index < notes.Length && notes[index] <= through;
        }
    }
}
