using System.IO.Compression;

namespace Oracle.Core;

/// <summary>A native indexed stage plane and its original camera and palette changes.</summary>
public sealed class StageBackdrop
{
    private readonly byte[][] _palettes;
    private readonly byte[] _indices;
    private readonly CueRun[] _runs;
    private readonly TileChange[][] _planes;

    private StageBackdrop(ushort width, ushort height, byte version, BinaryReader data)
    {
        (Width, Height) = (width, height);
        var paletteCount = data.ReadUInt16();
        var runCount = data.ReadUInt16();
        if (width != 256 || height != 256 || paletteCount == 0 || paletteCount > (version >= 3 ? 512 : 128) || runCount is 0 or > 4096)
            throw new InvalidDataException("Invalid staged background dimensions or timeline.");
        _palettes = new byte[paletteCount][];
        for (var index = 0; index < _palettes.Length; index++)
        {
            _palettes[index] = new byte[64];
            data.BaseStream.ReadExactly(_palettes[index]);
        }
        _indices = new byte[width * height];
        data.BaseStream.ReadExactly(_indices);
        if (_indices.Any(value => value >= 32))
            throw new InvalidDataException("Invalid staged background palette index.");

        var planeCount = version >= 3 ? data.ReadUInt16() : 0;
        if (planeCount > 512)
            throw new InvalidDataException("Too many staged background plane variants.");
        _planes = new TileChange[planeCount][];
        for (var index = 0; index < _planes.Length; index++)
        {
            var count = data.ReadUInt16();
            if (count is 0 or > 1024)
                throw new InvalidDataException("Invalid staged background tile changes.");
            var changes = _planes[index] = new TileChange[count];
            var previous = -1;
            for (var i = 0; i < changes.Length; i++)
            {
                var cell = data.ReadUInt16();
                var colors = data.ReadBytes(64);
                if (cell >= 1024 || cell <= previous || colors.Length != 64 || colors.Any(color => color >= 32))
                    throw new InvalidDataException("Invalid staged background tile.");
                changes[i] = new(cell, colors);
                previous = cell;
            }
        }

        _runs = new CueRun[runCount];
        var total = 0;
        for (var index = 0; index < _runs.Length; index++)
        {
            var duration = data.ReadUInt16();
            var cue = new StageBackdropCue(data.ReadByte(), data.ReadByte(), data.ReadUInt16(),
                version >= 3 ? data.ReadUInt16() : (ushort)0);
            if (duration == 0 || cue.Palette >= paletteCount || cue.Plane > planeCount || (total += duration) > ushort.MaxValue)
                throw new InvalidDataException("Invalid staged background cue.");
            _runs[index] = new(total, cue);
        }
        if (data.BaseStream.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the staged background.");
    }

    public int Width { get; }
    public int Height { get; }
    public int Duration => _runs[^1].End;

    public static StageBackdrop Read(Stream source)
    {
        using var header = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!header.ReadBytes(4).AsSpan().SequenceEqual("ORSB"u8))
            throw new InvalidDataException("Invalid stage backdrop header.");
        var version = header.ReadByte();
        if (version is not (2 or 3))
            throw new InvalidDataException("Invalid stage backdrop version.");
        var width = header.ReadUInt16();
        var height = header.ReadUInt16();
        using var compressed = new ZLibStream(source, CompressionMode.Decompress, leaveOpen: true);
        using var data = new BinaryReader(compressed);
        return new(width, height, version, data);
    }

    public StageBackdropCue At(int age)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(age);
        var lo = 0;
        var hi = _runs.Length - 1;
        while (lo < hi)
        {
            var middle = lo + (hi - lo) / 2;
            if (age < _runs[middle].End)
                hi = middle;
            else
                lo = middle + 1;
        }
        return _runs[lo].Cue;
    }

    public void CopyRgb(StageBackdropCue cue, Span<byte> destination)
    {
        if (cue.Palette >= _palettes.Length || cue.Plane > _planes.Length || destination.Length != _indices.Length * 3)
            throw new ArgumentException("Invalid stage backdrop palette or RGB destination.");
        var colors = _palettes[cue.Palette];
        Span<byte> rgb = stackalloc byte[32 * 3];
        for (var color = 0; color < 32; color++)
            CgbTileRaster.WriteRgb(colors, color, rgb.Slice(color * 3, 3));
        for (var index = 0; index < _indices.Length; index++)
            rgb.Slice(_indices[index] * 3, 3).CopyTo(destination.Slice(index * 3, 3));
        if (cue.Plane == 0)
            return;
        foreach (var tile in _planes[cue.Plane - 1])
        {
            var left = (tile.Cell & 31) * 8;
            var top = (tile.Cell >> 5) * 8;
            for (var y = 0; y < 8; y++)
            {
                var start = ((top + y) * Width + left) * 3;
                for (var x = 0; x < 8; x++)
                    rgb.Slice(tile.Colors[y * 8 + x] * 3, 3).CopyTo(destination.Slice(start + x * 3, 3));
            }
        }
    }

    internal ReadOnlySpan<byte> PaletteAt(ushort palette) => _palettes[palette];

    private readonly record struct TileChange(ushort Cell, byte[] Colors);
    private readonly record struct CueRun(int End, StageBackdropCue Cue);
}

public readonly record struct StageBackdropCue(byte ScrollX, byte ScrollY, ushort Palette, ushort Plane);
public readonly record struct StageBackdropFrame(StageBackdrop Artwork, StageBackdropCue Cue);
