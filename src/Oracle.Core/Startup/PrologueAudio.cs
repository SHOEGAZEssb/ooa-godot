namespace Oracle.Core;

/// <summary>Original score, volume and effect commands indexed by the presented prologue frame.</summary>
public sealed class PrologueAudio
{
    internal readonly record struct Update(byte Volume, byte[] Commands);
    private readonly Update[][] _tracks;

    private PrologueAudio(Update[][] tracks) => _tracks = tracks;

    /// <summary>All assets required to play the timeline without falling back to baked audio.</summary>
    public IEnumerable<byte> SoundAssets => _tracks.SelectMany(track => track)
        .SelectMany(update => update.Commands).Where(command => command < 0xf0).Distinct();

    /// <summary>Read the audio track that belongs to the selected game's prologue and text speed.</summary>
    public static PrologueAudio Read(Stream stream, Game game, byte speed, byte segmentCount)
    {
        using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORPA\x01"u8) || reader.ReadByte() != (byte)game ||
            reader.ReadByte() != speed || reader.ReadByte() != segmentCount)
            throw new InvalidDataException("This audio timeline does not match the prologue.");
        var tracks = new Update[segmentCount][];
        for (var segment = 0; segment < segmentCount; segment++)
        {
            var count = reader.ReadUInt16();
            if (count is 0 or > 10000)
                throw new InvalidDataException("Invalid prologue audio duration.");
            var track = tracks[segment] = new Update[count];
            for (var frame = 0; frame < count; frame++)
            {
                var volume = reader.ReadByte();
                var commands = reader.ReadByte();
                if (volume > 3 || commands > 15)
                    throw new InvalidDataException("Invalid prologue audio update.");
                var bytes = reader.ReadBytes(commands);
                if (bytes.Length != commands || bytes.Any(command => !RoomAudio.Supports(command)))
                    throw new InvalidDataException("Invalid prologue audio commands.");
                track[frame] = new(volume, bytes);
            }
        }
        if (stream.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the prologue audio timeline.");
        return new(tracks);
    }

    /// <summary>Verify that each visual frame has a corresponding audio update.</summary>
    public void ValidateLengths(IReadOnlyList<int> lengths)
    {
        if (!_tracks.Select(track => track.Length).SequenceEqual(lengths))
            throw new InvalidDataException("Prologue visual and audio lengths differ.");
    }

    /// <summary>Apply a newly presented frame, without starting or restarting anything while it waits.</summary>
    public void Apply(RoomAudio audio, int segment, int frame)
    {
        var update = _tracks[segment][frame - 1];
        audio.BeginUpdate();
        foreach (var command in update.Commands)
            audio.Submit(command);
        audio.SetMusicVolume(update.Volume);
    }
}
