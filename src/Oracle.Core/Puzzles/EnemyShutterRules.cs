namespace Oracle.Core;

/// <summary>Shared native tile replacements and proximity thresholds for one shutter direction.</summary>
public readonly record struct EnemyShutterRule(byte Closed, byte Open, byte RadiusY, byte RadiusX);

/// <summary>Resolve ordinary enemy-count doors from room object records and their common native scripts.</summary>
public sealed class EnemyShutterRules
{
    private readonly EnemyShutterRule[] _rules;

    public EnemyShutterRules(IEnumerable<EnemyShutterRule> rules)
    {
        _rules = rules.ToArray();
        if (_rules.Length != 4 || _rules.Any(rule => rule.Closed == rule.Open))
            throw new InvalidDataException("Invalid ordinary enemy shutter rules.");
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

    public void Write(Stream destination)
    {
        destination.Write("ORES\x01"u8);
        foreach (var rule in _rules)
            destination.Write([rule.Closed, rule.Open, rule.RadiusY, rule.RadiusX]);
    }

    public static EnemyShutterRules Read(Stream source)
    {
        using var reader = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        try
        {
            if (!reader.ReadBytes(5).AsSpan().SequenceEqual("ORES\x01"u8))
                throw new InvalidDataException("Invalid ordinary enemy shutter header.");
            var rules = new EnemyShutterRule[4];
            for (var index = 0; index < rules.Length; index++)
                rules[index] = new(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
            if (source.ReadByte() != -1)
                throw new InvalidDataException("Unexpected bytes after the enemy shutter rules.");
            return new(rules);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated enemy shutter rules.", error);
        }
    }
}
