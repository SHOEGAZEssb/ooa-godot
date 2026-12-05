using System.Buffers.Binary;
using System.IO.Compression;

namespace Oracle.Core;

/// <summary>Native background pattern writes for a reusable tileset animation group.</summary>
public sealed class RoomTileAnimation
{
    private const int TileSize = 16;
    private const int RecordSize = 2 + TileSize;
    private const int Tiles = CgbTileRaster.BankSize * 2 / TileSize;
    private readonly Frame[] _frames;
    private readonly int _loop;

    private RoomTileAnimation(Frame[] frames, int loop, int openingPhase)
        => (_frames, _loop, OpeningPhase) = (frames, loop, openingPhase);

    /// <summary>The source phase when a fresh file hands control to the player.</summary>
    public int OpeningPhase { get; }

    /// <summary>The sparse pattern writes for a single animation update.</summary>
    public sealed class Frame
    {
        private readonly byte[] _writes;

        internal Frame(byte[] writes) => _writes = writes;

        internal void Overlay(Span<byte> patterns)
        {
            for (var offset = 0; offset < _writes.Length; offset += RecordSize)
            {
                var index = BinaryPrimitives.ReadUInt16LittleEndian(_writes.AsSpan(offset));
                _writes.AsSpan(offset + 2, TileSize).CopyTo(patterns.Slice(index * TileSize, TileSize));
            }
        }
    }

    /// <summary>The current pattern overlay, wrapping through the original repeating portion.</summary>
    public Frame At(int age)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(age);
        return _frames[age < _frames.Length ? age : _loop + (age - _loop) % (_frames.Length - _loop)];
    }

    /// <summary>Advance one native update and return to the repeating phase after the final frame.</summary>
    internal int Next(int age) => age + 1 == _frames.Length ? _loop : age + 1;

    /// <summary>Read a compressed animation that matches this game's tileset group.</summary>
    public static RoomTileAnimation Read(Stream input, Game game, byte group)
    {
        using var header = new BinaryReader(input, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!header.ReadBytes(5).AsSpan().SequenceEqual("ORTN\x01"u8) ||
            header.ReadByte() != (byte)game || header.ReadByte() != group)
            throw new InvalidDataException("This tileset animation does not match the game or group.");
        var length = header.ReadUInt16();
        var loop = header.ReadUInt16();
        var phase = header.ReadUInt16();
        if (length is 0 or > 4096 || loop >= length || phase >= length)
            throw new InvalidDataException("Invalid tileset animation timing.");

        using var source = new ZLibStream(input, CompressionMode.Decompress, leaveOpen: true);
        using var data = new BinaryReader(source);
        var frames = new Frame[length];
        byte[] previous = [];
        for (var age = 0; age < frames.Length; age++)
        {
            var count = data.ReadUInt16();
            if (count > Tiles)
                throw new InvalidDataException("Too many background pattern writes in one frame.");
            var writes = new byte[count * RecordSize];
            source.ReadExactly(writes);
            var prior = -1;
            for (var i = 0; i < writes.Length; i += RecordSize)
            {
                var tile = BinaryPrimitives.ReadUInt16LittleEndian(writes.AsSpan(i));
                if (tile >= Tiles || tile <= prior)
                    throw new InvalidDataException("Invalid or duplicate background pattern index.");
                prior = tile;
            }
            frames[age] = age > 0 && writes.AsSpan().SequenceEqual(previous) ? frames[age - 1] : new(writes);
            previous = writes;
        }
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the tileset animation.");
        return new(frames, loop, phase);
    }
}
