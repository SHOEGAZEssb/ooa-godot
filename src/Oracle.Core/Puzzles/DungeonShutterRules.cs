namespace Oracle.Core;

/// <summary>Shared native tile replacements and proximity thresholds for one shutter direction.</summary>
public readonly record struct ShutterDirectionRule(byte Closed, byte Open, byte RadiusY, byte RadiusX);

/// <summary>Resolve directional dungeon shutters from ordered room objects and native scripts.</summary>
public sealed class DungeonShutterRules
{
    private readonly ShutterDirectionRule[] _rules;
    private readonly ShutterDirectionRule[] _pressureRules;

    public DungeonShutterRules(IEnumerable<ShutterDirectionRule> rules, IEnumerable<ShutterDirectionRule>? pressureRules = null)
    {
        _rules = rules.ToArray();
        _pressureRules = pressureRules?.ToArray() ?? [];
        if (_rules.Length != 4 || _pressureRules.Length is not (0 or 4) ||
            _rules.Concat(_pressureRules).Any(rule => rule.Closed == rule.Open))
            throw new InvalidDataException("Invalid directional dungeon shutter rules.");
    }

    /// <summary>Extract ordinary subtype 8–11 placements without assuming a specific room or applying other subtypes.</summary>
    public IEnumerable<ShutterPlacement> In(LayoutAddress room, IEnumerable<RoomObjectRecord> objects)
    {
        foreach (var actor in objects)
        {
            if (actor is not { Kind: RoomObjectKind.PositionedInteraction, Id: 0x1e, Subtype: >= 8 and <= 11, X: 0, Y: < 0xb0 })
                continue;
            var index = actor.Subtype - 8;
            var rule = _rules[index];
            yield return new(room.Index, actor.Y, (ScreenEdge)index, rule.Closed, rule.Open, rule.RadiusY, rule.RadiusX);
        }
    }

    /// <summary>Extract trigger-controlled subtype 4–7 placements, using the original short tile and bit.</summary>
    public IEnumerable<TriggerShutterPlacement> TriggerGatesIn(LayoutAddress room, IEnumerable<RoomObjectRecord> objects)
    {
        if (_pressureRules.Length == 0)
            yield break;
        foreach (var actor in objects)
        {
            if (actor is not { Kind: RoomObjectKind.PositionedInteraction, Id: 0x1e, Subtype: >= 4 and <= 7,
                X: <= 7, Y: < 0xb0 } || (actor.Y & 15) == 15)
                continue;
            var index = actor.Subtype - 4;
            var rule = _pressureRules[index];
            yield return new(new(room.Index, actor.Y, (ScreenEdge)index, rule.Closed, rule.Open, rule.RadiusY, rule.RadiusX), actor.X);
        }
    }

    public void Write(Stream destination)
    {
        destination.Write(_pressureRules.Length == 0 ? "ORES\x01"u8 : "ORES\x02"u8);
        foreach (var rule in _rules.Concat(_pressureRules))
            destination.Write([rule.Closed, rule.Open, rule.RadiusY, rule.RadiusX]);
    }

    public static DungeonShutterRules Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!reader.ReadBytes(4).AsSpan().SequenceEqual("ORES"u8))
                throw new InvalidDataException("Invalid dungeon shutter header.");
            var version = reader.ReadByte();
            if (version is not (1 or 2))
                throw new InvalidDataException("Unknown dungeon shutter version.");
            var rules = ReadTable();
            var pressure = version == 2 ? ReadTable() : null;
            if (source.ReadByte() != -1)
                throw new InvalidDataException("Unexpected bytes after the enemy shutter rules.");
            return new(rules, pressure);

            ShutterDirectionRule[] ReadTable()
            {
                var entries = new ShutterDirectionRule[4];
                for (var index = 0; index < entries.Length; index++)
                    entries[index] = new(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
                return entries;
            }
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated enemy shutter rules.", error);
        }
    }
}
