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

    public void EnableEmberSeeds(EmberSeedRules rules, ActorMotion motion)
        => (_emberRules, _emberMotion) = (rules, motion);

    public void EnableTorches(Func<LogicalRoomGround, RoomTileState, RoomTorches?> find)
    {
        _findTorches = find;
        EnterTorches();
    }

    /// <summary>Light an admitted torch, returning false if it cannot be lit.</summary>
    public bool TryLightTorch(byte tile) => _roomTorches?.Ignite(tile) == true;

    /// <summary>Load the number of Ember Seeds carried by Link, independent of the current room.</summary>
    public void SetEmberSeeds(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        EmberSeeds = count;
    }

    private void EnterTorches()
    {
        Ember = null;
        EnterRangedSeedRoom();
        if (_roomTorches is { } previous)
            previous.Ignited -= OnTorchIgnited;
        _roomTorches = !Room.Outdoors && !Room.SideView ? _findTorches?.Invoke(Room, _tiles) : null;
        if (_roomTorches is { } current)
            current.Ignited += OnTorchIgnited;
    }

    private void OnTorchIgnited() => Audio.Sound(GameplaySound.LightTorch);

    private void TickEmber(ItemButtons pressed)
    {
        if (Ember is { } seed)
        {
            var wasBurning = seed.Burning;
            seed.Tick(_roomTorches);
            if (!wasBurning && seed.Burning)
            {
                if (seed.Landed)
                    Audio.Sound(GameplaySound.ObjectLand);
                Audio.Sound(GameplaySound.LightTorch);
            }
            if (!seed.Visible)
                Ember = null;
            return;
        }

        if (SelectedSatchelSeed != SatchelSeed.Ember || _emberRules is not { } rules || _emberMotion is not { } motion || EmberSeeds == 0 || RangedSeed is not null || _rangedStance.OwnsMovement || ShovelFrame is not null || BombOwnsAction ||
            !Inventory.IsHeld(InventoryItem.SeedSatchel, pressed) || ControlsLocked || Sword.LocksMovement ||
            Vitality.Knockback != 0 || Vitality.Health == 0 || Pit?.ControlsLocked == true ||
            _bracelet?.OwnsAction == true || Room.Outdoors ||
            Room.Terrain.At(RoomTerrain.TileUnder(Position)) != LinkTerrain.Normal)
            return;
        Ember = new(Position, Facing, rules, motion);
        Ember.Scan(_roomTorches);
        EmberSeeds--;
    }
}
