namespace Oracle.Core;

internal enum MountedWarpTrigger : byte { ArmedContact, MinimumY, EdgeExit }

internal readonly record struct MountedWarpRule(MountedWarpTrigger Trigger, byte YParameter, byte RadiusX,
    byte NativeGroup, byte Room, byte Tile)
{
    internal LayoutAddress Destination => new((byte)(NativeGroup & 7), Room);
}

internal sealed class MountedWarpGate(MountedWarpRule rule, byte y, byte x)
{
    private bool _armed;
    internal MountedWarpRule Rule => rule;

    internal bool Admits(WalkingPosition position, bool mounted, ScreenEdge? leaving)
    {
        if (rule.Trigger == MountedWarpTrigger.EdgeExit)
            return mounted && leaving is not null;
        if (rule.Trigger == MountedWarpTrigger.MinimumY)
            return mounted && (position.Y >> 8) >= rule.YParameter;

        // Native object contact adds the player's radius, with an inclusive low edge.
        var dy = (position.Y >> 8) - y;
        var dx = (position.X >> 8) - x;
        if (dy < -(rule.YParameter + 6) || dy >= rule.YParameter + 6 ||
            dx < -(rule.RadiusX + 6) || dx >= rule.RadiusX + 6)
        {
            _armed = true;
            return false;
        }
        return mounted && _armed;
    }
}

/// <summary>Native special-object waterfall gates; independent of ordinary warp tiles.</summary>
public sealed class MountedWarpCatalog
{
    private readonly Dictionary<byte, MountedWarpRule> _rules;
    private MountedWarpCatalog(Dictionary<byte, MountedWarpRule> rules) => _rules = rules;

    public static MountedWarpCatalog Read(Stream source, Game game)
    {
        using var pack = new BinaryReader(source, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!pack.ReadBytes(5).AsSpan().SequenceEqual("ORMW\x01"u8) || pack.ReadByte() != (byte)game)
            throw new InvalidDataException("This mounted warp table is for a different game.");
        var rules = new Dictionary<byte, MountedWarpRule>();
        for (var index = 0; index < (game == Game.Ages ? 2 : 6); index++)
        {
            var id = pack.ReadByte();
            var trigger = (MountedWarpTrigger)pack.ReadByte();
            var rule = new MountedWarpRule(trigger, pack.ReadByte(), pack.ReadByte(),
                pack.ReadByte(), pack.ReadByte(), pack.ReadByte());
            if (!Enum.IsDefined(trigger) || !rules.TryAdd(id, rule))
                throw new InvalidDataException("Invalid mounted warp entry.");
        }
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the mounted warp table.");
        return new(rules);
    }

    internal MountedWarpGate[] Admit(IEnumerable<RoomObjectRecord> objects)
        => objects.Where(actor => actor.Id == 0x1f &&
                actor.Kind is RoomObjectKind.Interaction or RoomObjectKind.PositionedInteraction &&
                _rules.ContainsKey(actor.Subtype))
            .Select(actor => new MountedWarpGate(_rules[actor.Subtype], actor.Y, actor.X)).ToArray();
}
