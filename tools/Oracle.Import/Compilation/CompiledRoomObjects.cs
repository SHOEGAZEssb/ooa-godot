using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledRoomObjects
{
    private static void ValidateAgesTreasureProducer(byte[] rom)
    {
        // The common floor-heart spawner passes its treasure ID/subtype directly to createTreasure.
        var heartSpawner = rom.AsSpan(0x434b5, 20);
        if (!heartSpawner.SequenceEqual(new byte[] { 0xcd, 0x7d, 0x19, 0xe6, 0x20, 0xc2, 0x05, 0x3b, 1, 0, 0x2b,
                0xcd, 0xd4, 0x27, 0xcd, 0x42, 0x22, 0xc3, 0x05, 0x3b }) ||
            !new CompiledTreasureData(rom, Game.Ages).ReadDescriptor(heartSpawner[10], heartSpawner[9]).SequenceEqual(new byte[] { 0x0a, 1, 0x17, 0x3a }))
            throw new InvalidDataException("Ages: unexpected floor heart treasure producer.");
    }

    internal static RoomObjectCatalog Import(byte[] rom, Game game)
    {
        var (pointerBank, pointerTable, objectBank) = game switch
        {
            Game.Ages => (0x15, 0x432b, 0x12),
            Game.Seasons => (0x11, 0x5b3b, 0x11),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        if (game == Game.Ages)
            ValidateAgesTreasureProducer(rom);
        var rooms = new RoomObjectRecord[RoomObjectCatalog.RoomCount][];
        for (var group = 0; group < 8; group++)
        {
            var roomTable = Word(pointerBank, pointerTable + group * 2);
            for (var room = 0; room < 256; room++)
            {
                var root = Word(pointerBank, roomTable + room * 2);
                var records = new List<RoomObjectRecord>();
                ReadStream(root, 0xff, RoomObjectEvent.Any, false, records, []);
                rooms[group * 256 + room] = records.ToArray();
            }
        }
        return new(game, rooms);

        byte At(int bank, int address)
        {
            if (address is < 0x4000 or >= 0x8000)
                throw new InvalidDataException($"Invalid ROM object address ${bank:x2}:${address:x4}.");
            return rom[(bank - 1) * 0x4000 + address];
        }

        int Word(int bank, int address) => At(bank, address) | At(bank, address + 1) << 8;

        void ReadStream(int address, byte inheritedModes, RoomObjectEvent state, bool fromPointer,
            List<RoomObjectRecord> records, HashSet<int> stack)
        {
            if (!stack.Add(address))
                throw new InvalidDataException($"Recursive ROM object stream at ${objectBank:x2}:${address:x4}.");
            var cursor = address;
            var modes = inheritedModes;
            byte Next() => At(objectBank, cursor++);
            bool More(int limit) => At(objectBank, cursor) < limit;
            void Add(RoomObjectKind kind, byte id, byte subtype = 0, byte y = 0, byte x = 0, byte flags = 0, byte parameter = 0)
            {
                if (modes != 0)
                    records.Add(new(kind, id, subtype, y, x, flags, parameter, modes, state, fromPointer));
            }

            while (true)
            {
                var raw = Next();
                // The native dispatch examines only the low nibble, except for literal terminators.
                var op = raw is 0xfe or 0xff ? raw : 0xf0 | (raw & 15);
                switch (op)
                {
                    case 0xfe or 0xff:
                        if ((op == 0xfe) != fromPointer)
                            throw new InvalidDataException($"Unexpected ROM object terminator at ${objectBank:x2}:${cursor - 1:x4}.");
                        stack.Remove(address);
                        return;
                    case 0xf0:
                        modes = (byte)(inheritedModes & Next());
                        break;
                    case 0xf1:
                        while (More(0xf0))
                            Add(RoomObjectKind.Interaction, Next(), Next());
                        break;
                    case 0xf2:
                        while (More(0xf0))
                            Add(RoomObjectKind.PositionedInteraction, Next(), Next(), Next(), Next());
                        break;
                    case 0xf3 or 0xf4 or 0xf5:
                        var target = Next() | Next() << 8;
                        var guard = op == 0xf4 ? RoomObjectEvent.Before : op == 0xf5 ? RoomObjectEvent.After : RoomObjectEvent.Any;
                        if (state == RoomObjectEvent.Any || guard == RoomObjectEvent.Any || state == guard)
                            ReadStream(target, modes, guard == RoomObjectEvent.Any ? state : guard, true, records, stack);
                        break;
                    case 0xf6:
                        var randomFlags = Next();
                        Add(RoomObjectKind.RandomEnemy, Next(), Next(), flags: randomFlags);
                        break;
                    case 0xf7:
                        var fixedFlags = Next();
                        while (More(0x80))
                            Add(RoomObjectKind.FixedEnemy, Next(), Next(), Next(), Next(), fixedFlags);
                        break;
                    case 0xf8:
                        while (More(0x80))
                        {
                            var id = Next();
                            var subtype = Next();
                            var tile = Next();
                            Add(RoomObjectKind.TilePart, id, subtype, TileY(tile), TileX(tile), parameter: tile);
                        }
                        break;
                    case 0xf9:
                        while (More(0xf0))
                        {
                            var kind = Next() switch
                            {
                                0 => RoomObjectKind.ParameterizedInteraction, 1 => RoomObjectKind.ParameterizedEnemy,
                                2 => RoomObjectKind.ParameterizedPart, _ => throw new InvalidDataException("Invalid parameterized object kind."),
                            };
                            var id = Next();
                            var subtype = Next();
                            var parameter = Next();
                            Add(kind, id, subtype, Next(), Next(), parameter: parameter);
                        }
                        break;
                    case 0xfa when game == Game.Ages:
                        var dropFlags = Next();
                        while (More(0x80))
                        {
                            var item = Next();
                            var tile = Next();
                            Add(RoomObjectKind.ItemDrop, item, y: TileY(tile), x: TileX(tile), flags: dropFlags, parameter: tile);
                        }
                        break;
                    default:
                        throw new InvalidDataException($"Unsupported ROM object opcode ${raw:x2} at ${objectBank:x2}:${cursor - 1:x4}.");
                }
            }
        }

        static byte TileY(byte tile) => (byte)((tile & 0xf0) | 8);
        static byte TileX(byte tile) => (byte)(((tile & 0x0f) << 4) | 8);
    }
}
