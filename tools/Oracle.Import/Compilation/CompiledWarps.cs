using Oracle.Core;
using System.Buffers.Binary;

namespace Oracle.Import;

internal static class CompiledWarps
{
    internal static WarpCatalog Import(byte[] rom, Game game)
    {
        var (sourceDirectory, destinationDirectory) = game switch
        {
            Game.Ages => (0x759e, 0x6f5b),
            Game.Seasons => (0x7457, 0x6d4e),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        var sources = new ushort[8];
        var destinations = new WarpDestination[8][];
        var rows = new Dictionary<ushort, WarpSource>();
        var pending = new Queue<ushort>();
        for (var group = 0; group < 8; group++)
        {
            sources[group] = Word(sourceDirectory + group * 2);
            pending.Enqueue(sources[group]);
            var start = Word(destinationDirectory + group * 2);
            var end = group == 7 ? sourceDirectory : Word(destinationDirectory + (group + 1) * 2);
            if (end <= start || (end - start) % 3 != 0)
                throw new InvalidDataException("Invalid native warp destination table bounds.");
            var arrivals = new WarpDestination[(end - start) / 3];
            for (var index = 0; index < arrivals.Length; index++)
            {
                var row = Bytes(start + index * 3, 3);
                arrivals[index] = new(row[0], row[1], row[2]);
            }
            destinations[group] = arrivals;
        }

        // Follow the graph, including lists that fall through instead of terminating.
        while (pending.TryDequeue(out var address))
        {
            if (rows.ContainsKey(address))
                continue;
            var bytes = Bytes(address, 4);
            var row = new WarpSource(bytes[0], bytes[1], bytes[2], bytes[3]);
            rows.Add(address, row);
            if (!row.IsDefault)
                pending.Enqueue((ushort)(address + 4));
            if (row.IsPointer)
                pending.Enqueue(row.Pointer);
        }
        return new(game, sources, rows, destinations);

        ushort Word(int address) => BinaryPrimitives.ReadUInt16LittleEndian(Bytes(address, 2));
        ReadOnlySpan<byte> Bytes(int address, int length)
        {
            if (address < 0x4000 || address + length > 0x8000)
                throw new InvalidDataException($"Invalid native warp pointer $04:${address:x4}.");
            return rom.AsSpan(0xc000 + address, length);
        }
    }
}
