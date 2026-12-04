namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private EmberSeedRules? _emberRules;
    private ActorMotion? _emberMotion;
    private Func<LogicalRoomGround, RoomTileState, RoomTorches?>? _findTorches;
    private RoomTorches? _roomTorches;
    public SatchelEmber? Ember { get; private set; }
    public int EmberSeeds { get; private set; }
    public int LitTorchCount => _roomTorches?.LitCount ?? 0;

    public void EnableEmberSeeds(EmberSeedRules rules, ActorMotion motion,
        Func<LogicalRoomGround, RoomTileState, RoomTorches?> find)
    {
        (_emberRules, _emberMotion, _findTorches) = (rules, motion, find);
        EnterTorches();
    }

    /// <summary>Load the number of Ember Seeds carried by Link, independent of the current room.</summary>
    public void SetEmberSeeds(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        EmberSeeds = count;
    }

    private void EnterTorches()
    {
        Ember = null;
        _roomTorches = !Room.Outdoors && !Room.SideView ? _findTorches?.Invoke(Room, _tiles) : null;
    }

    private void TickEmber(ItemButtons pressed)
    {
        if (Ember is { } seed)
        {
            seed.Tick(_roomTorches);
            if (!seed.Visible)
                Ember = null;
            return;
        }

        if (_emberRules is not { } rules || _emberMotion is not { } motion || EmberSeeds == 0 ||
            !Inventory.IsHeld(InventoryItem.SeedSatchel, pressed) || ControlsLocked || Sword.Active ||
            Vitality.Knockback != 0 || Vitality.Health == 0 || Pit?.ControlsLocked == true ||
            _bracelet?.OwnsAction == true || Room.Outdoors ||
            Room.Terrain.At(RoomTerrain.TileUnder(Position)) != LinkTerrain.Normal)
            return;
        Ember = new(Position, Facing, rules, motion);
        Ember.Scan(_roomTorches);
        EmberSeeds--;
    }
}
