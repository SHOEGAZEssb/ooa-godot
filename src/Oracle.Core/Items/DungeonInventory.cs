namespace Oracle.Core;

/// <summary>Session rewards scoped to their native dungeon index.</summary>
public sealed class DungeonInventory
{
    private readonly HashSet<(byte Dungeon, DungeonReward Reward)> _artifacts = [];

    public DungeonKeys Keys { get; } = new();
    public bool HasMap(byte dungeon) => _artifacts.Contains((dungeon, DungeonReward.Map));
    public bool HasCompass(byte dungeon) => _artifacts.Contains((dungeon, DungeonReward.Compass));
    public bool HasBossKey(byte dungeon) => _artifacts.Contains((dungeon, DungeonReward.BossKey));

    internal bool TryGrant(byte dungeon, ChestPlacement placement)
    {
        if (dungeon >= 16 || placement.Reward is not { } reward)
            return false;
        if (reward == DungeonReward.SmallKey)
            Keys.Grant(dungeon);
        else
            _artifacts.Add((dungeon, reward));
        return true;
    }
}
