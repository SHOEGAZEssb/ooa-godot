using System.Buffers.Binary;

namespace Oracle.Core;

/// <summary>Native blocked tiles and pollution alternatives for Ages' underwater overworld.</summary>
public sealed class UnderwaterSurfaceRules
{
    private readonly Dictionary<LayoutAddress, byte[]> _rooms;

    private UnderwaterSurfaceRules(Dictionary<LayoutAddress, byte[]> rooms) => _rooms = rooms;

    /// <summary>Determine whether B can return to the surface at this submerged tile.</summary>
    internal bool CanSurface(LayoutAddress room, byte tile, bool cleanWater)
    {
        if (room.Group is not (2 or 3) || tile >> 4 >= 8 || (tile & 15) >= 10)
            return false;
        if (!_rooms.TryGetValue(room, out var mask))
            return true;
        var variant = cleanWater ? mask[0] & 3 : 0;
        if ((variant & 1) != 0)
            return true;
        var at = (variant == 2 ? 16 : 0) + (tile >> 4) * 2;
        return (BinaryPrimitives.ReadUInt16LittleEndian(mask.AsSpan(at)) & (1 << (15 - (tile & 15)))) == 0;
    }

    public static UnderwaterSurfaceRules Read(Stream source, Game game)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORDE\x01"u8) || reader.ReadByte() != (byte)game || game != Game.Ages)
            throw new InvalidDataException("Invalid Ages underwater surface rules.");
        Dictionary<LayoutAddress, byte[]> rooms = [];
        for (byte group = 2; group <= 3; group++)
        {
            var count = reader.ReadByte();
            for (var index = 0; index < count; index++)
            {
                var room = reader.ReadByte();
                var first = reader.ReadByte();
                var length = (first & 3) == 2 ? 32 : 16;
                var row = new byte[length];
                row[0] = first;
                source.ReadExactly(row.AsSpan(1));
                if (!rooms.TryAdd(new(group, room), row))
                    throw new InvalidDataException("Duplicate underwater surface rule.");
            }
        }
        if (source.ReadByte() >= 0)
            throw new InvalidDataException("Unexpected bytes after the underwater surface rules.");
        return new(rooms);
    }
}
