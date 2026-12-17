namespace Oracles.Importer;

public static partial class ImportGraphics
{
    public static void WriteTileset(string path, byte[] tiles)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, EncodeTileset(path, tiles));
    }

    public static void PublishCpuGraphics(string root)
    {
        Parallel.ForEach(Directory.EnumerateFiles(root, "*.png", SearchOption.AllDirectories), path =>
        {
            byte[] data = File.ReadAllBytes(path);
            if (data.Length < 24 || !data.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
                throw new InvalidDataException($"CPU graphics source '{path}' is not a PNG stream.");
            File.WriteAllBytes(path + ".bin", data);
        });
    }
}
