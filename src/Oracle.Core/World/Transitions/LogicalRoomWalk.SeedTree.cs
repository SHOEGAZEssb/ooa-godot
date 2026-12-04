namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private readonly SeedTreeGrowth _treeGrowth = new();
    private Func<LogicalRoomGround, (byte RefillIndex, WalkingPosition Center)?>? _findSeedTree;
    private ActorMotion? _treeMotion;
    private SeedTreeRules? _treeRules;
    private RoomSeedTree? _seedTree;
    public IReadOnlyList<TreeSeed> TreeSeeds => _seedTree?.Fruit ?? [];

    /// <summary>Connect native flowering Ember trees to the current room and carried seed stock.</summary>
    public void EnableSeedTrees(SeedTreeRules rules, ActorMotion motion, RoomObjectCatalog objects,
        Func<LayoutAddress, RoomLayout?> findLayout, byte mode = 0)
    {
        (_treeRules, _treeMotion) = (rules, motion);
        _findSeedTree = room =>
        {
            if (findLayout(room.Address) is not { } layout)
                return null;
            var trees = objects.Select(room.Address.Group, room.Address.Index, mode).Where(
                row => row is { Kind: RoomObjectKind.FixedEnemy, Id: 0x5a }).Take(2).ToArray();
            return trees.Length == 1 ? rules.AdmitEmber(trees[0], mode, layout) : null;
        };
        EnterSeedTree();
    }

    private void EnterSeedTree()
    {
        LeaveSeedTree();
        if (_treeRules is not { } rules)
            return;
        _treeGrowth.Enter(Room.Address, warps.Game == Game.Ages ? Room.Outdoors : Room.Address.Group == 0);
        if (_findSeedTree?.Invoke(Room) is not { } tree || !_treeGrowth.IsRipe(tree.RefillIndex))
            return;
        var fruit = new List<TreeSeed>(3);
        for (var index = 0; index < 3; index++)
        {
            var slot = _loot.PartSlots.Reserve();
            if (slot < 0)
                break;
            fruit.Add(new(rules.FruitPosition(tree.Center, index), slot));
        }
        _seedTree = new(tree.RefillIndex, fruit.ToArray(), _loot.PartSlots);
    }

    private void LeaveSeedTree()
    {
        if (_seedTree is not { } tree)
            return;
        tree.Clear();
        _seedTree = null;
    }

    private void TickSeedTree(SwordBlade blade)
    {
        if (_seedTree is not { } tree || _treeMotion is not { } motion || _treeRules is not { } rules)
            return;
        if (tree.PickedLastUpdate)
            _treeGrowth.Exhaust(tree.RefillIndex, Room.Address);
        var picked = tree.Tick(motion, Position, Vitality.Health > 0 && _bracelet?.OwnsAction != true);
        if (picked > 0)
            EmberSeeds = Math.Min(EmberSeeds + picked * 6, rules.Capacity(Inventory.Level(InventoryItem.SeedSatchel)));
        foreach (var seed in tree.Fruit)
            seed.Strike(blade, Inventory.Level(InventoryItem.SeedSatchel) > 0);
    }
}
