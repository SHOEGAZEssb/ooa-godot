using System.Buffers.Binary;
using System.Text;
using Oracle.Core;

internal static class CompiledDepthRules
{
    // Ages US underWaterSurfaceTable in ROM bank $12.
    private const int Bank = 0x12;
    private const int RomTable = Bank * 0x4000 + 0x395e;

    internal static byte[]? Import(byte[] rom, Game game)
    {
        if (game != Game.Ages)
            return null;
        using var pack = new MemoryStream();
        using var writer = new BinaryWriter(pack, Encoding.UTF8, leaveOpen: true);
        writer.Write("ORDE\x01"u8);
        writer.Write((byte)game);
        for (var group = 2; group <= 3; group++)
        {
            var list = new List<(byte Room, byte[] Mask)>();
            var entry = Pointer(RomTable + group * 2);
            while (rom[entry] != 0)
            {
                if (list.Count >= 128)
                    throw new InvalidDataException("Malformed native surfacing room list.");
                var data = Pointer(entry + 1);
                var length = (rom[data] & 3) == 2 ? 32 : 16;
                list.Add((rom[entry], rom.AsSpan(data, length).ToArray()));
                entry += 3;
            }
            writer.Write((byte)list.Count);
            foreach (var (room, mask) in list)
            {
                writer.Write(room);
                writer.Write(mask);
            }
        }
        return pack.ToArray();

        int Pointer(int address)
        {
            var pointer = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(address, 2));
            if (pointer is < 0x4000 or >= 0x7fe0)
                throw new InvalidDataException("Invalid surfacing mask pointer.");
            return Bank * 0x4000 + pointer - 0x4000;
        }
    }
}
