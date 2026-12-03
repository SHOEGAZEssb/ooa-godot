using Oracle.Core;
using System.Buffers.Binary;

namespace Oracle.Import;

/// <summary>Decode the common chest directory and treasure subtype descriptors.</summary>
internal sealed class CompiledTreasureData
{
    private readonly byte[] _rom;
    private readonly int _bank;
    private readonly int _chestDirectory;
    private readonly int _descriptorTable;

    internal CompiledTreasureData(byte[] rom, Game game)
    {
        _rom = rom;
        (_bank, _chestDirectory, _descriptorTable) = game switch
        {
            Game.Ages => (0x16, 0x5108, 0x5332),
            Game.Seasons => (0x15, 0x4f6c, 0x5129),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
    }

    internal Dictionary<ushort, ChestPlacement> ReadChests()
    {
        var chests = new Dictionary<ushort, ChestPlacement>();
        for (var group = 0; group < 8; group++)
        {
            var at = BinaryPrimitives.ReadUInt16LittleEndian(Slice(_chestDirectory + group * 2, 2));
            for (; at < _descriptorTable && Slice(at, 1)[0] != 0xff; at += 4)
            {
                var row = Slice(at, 4);
                var room = (ushort)((group << 8) | row[1]);
                if (chests.ContainsKey(room))
                    continue; // the original lookup stops at the first row for this logical room

                var descriptor = ReadDescriptor(row[2], row[3]);
                chests.Add(room, new(row[0], row[2], row[3], descriptor[0], descriptor[1], descriptor[2], descriptor[3]));
            }
            if (at >= _descriptorTable)
                throw new InvalidDataException("Missing chest table terminator.");
        }
        return chests;
    }

    internal RupeeTreasureCatalog ReadAgesRupees()
    {
        if (_bank != 0x16)
            throw new InvalidOperationException("The verified Rupee object table belongs to Ages.");
        const int variants = 0x17;
        const int nativeAmounts = 0x1791;
        var rows = new RupeeTreasure[variants];
        for (byte subtype = 0; subtype < rows.Length; subtype++)
        {
            var descriptor = ReadDescriptor(RupeeTreasureCatalog.TreasureId, subtype);
            if (descriptor[1] >= 0x15)
                throw new InvalidDataException("Invalid native Rupee value index.");
            var bcd = BinaryPrimitives.ReadUInt16LittleEndian(_rom.AsSpan(nativeAmounts + descriptor[1] * 2, 2));
            if (bcd > 0x0999 || (bcd & 0x0f) > 9 || ((bcd >> 4) & 0x0f) > 9 || (bcd >> 8) > 9)
                throw new InvalidDataException("Invalid original packed-decimal Rupee value.");
            var amount = (ushort)((bcd >> 8) * 100 + ((bcd >> 4) & 15) * 10 + (bcd & 15));
            rows[subtype] = new(amount, descriptor[2], descriptor[3], descriptor[0]);
        }
        return new(rows);
    }

    internal ReadOnlySpan<byte> ReadDescriptor(byte treasure, byte subtype)
    {
        var descriptor = Slice(_descriptorTable + treasure * 4, 4);
        if ((descriptor[0] & 0x80) == 0)
            return descriptor;

        var variantTable = BinaryPrimitives.ReadUInt16LittleEndian(descriptor[1..]);
        return Slice(variantTable + subtype * 4, 4);
    }

    private ReadOnlySpan<byte> Slice(int address, int length)
    {
        if (address < 0x4000 || address + length > 0x8000)
            throw new InvalidDataException($"Invalid treasure data address ${_bank:x2}:${address:x4}.");
        return _rom.AsSpan((_bank - 1) * 0x4000 + address, length);
    }
}
