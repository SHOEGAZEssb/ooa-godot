namespace Oracles.Importer;

public static partial class GeneratedGrayscalePng
{
    /// <summary>Expects one byte per pixel in row order, without padding.</summary>
    public static void Write(string path, int width, int height, byte[] pixels)
    {
        byte[] png = Encode(path, width, height, pixels);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, png);
    }
}
