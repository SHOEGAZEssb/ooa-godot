namespace Oracle.Core;

/// <summary>Session rewards scoped to their native dungeon index.</summary>
public sealed class DungeonInventory
{
    private readonly HashSet<byte> _maps = [];

    public DungeonKeys Keys { get; } = new();
    public bool HasMap(byte dungeon) => _maps.Contains(dungeon);

    internal bool TryGrant(byte dungeon, ChestPlacement placement)
    {
        if (placement.CanAwardDungeonMap)
        {
            _maps.Add(dungeon);
            return true;
        }

        if (placement.CanAwardDungeonKey)
        {
            Keys.Grant(dungeon);
            return true;
        }

        return false;
    }
}
