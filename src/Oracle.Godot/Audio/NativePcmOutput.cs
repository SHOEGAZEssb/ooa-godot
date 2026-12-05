using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Plays imported PCM within its native bandwidth on the desktop mixer.</summary>
internal static class NativePcmOutput
{
    internal static readonly StringName Bus = "NativePcm";
    private static bool _configured;

    internal static void Configure()
    {
        if (_configured || AudioServer.GetMixRate() <= NativeSoundClip.SampleRate)
            return;
        var bus = AudioServer.GetBusIndex(Bus);
        if (bus < 0)
            throw new InvalidOperationException($"Missing native PCM bus {Bus}.");
        _configured = true;
        // WAV streams resample on the device clock. Reject the resulting
        // images above the original PCM band without changing effects or cue timing.
        // These are the four biquad sections of an eighth-order Butterworth filter.
        foreach (var resonance in new[] { .5097956f, .6013449f, .8999762f, 2.5629154f })
            AudioServer.AddBusEffect(bus, new AudioEffectLowPassFilter
            {
                CutoffHz = NativeSoundClip.SampleRate / 2f,
                Resonance = resonance,
            });
    }

    internal static AudioStreamWav ReadWave(Stream source, bool oneShot = false)
    {
        using var wav = new BinaryReader(source);
        if (!wav.ReadBytes(4).AsSpan().SequenceEqual("RIFF"u8))
            throw new InvalidDataException("Invalid Oracle native WAV.");
        var size = wav.ReadInt32();
        if (!wav.ReadBytes(8).AsSpan().SequenceEqual("WAVEfmt "u8) || wav.ReadUInt32() != 16 ||
            wav.ReadUInt16() != 1 || wav.ReadUInt16() != 2 || wav.ReadUInt32() != NativeSoundClip.SampleRate ||
            wav.ReadUInt32() != NativeSoundClip.SampleRate * 4 || wav.ReadUInt16() != 4 || wav.ReadUInt16() != 16 ||
            !wav.ReadBytes(4).AsSpan().SequenceEqual("data"u8))
            throw new InvalidDataException("Invalid Oracle native WAV format.");
        var count = wav.ReadInt32();
        if (count is <= 0 or > 25000000 || (count & 3) != 0 || size != count + 36)
            throw new InvalidDataException("Invalid Oracle native WAV length.");
        var samples = wav.ReadBytes(count);
        if (samples.Length != count || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid Oracle native WAV payload.");
        var clip = new NativeSoundClip(-1, samples);
        return oneShot ? CreateEffect(clip) : Create(clip);
    }

    internal static AudioStreamWav CreateEffect(NativeSoundClip clip)
    {
        var rate = (int)AudioServer.GetMixRate();
        return new()
        {
            MixRate = rate,
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            Stereo = true,
            Data = NativeEffectResampler.Convert(clip, rate),
        };
    }

    internal static AudioStreamWav Create(NativeSoundClip clip)
        => new()
        {
            MixRate = NativeSoundClip.SampleRate,
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            Stereo = true,
            Data = clip.Pcm,
            LoopMode = clip.Loops ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
            LoopBegin = Math.Max(0, clip.LoopStart),
            LoopEnd = clip.Samples,
        };
}
