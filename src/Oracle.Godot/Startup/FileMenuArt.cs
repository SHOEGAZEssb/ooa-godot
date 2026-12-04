using System.IO.Compression;
using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

internal sealed class FileMenuArt
{
    internal enum Source : byte { Files, New, Name, NameOne, Filled, Speed, FilesDown, NewDown, NameRight, SpeedRight, CopyQuit, CopyFirst, EraseQuit, EraseFirst, EraseOccupied, EraseHearts }
    private readonly byte[][] _art;

    private FileMenuArt(byte[][] art) => _art = art;

    internal bool SupportsErase => _art.Length > (int)Source.EraseHearts;

    internal static FileMenuArt Read(Stream source)
    {
        using (source)
        using (var header = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            if (!header.ReadBytes(4).AsSpan().SequenceEqual("ORFM"u8))
                throw new InvalidDataException("Invalid native file menu art.");
            var version = header.ReadByte();
            if (version is not (2 or 3) || header.ReadByte() != 2)
                throw new InvalidDataException("Unsupported native file menu art.");
            var count = header.ReadUInt16();
            if (count != (version == 2 ? (int)Source.EraseQuit : Enum.GetValues<Source>().Length))
                throw new InvalidDataException("Missing native menu art.");
            using var frames = new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true);
            var art = new byte[count][];
            for (var index = 0; index < count; index++)
            {
                var rgb565 = new byte[StartupClip.FrameBytes];
                frames.ReadExactly(rgb565);
                art[index] = new byte[StartupClip.Width * StartupClip.Height * 3];
                StartupClip.DecodeRgb565(rgb565, art[index]);
            }
            if (frames.ReadByte() != -1)
                throw new InvalidDataException("Extra native menu frames.");
            return new(art);
        }
    }

    internal byte[] Copy(Source source) => (byte[])_art[(byte)source].Clone();

    internal void Patch(byte[] rgb, Source source, Rect2I area, Vector2I to)
        => Blit(_art[(byte)source], rgb, area, to);

    internal static void Blit(byte[] from, byte[] to, Rect2I area, Vector2I target)
    {
        for (var row = 0; row < area.Size.Y; row++)
        {
            var start = Offset(area.Position.X, area.Position.Y + row);
            Buffer.BlockCopy(from, start, to, Offset(target.X, target.Y + row), area.Size.X * 3);
        }
    }

    internal void DrawButtonAcorn(byte[] menu, Vector2I target)
    {
        // On the black list, opaque black outlines look like transparent pixels.
        // The wooden Quit sample reveals those pixels and avoids the leaves
        // that cover the top of the acorn in the first file row.
        for (var y = 0; y < 16; y++)
        for (var x = 0; x < 8; x++)
        {
            if (IsDifferent(Source.CopyFirst, Source.CopyQuit, 34 + x, 122 + y))
                CopyPixel(menu, Source.CopyQuit, 34 + x, 122 + y, target.X + x, target.Y + y);
            else if (IsDifferent(Source.CopyFirst, Source.CopyQuit, 8 + x, 52 + y))
                CopyPixel(menu, Source.CopyFirst, 8 + x, 52 + y, target.X + x, target.Y + y);
        }
    }

    internal bool IsDifferent(Source first, Source second, int x, int y)
    {
        var offset = Offset(x, y);
        return !_art[(byte)first].AsSpan(offset, 3).SequenceEqual(_art[(byte)second].AsSpan(offset, 3));
    }

    internal void CopyPixel(byte[] target, Source source, int x, int y, int dx, int dy)
        => _art[(byte)source].AsSpan(Offset(x, y), 3).CopyTo(target.AsSpan(Offset(dx, dy), 3));

    internal byte Value(Source source, int x, int y, int channel)
        => _art[(byte)source][Offset(x, y) + channel];

    internal static int Offset(int x, int y) => (y * StartupClip.Width + x) * 3;

}
