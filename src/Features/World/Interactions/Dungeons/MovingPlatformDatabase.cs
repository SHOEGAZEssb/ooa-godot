
namespace Oracles;

internal sealed class MovingPlatformDatabase
{
    public string AssetRoot { get; }

    private readonly Dictionary<(int Dungeon, int Script), MovingPlatformScript> _scripts = new();
    private readonly Dictionary<int, MovingPlatformSize> _sizes = [];

    internal MovingPlatformDatabase(string assetRoot)
    {
        AssetRoot = assetRoot;

        var table = GeneratedTable.Load(AssetRoot + "objects/moving_platform_scripts.tsv",
            new GeneratedTableSchema("moving platform mini-scripts", GeneratedTableKeySemantics.Unique,
                ["dungeon", "script", "commands", "source", "start-address", "entry-index"], ["dungeon", "script"], headerRequired: true));
        foreach (var row in table.Rows)
        {
            var commands = Array.ConvertAll(row.RequiredString(2).Split(','), encoded =>
            {
                string[] fields = encoded.Split(':');
                if (fields.Length != 2) throw row.Invalid(2, "opcode:operand commands");
                return new MovingPlatformCommand(Convert.ToByte(fields[0], 16), Convert.ToByte(fields[1], 16));
            });
            foreach (var command in commands)
                if (command.Opcode is not (0x00 or 0x03 or 0x04 or 0x08 or 0x09 or 0x0a or 0x0b) ||
                    command.Opcode == 4 && command.Operand >= commands.Length)
                    throw row.Invalid(2, "supported source commands and valid jump destinations");
            int entry = row.HexByte(5);
            if (entry >= commands.Length) throw row.Invalid(5, "a valid native script entry index");
            // RoomSession uses -1 for the ROM's non-dungeon selector $ff.
            int dungeon = row.HexByte(0);
            _scripts.Add((dungeon == byte.MaxValue ? -1 : dungeon, row.HexByte(1)),
                new MovingPlatformScript(commands, row.RequiredString(3), row.HexWord(4), entry));
        }
        var sizes = GeneratedTable.Load(AssetRoot + "objects/moving_platform_sizes.tsv",
            new("moving platform sizes", GeneratedTableKeySemantics.Unique,
                ["size","radius-x","radius-y","speed","sprite","tile-base","palette","source-grayscale-inverted","animations-base64"],
                ["size"], headerRequired: true));
        foreach (var row in sizes.Rows)
        {
            int size = row.Decimal(0, 0, 5);
            _sizes.Add(size, new(new(row.UnsignedDecimal(1), row.UnsignedDecimal(2)), row.UnsignedDecimal(3),
                new(AssetRoot, $"platform-{size:x2}", [row.RequiredString(4)], row.UnsignedDecimal(5),
                    row.UnsignedDecimal(6), row.Boolean01(7), row.EncodedAnimations(8))));
        }
        if (_sizes.Count != 6 || _scripts.Count == 0) throw new InvalidOperationException($"{AssetRoot}: incomplete INTERAC $79 data.");
    }

    internal MovingPlatformScript Script(int dungeon, int index) => _scripts.TryGetValue((dungeon, index), out var script) ? script
        : throw new InvalidOperationException($"No imported moving-platform script ${index:x2} for dungeon ${dungeon:x2}.");
    internal MovingPlatformRoomEntity Create(Vector2 position, int subId, int dungeon, RoomEntityManager owner)
    {
        var size = _sizes[subId & 7];
        return new(size.Visual, position, subId, size.Radii, size.Speed, Script(dungeon, subId >> 3),
            owner.PlatformRiding, owner.ReadPlayingInstrument, owner.RuntimeState);
    }
}

internal readonly record struct MovingPlatformSize(Vector2 Radii, int Speed, DungeonInteractionVisual Visual);
internal readonly record struct MovingPlatformCommand(int Opcode, int Operand);
internal readonly record struct MovingPlatformScript(IReadOnlyList<MovingPlatformCommand> Commands, string Source, int NativeStartAddress, int EntryIndex);
