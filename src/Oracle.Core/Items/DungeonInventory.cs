namespace Oracle.Core;

/// <summary>Session rewards scoped to their native dungeon index.</summary>
public sealed class DungeonInventory
{
    private readonly HashSet<(byte Dungeon, DungeonReward Reward)> _artifacts = [];

    public DungeonKeys Keys { get; } = new();
    public bool HasMap(byte dungeon) => _artifacts.Contains((dungeon, DungeonReward.Map));
    public bool HasCompass(byte dungeon) => _artifacts.Contains((dungeon, DungeonReward.Compass));
    public bool HasBossKey(byte dungeon) => _artifacts.Contains((dungeon, DungeonReward.BossKey));

    public void GrantMap(byte dungeon) => GrantArtifact(dungeon, DungeonReward.Map);
    public void GrantCompass(byte dungeon) => GrantArtifact(dungeon, DungeonReward.Compass);
    public void GrantBossKey(byte dungeon) => GrantArtifact(dungeon, DungeonReward.BossKey);

    private void GrantArtifact(byte dungeon, DungeonReward reward)
    {
        if (dungeon >= 16)
            throw new ArgumentOutOfRangeException(nameof(dungeon));
        _artifacts.Add((dungeon, reward));
    }

    internal DungeonProgress[] Snapshot() => Enumerable.Range(0, 16).Select(index =>
    {
        var dungeon = (byte)index;
        var flags = (HasMap(dungeon) ? 1 : 0) | (HasCompass(dungeon) ? 2 : 0) | (HasBossKey(dungeon) ? 4 : 0);
        return new DungeonProgress(Keys.Count(dungeon), (byte)flags);
    }).ToArray();

    internal void Restore(DungeonProgress[] entries)
    {
        if (entries.Length != 16 || entries.Any(entry => entry.Rewards > 7))
            throw new InvalidDataException("Invalid saved dungeon inventory.");
        _artifacts.Clear();
        for (byte dungeon = 0; dungeon < entries.Length; dungeon++)
        {
            var entry = entries[dungeon];
            Keys.Restore(dungeon, entry.Keys);
            if ((entry.Rewards & 1) != 0)
                GrantMap(dungeon);
            if ((entry.Rewards & 2) != 0)
                GrantCompass(dungeon);
            if ((entry.Rewards & 4) != 0)
                GrantBossKey(dungeon);
        }
    }

    internal bool TryGrant(byte dungeon, ChestPlacement placement)
    {
        if (dungeon >= 16 || placement.Reward is not { } reward)
            return false;
        if (reward == DungeonReward.SmallKey)
            Keys.Grant(dungeon);
        else
            GrantArtifact(dungeon, reward);
        return true;
    }
}

internal readonly record struct DungeonProgress(byte Keys, byte Rewards);
