using System.Buffers.Binary;
using Oracle.Core;

namespace Oracle.Import;

/// <summary>Extract ranged seed launch and directional terrain rules from the original item logic.</summary>
internal static class CompiledRangedEmber
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        var (launch, satchel, angleLookup, passable, cliffs, burn) = game switch
        {
            Game.Ages => (0x4d37, 0x4d69, 0x2481, 0x4cc9, 0x4c50, 0x4ea0),
            Game.Seasons => (0x4cf0, 0x4d30, 0x246d, 0x4ca4, 0x4c38, 0x4e4a),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        const int Bank = 6 * 0x4000;
        var ages = game == Game.Ages;
        var launchCode = rom.AsSpan(Bank + launch, satchel - launch);
        var speedIndex = launchCode.IndexOf(new byte[] { 0x34, 0x3e, 0x78, 0x1e, 0x10 });
        if (speedIndex < 0)
            throw new InvalidDataException($"{game}: could not find the native ranged seed speed.");
        using var pack = new MemoryStream();
        pack.Write("ORER\x02"u8);
        pack.WriteByte((byte)game);
        CompiledWalkingData.WriteOffsets(pack, rom, launchCode[speedIndex + 2]);
        pack.WriteByte(Data(burn + 2));
        if (ages)
        {
            var parent = rom.AsSpan(5 * 0x4000 + 0x4e8b, 0x3a);
            var recovery = parent.IndexOf(new byte[] { 0x2e, 0x07, 0x36, 0x0c });
            if (recovery < 0)
                throw new InvalidDataException("Ages: missing native shooter recovery.");
            pack.WriteByte(parent[recovery + 3]);
            var aim = rom.AsSpan(5 * 0x4000 + 0x4f05, 0x10);
            var period = aim.IndexOf(new byte[] { 0x2e, 0x07, 0x36, 0x10 });
            if (period < 0)
                throw new InvalidDataException("Ages: missing native shooter turn cadence.");
            pack.WriteByte(aim[period + 3]);
        }
        else
        {
            pack.WriteByte(0);
            pack.WriteByte(0);
        }
        if (ages)
        {
            var shooter = rom.AsSpan(Bank + 0x4d75, 16);
            var z = launchCode.IndexOf(new byte[] { 0x2e, 0x0f, 0x7e, 0xc6, 0xfe, 0x77 });
            var bounce = rom.AsSpan(Bank + 0x4ced, launch - 0x4ced).IndexOf(new byte[] { 0x2e, 0x34, 0x36, 0x03 });
            if (z < 0 || bounce < 0)
                throw new InvalidDataException("Ages: missing native shooter elevation or bounce count.");
            pack.WriteByte(rom[Bank + 0x4ced + bounce + 3]);
            for (var index = 0; index < 8; index++)
            {
                pack.Write(shooter.Slice(index * 2, 2));
                pack.WriteByte(launchCode[z + 4]);
            }
            pack.Write(rom.AsSpan(Bank + 0x50e4, 16)); // diagonal vertical and horizontal probes
            pack.Write(rom.AsSpan(Bank + 0x5091, 8)); // single-component bounce angles
        }
        else
        {
            pack.WriteByte(0); // Slingshot shots do not bounce.
            pack.Write(rom.AsSpan(Bank + satchel, 12));
        }
        for (var profile = 0; profile < 6; profile++)
        {
            var free = ReadList(Pointer(passable + 2 * profile));
            var consume = ages ? ReadList(Pointer(0x5134 + 2 * profile)) : [];
            var cliffSet = Pointer(cliffs + 2 * profile);
            var directions = Enumerable.Range(0, 5).Select(index => ReadCliffs(cliffSet + index + Data(cliffSet + index))).ToArray();

            // Flatten the native item-passable table and directional cliff exceptions.
            for (var angle = 0; angle < 32; angle++)
            {
                var direction = rom[angleLookup + angle];
                if (direction > 7)
                    throw new InvalidDataException($"{game}: invalid native cliff direction.");
                var map = (byte[])directions[direction / 2].Clone();
                if ((direction & 1) != 0)
                    for (var tile = 0; tile < map.Length; tile++)
                        if (map[tile] == 0x80)
                            map[tile] = directions[direction / 2 + 1][tile];
                foreach (var tile in free)
                    map[tile] = 0;
                pack.Write(map);
            }

            var terminal = new byte[32];
            foreach (var tile in consume)
                terminal[tile / 8] |= (byte)(1 << (tile & 7));
            pack.Write(terminal);
        }
        return pack.ToArray();

        byte Data(int address) => rom[Bank + address];

        int Pointer(int address)
        {
            var offset = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(Bank + address, 2));
            if (offset is < 0x4000 or >= 0x8000)
                throw new InvalidDataException($"{game}: invalid native ranged terrain table pointer.");
            return offset;
        }

        HashSet<byte> ReadList(int address)
        {
            var output = new HashSet<byte>();
            for (var length = 0; length < 256; length++)
            {
                var item = Data(address++);
                if (item == 0)
                    return output;
                output.Add(item);
            }
            throw new InvalidDataException($"{game}: unterminated item terrain list.");
        }

        byte[] ReadCliffs(int address)
        {
            var output = new byte[256];
            Array.Fill(output, (byte)0x80); // no exception to the solid collision
            for (var length = 0; length < 256; length++)
            {
                var tile = Data(address++);
                if (tile == 0)
                    return output;
                var elevation = Data(address++);
                if (elevation is not (1 or 0xff))
                    throw new InvalidDataException($"{game}: invalid native ranged terrain elevation.");
                output[tile] = elevation;
            }
            throw new InvalidDataException($"{game}: unterminated item cliff list.");
        }
    }
}
