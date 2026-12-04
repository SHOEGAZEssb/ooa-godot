namespace Oracle.Core;

/// <summary>Chronologically aligned voices from one compound native sound command.</summary>
public static class NativeEffectMix
{
    public static NativeSoundClip[] Read(Stream source, Game game, byte command)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (command < NativeSoundClip.FirstEffect || command >= 0xf0 ||
            !reader.ReadBytes(5).AsSpan().SequenceEqual("ORFX\x01"u8) ||
            reader.ReadByte() != (byte)game || reader.ReadByte() != command)
            throw new InvalidDataException("This effect mix does not match the requested game and command.");
        var count = reader.ReadByte();
        if (count is < 2 or > 4)
            throw new InvalidDataException("A compound effect needs between two and four voices.");
        var result = new NativeSoundClip[count];
        var mask = 0;
        for (var index = 0; index < count; index++)
        {
            var length = reader.ReadInt32();
            if (length <= 0 || length > 24_000_000)
                throw new InvalidDataException("Invalid length for a compound effect voice.");
            var payload = reader.ReadBytes(length);
            if (payload.Length != length)
                throw new EndOfStreamException("Truncated compound effect voice.");
            using var input = new MemoryStream(payload, writable: false);
            var clip = NativeSoundClip.Read(input, game, command);
            if (clip.EffectVoice is not { } voice ||
                (mask & 1 << voice.Channel) != 0 ||
                index > 0 && clip.Samples != result[0].Samples)
                throw new InvalidDataException("Compound effect voices must share length and distinct hardware channels.");
            mask |= 1 << voice.Channel;
            result[index] = clip;
        }
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected data after the compound effect voices.");
        return result;
    }
}
