using Oracle.Core;
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Oracle.Import;

internal static class CompiledEntranceData
{
    internal static RoomEntryCatalog Import(string path, Game game)
    {
        var rom = File.ReadAllBytes(path);
        var (expectedMd5, tilesetData, assignmentTable) = game switch
        {
            Game.Ages => ("c4639cc61c049e5a085526bb6cac03bb", 0x10f9c, 0x112d4),
            Game.Seasons => ("d109f98637a19c57af16c5e5396a8d51", 0x10c84, 0x1133c),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        if (rom.Length != 0x100000 || !Convert.ToHexString(MD5.HashData(rom)).Equals(expectedMd5, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{game}: {path} does not match the pinned ROM build.");

        if (game == Game.Ages)
        {
            // getAdjustedRoomGroup sets bit 1 for the layout-swap room flag.
            // checkMakuTreeSaved adds two to the selected tileset byte.
            var normal = Assigned(0, 0x38);
            var swapped = Assigned(2, 0x38);
            return new RoomEntryCatalog(game, [],
                [AgesTileset(normal), AgesTileset(unchecked((byte)(normal + 2))),
                 AgesTileset(swapped), AgesTileset(unchecked((byte)(swapped + 2)))]);
        }

        // Seasons resolves the $ff seasonal pointer, except for the Temple lava override.
        var normalTemple = Assigned(0, 0x14);
        var record = tilesetData + (normalTemple & 0x7f) * 8;
        if (rom[record] != 0xff)
            throw new InvalidDataException("Seasons $0014 does not point to a seasonal tileset.");

        var seasonal = Bank4Pointer(record + 1);
        // Pinned symbols: templeRemainsSeasons (04:52fc), loadTilesetAndRoomLayout@seasonOffsets (00:3890).
        var choices = Enumerable.Range(0, 4).Select(s => Fields(seasonal + s * 8, normalTemple))
            .Concat(Enumerable.Range(0, 4).Select(s => Fields(0x112fc + s * 8, 0)));
        return new RoomEntryCatalog(game, rom.AsSpan(0x3890, 4), choices);

        byte Assigned(int group, int room) => rom[Bank4Pointer(assignmentTable + group * 2) + room];

        int Bank4Pointer(int offset)
        {
            var word = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(offset, 2));
            if (word is < 0x4000 or >= 0x8000)
                throw new InvalidDataException($"{game}: expected a bank 4 pointer at ${offset:x}.");

            return 0x10000 + (word & 0x3fff);
        }

        TilesetFields AgesTileset(byte assignment) => Fields(tilesetData + (assignment & 0x7f) * 8, assignment);

        TilesetFields Fields(int offset, byte assignment)
        {
            var fields = TilesetFields.Decode(rom.AsSpan(offset, 8));
            return fields with { UniqueGraphics = (byte)(fields.UniqueGraphics | (assignment & 0x80)) };
        }
    }
}
