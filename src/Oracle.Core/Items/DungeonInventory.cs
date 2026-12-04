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
