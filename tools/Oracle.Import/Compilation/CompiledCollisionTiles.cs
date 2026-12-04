using System.Buffers.Binary;

namespace Oracle.Import;

/// <summary>Decode six native collision-indexed, zero-terminated metatile key/value lists.</summary>
internal static class CompiledCollisionTiles
{
    internal static byte[] Import(byte[] rom, int bank, int table, int limit, byte maximumValue)
    {
        const int profileCount = 6, tilesPerProfile = 256;
        var entries = new byte[profileCount * tilesPerProfile];
        var fileOffset = Math.Max(0, bank - 1) * 0x4000;
        for (var profile = 0; profile < profileCount; profile++)
        {
            var address = (int)BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(fileOffset + table + profile * 2, 2));
            if (address < table + profileCount * 2 || address >= limit)
                throw new InvalidDataException("Collision metatile pointer is outside its table.");
            while (true)
            {
                if (address >= limit)
                    throw new InvalidDataException("Collision metatile list is unterminated.");
                var tile = rom[fileOffset + address++];
                if (tile == 0)
                    break;
                if (address >= limit)
                    throw new InvalidDataException("Collision metatile value is truncated.");
                var value = rom[fileOffset + address++];
                if (value > maximumValue)
                    throw new InvalidDataException("Unknown collision metatile value.");
                var index = profile * tilesPerProfile + tile;
                if (entries[index] == 0)
                    entries[index] = (byte)(value + 1); // Zero means no native entry.
            }
        }
        return entries;
    }
}
