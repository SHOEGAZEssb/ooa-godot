using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace Oracle.Core;

/// <summary>Converts one-shot native stereo effects without introducing new high-frequency content.</summary>
public static class NativeEffectResampler
{
    private const int Radius = 32;
    private const int Phases = 256;
    private static readonly ConcurrentDictionary<int, float[][]> Filters = new();

    /// <summary>Return signed 16-bit stereo PCM at the requested mixer rate.</summary>
    public static byte[] Convert(NativeSoundClip clip, int mixRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(mixRate);
        if (clip.Loops)
            throw new ArgumentException("Expected a one-shot effect.", nameof(clip));
        if (mixRate == NativeSoundClip.SampleRate)
            return clip.Pcm;

        var input = MemoryMarshal.Cast<byte, short>(clip.Pcm.AsSpan());
        var frames = (int)(((long)clip.Samples * mixRate + NativeSoundClip.SampleRate / 2) / NativeSoundClip.SampleRate);
        var pcm = new byte[frames * 4];
        var output = MemoryMarshal.Cast<byte, short>(pcm.AsSpan());
        var filters = Filters.GetOrAdd(mixRate, BuildFilters);
        for (var frame = 0; frame < frames; frame++)
        {
            var position = (long)frame * NativeSoundClip.SampleRate;
            var center = (int)(position / mixRate);
            var phase = (int)((position % mixRate) * Phases / mixRate);
            var filter = filters[phase];
            var left = 0f;
            var right = 0f;
            var first = center - Radius + 1;
            var start = Math.Max(0, -first);
            var end = Math.Min(filter.Length, clip.Samples - first);
            for (var tap = start; tap < end; tap++)
            {
                var index = (first + tap) * 2;
                left += input[index] * filter[tap];
                right += input[index + 1] * filter[tap];
            }
            output[frame * 2] = Quantize(left);
            output[frame * 2 + 1] = Quantize(right);
        }
        return pcm;

        static short Quantize(float sample) => (short)Math.Clamp(MathF.Round(sample), short.MinValue, short.MaxValue);
    }

    private static float[][] BuildFilters(int mixRate)
    {
        // A Blackman-windowed sinc rejects spectral images above the recorded bandwidth.
        var cutoff = Math.Min(1d, (double)mixRate / NativeSoundClip.SampleRate);
        var filters = new float[Phases][];
        for (var phase = 0; phase < Phases; phase++)
        {
            var taps = new float[Radius * 2];
            var sum = 0f;
            for (var i = 0; i < taps.Length; i++)
            {
                var distance = i - Radius + 1 - (double)phase / Phases;
                var angle = Math.PI * distance / Radius;
                var window = .42 + .5 * Math.Cos(angle) + .08 * Math.Cos(2 * angle);
                var sinc = distance == 0 ? cutoff : Math.Sin(Math.PI * distance * cutoff) / (Math.PI * distance);
                sum += taps[i] = (float)(sinc * window);
            }
            for (var i = 0; i < taps.Length; i++)
                taps[i] /= sum;
            filters[phase] = taps;
        }
        return filters;
    }
}
