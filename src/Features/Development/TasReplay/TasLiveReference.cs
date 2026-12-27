using System.IO;
using System.IO.Compression;
using System.Text.Json;

namespace Oracles;

/// <summary>Reads the exact original LCD pictures and their consumed update entries in lockstep.</summary>
internal sealed class TasLiveReference : IDisposable
{
    private readonly Stream _pixels;
    private readonly StreamReader _pictures;
    private readonly StreamReader _updates;
    private readonly byte[] _rgb = new byte[TasReplayCapture.Width * TasReplayCapture.Height * 3];
    private int _nextFrame;
    private int _updateCount;
    internal JsonElement Snapshot { get; private set; }

    internal TasLiveReference(string directory)
    {
        _pixels = new GZipStream(File.OpenRead(Path.Combine(directory, "native.rgb.gz")), CompressionMode.Decompress);
        _pictures = File.OpenText(Path.Combine(directory, "native.jsonl"));
        string updates = Path.Combine(directory, "updates.jsonl");
        _updates = File.Exists(updates) ? File.OpenText(updates) : new StreamReader(
            new GZipStream(File.OpenRead(updates + ".gz"), CompressionMode.Decompress));
    }

    internal void SkipTo(int frame)
    {
        while (_nextFrame < frame) ReadPicture(_nextFrame, null);
    }

    internal Image ReadFrame(int frame, int updateCount)
    {
        ReadPicture(frame, updateCount);
        return Image.CreateFromData(TasReplayCapture.Width, TasReplayCapture.Height, false, Image.Format.Rgb8, _rgb);
    }

    private void ReadPicture(int frame, int? expectedCount)
    {
        using var picture = JsonDocument.Parse(_pictures.ReadLine() ?? throw new EndOfStreamException("Missing native picture."));
        var row = picture.RootElement;
        int count = row.GetProperty("update_count").GetInt32();
        if (row.GetProperty("frame").GetInt32() != _nextFrame || frame != _nextFrame ||
            count < _updateCount || expectedCount is int expected && expected != count)
            throw new InvalidDataException($"Native picture {frame} does not match the replay clock (update count {count}).");
        string? last = null;
        while (_updateCount < count)
        {
            last = _updates.ReadLine() ?? throw new EndOfStreamException("Missing native update entry.");
            _updateCount++;
        }
        if (last is not null)
        {
            using var update = JsonDocument.Parse(last);
            if (update.RootElement.GetProperty("update").GetInt32() != count - 1)
                throw new InvalidDataException($"Native update trace is not aligned at picture {frame}.");
            Snapshot = update.RootElement.Clone();
        }
        _pixels.ReadExactly(_rgb);
        _nextFrame++;
    }

    // Same RGB5 normalized mean absolute channel error as the offline viewer.
    internal double VisualSimilarity(Image clone) => VisualSimilarity(_rgb, clone);

    internal static double VisualSimilarity(byte[] original, Image clone)
    {
        if (clone.GetWidth() != TasReplayCapture.Width || clone.GetHeight() != TasReplayCapture.Height)
            throw new InvalidDataException("Live comparison requires the unscaled game viewport.");
        clone.Convert(Image.Format.Rgb8);
        var rgb = clone.GetData();
        int error = 0;
        for (int i = 0; i < original.Length; i++)
            error += Math.Abs((original[i] * 31 + 127) / 255 - (rgb[i] * 31 + 127) / 255);
        return 100 * (1.0 - error / (31.0 * original.Length));
    }

    public void Dispose()
    {
        _pixels.Dispose();
        _pictures.Dispose();
        _updates.Dispose();
    }
}
