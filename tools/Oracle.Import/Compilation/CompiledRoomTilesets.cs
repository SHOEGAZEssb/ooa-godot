using Oracle.Core;
using System.Buffers.Binary;

namespace Oracle.Import;

internal static class CompiledRoomTilesets
{
    internal static RoomTilesetCatalog Import(byte[] rom, Game game)
    {
        const int altWorldDirectory = 0x4057;
        var (data, assignments) = game switch
        {
            Game.Ages => (0x4f9c, 0x52d4),
            Game.Seasons => (0x4c84, 0x533c),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };

        var rows = new List<TilesetFields>();
        for (var mode = 0; mode < (game == Game.Ages ? 2 : 4); mode++)
        for (var group = 0; group < (game == Game.Ages && mode != 0 ? 2 : 8); group++)
        {
            var assignmentGroup = game == Game.Ages && mode != 0 ? group | 2 : group;
            var assignmentTable = Word(4, assignments + assignmentGroup * 2);
            var altWorldFlags = Word(2, altWorldDirectory + group * 2);
            for (var room = 0; room < 256; room++)
            {
                var assignment = Rom(4, assignmentTable + room, 1)[0];
                var record = data + (assignment & 0x7f) * 8;
                if (game == Game.Seasons && Rom(4, record, 1)[0] == 0xff)
                    record = Word(4, record + 1) + mode * 8;
                var tileset = TilesetFields.Decode(Rom(4, record, 8));
                var flags = group != 0 && (Rom(2, altWorldFlags + (room >> 3), 1)[0] & (1 << (room & 7))) != 0
                    ? tileset.Flags | 0x80 : tileset.Flags;
                var uniqueGraphics = tileset.UniqueGraphics | (assignment & 0x80);
                // The native default for the closed Gnarled Root entrance overrides the ordinary graphics.
                if (game == Game.Seasons && group == 0 && room == 0x96)
                    uniqueGraphics = 0x20;
                rows.Add(tileset with { Flags = (byte)flags, UniqueGraphics = (byte)uniqueGraphics });
            }
        }
        return new(game, rows);

        ushort Word(int bank, int address) => BinaryPrimitives.ReadUInt16LittleEndian(Rom(bank, address, 2));
        ReadOnlySpan<byte> Rom(int bank, int address, int count)
        {
            if (address < 0x4000 || address + count > 0x8000)
                throw new InvalidDataException($"Invalid room tileset ROM address ${bank:x2}:${address:x4}.");
            return rom.AsSpan((bank - 1) * 0x4000 + address, count);
        }
    }
}
