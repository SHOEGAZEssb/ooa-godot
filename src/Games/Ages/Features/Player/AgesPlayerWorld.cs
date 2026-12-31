
namespace Oracles;

/// <summary>Binds Ages interactions, transitions and script gates to Link's shared world services.</summary>
public sealed class AgesPlayerWorld : PlayerWorld, IPlayerWorld
{
    private string AssetRoot => _rooms.AssetRoot;

    private readonly AgesRoomTransitionController _transitions;
    private readonly InteractionController _interactions;
    private readonly OverworldKeyholeController _keyholes;
    private readonly SeedShooterController _seedShooter;
    private readonly RoomEventController _roomEvents;
    private readonly InventoryState _inventory;

    public bool RequestDeepWaterDive(Player player, int packedPosition) =>
        _transitions.RequestDeepWaterDive(player, packedPosition);
    public bool RequestUnderwaterSurface(Player player, ActiveTerrainInfo terrain) =>
        _transitions.RequestUnderwaterSurface(player, terrain);
    public bool NativeTimeWarpSourceLink => _transitions.NativeTimeWarpSourceLink;
    public bool NativeTimeWarpArrivalMotionOwner => _transitions.NativeTimeWarpArrivalMotionOwner;
    public (int Substate, int Counter)? NativeTimeWarpArrivalRegisters => _transitions.NativeTimeWarpArrivalRegisters;
    public bool PassesNpcs => _transitions.TimeWarpDestinationActive || _entities.PlayerPassesNpcs;
    public bool InteractionMenusDisabled => _entities.PlayerMenusDisabled || _roomEvents.MenusDisabled;
    public bool DialogueOpen => _interactions.DialogueOpen;
    /// <inheritdoc/>
    public bool NativeTextActive => _entities.TextActiveSource();
    public bool ItemUsageDisabled => _entities.PlayerItemUsageDisabled;
    /// <summary>
    /// Room scripts can freeze Link and item parents with $81 while key-sprite interactions continue.
    /// </summary>
    public bool PlayerUpdatesFrozen => _entities.PlayerUpdatesFrozen || _roomEvents.FreezesNonInteractionObjects;
    public bool NativePaletteChanging => _entities.DoorPaletteFadeActive;
    public bool LinkDisabled => _roomEvents.DisablesLink;
    /// <summary>An active room event also prevents movement.</summary>
    public override bool MovementDisabled => base.MovementDisabled || _roomEvents.Active;
    public byte NativeObjectDisableMask => _entities.RuntimeState.ReadField("wDisabledObjects");
    public int RaisedFloorOffset
    {
        get => unchecked((sbyte)_entities.RuntimeState.ReadField("wLinkRaisedFloorOffset"));
        set => _entities.RuntimeState.SetField("wLinkRaisedFloorOffset", unchecked((byte)value));
    }
    /// <summary>Time travel also suppresses ordinary player contact.</summary>
    public override bool PlayerContactDisabled => _transitions.TimeWarpActive || base.PlayerContactDisabled;
    public bool SeedShooterActive => _seedShooter.ShooterActive;
    public int SeedShooterAngle => _seedShooter.ShooterAngle;
    public bool SwitchHookActive => _entities.SwitchHook?.Active == true;
    protected override bool BoomerangBlockedByGame(Player player) =>
        Underwater || SideScrolling && _inventory.HasTreasure(TreasureId.MermaidSuit) &&
        (SideScrollActiveTiles.ActiveType & SideScrollTileType.Water) != 0 || SwitchHookActive;
    protected override bool BombchuBlockedByGame(Player player) =>
        Underwater || SideScrolling && _inventory.HasTreasure(TreasureId.MermaidSuit) &&
        (SideScrollActiveTiles.ActiveType & SideScrollTileType.Water) != 0 ||
        _entities.RaftSpecialObjectPresent;
    public bool SomariaActive => _entities.Somaria?.Active==true;
    protected override void InterruptGameItemsForBiggoron()
    {
        _seedShooter.InterruptShooter();
        _entities.SwitchHook?.ClearParent();
        CancelSomaria();
    }
    public int SomariaAnimationMode => _entities.Somaria?.Parent?.Mode??0;
    public int SomariaAnimationFrame => _entities.Somaria?.Parent?.Frame??0;
    public void BeginSomaria(Player player,bool underwater) => _entities.Somaria!.Begin(player,underwater);
    public void UpdateSomariaParent() => _entities.Somaria?.UpdateParent();
    public void CancelSomaria() => _entities.Somaria?.Cancel();
    public bool SwitchHookExchangeActive => _entities.SwitchHook?.ExchangeActive == true;
    /// <summary>
    /// Starting Somaria can return false. Only a successful Switch Hook start requests the warp check.
    /// </summary>
    public bool HandleGameItemInput(Player player, int item, Vector2 input, bool primaryButton,
        bool primaryInputSuppressed, bool braceletParentAtInput)
    {
        if (item == TreasureId.CaneOfSomaria)
            player.StartSomariaAction(this, input, primaryInputSuppressed, braceletParentAtInput);
        if (item != TreasureId.SwitchHook || !player.CanBeginSwitchHook) return false;
        CancelSomaria();
        return _entities.SwitchHook?.TryBegin(player, input)==true;
    }
    public void UpdateSwitchHookParent(Player player) => _entities.SwitchHook?.UpdateParent(player);
    public void InterruptSwitchHook(bool discard) => _entities.SwitchHook?.Interrupt(discard);
    public bool Underwater =>
        (_terrain.CurrentTilesetFlags & (int)TilesetFlags.Underwater) != 0;
    public void CreateBabyTransformationPoof(Vector2 position, int z) => _entities.TryCreateBabyTransformationPoof(position, z);

    public AgesPlayerWorld(
        AgesRoomTransitionController transitions,
        InteractionController interactions,
        RoomCollision collision,
        OverworldKeyholeController keyholes,
        CombatController combat,
        RoomEntityManager entities,
        SeedShooterController seedShooter,
        HarpController harp,
        RoomEventController roomEvents,
        InventoryState inventory,
        OracleSoundEngine sound,
        Func<bool> collisionsDisabled,
        RoomSession rooms, GameplaySceneGraph scene)
        : base(rooms, transitions, entities, collision, sound, collisionsDisabled, combat, scene, harp)
    {
        _transitions = transitions;
        _interactions = interactions;
        _keyholes = keyholes;
        _seedShooter = seedShooter;
        _roomEvents = roomEvents;
        _inventory = inventory;
    }

    public bool TryInteract(Player player) => _interactions.TryInteract(player);
    public bool TrySecondaryInteract(Player player) =>
        _interactions.TrySecondaryInteract(player);
    /// <summary>Cancels Somaria before the bomb attempt, including unsuccessful attempts.</summary>
    public override bool TryUseBomb(Player player)
    {
        CancelSomaria();
        return base.TryUseBomb(player);
    }
    /// <summary>Cancels Somaria before the Bracelet attempt, even if the parent cannot start.</summary>
    public override bool TryUseBracelet(Player player, bool primaryButton)
    {
        CancelSomaria();
        return base.TryUseBracelet(player, primaryButton);
    }
    public bool TryBeginSeedShooter(
        Player player, bool primaryButton, Vector2 movementInput)
    {
        if(BiggoronActive) return false;
        CancelSomaria();
        return _seedShooter.TryBeginShooter(player, primaryButton, movementInput);
    }
    /// <inheritdoc/>
    public bool UpdateSeedShooter(
        Player player, Vector2 movementInput,
        bool primaryHeld, bool secondaryHeld,
        bool directionJustPressed) =>
        _seedShooter.UpdateShooter(
            player, movementInput, primaryHeld, secondaryHeld,
            directionJustPressed);
    public void InterruptSeedShooter() => _seedShooter.InterruptShooter();
    /// <summary>Also interrupts the Shooter and clears Switch Hook and Somaria parents.</summary>
    public override void ClearItemParents(Player player)
    {
        base.ClearItemParents(player);
        _seedShooter.InterruptShooter();
        _entities.SwitchHook?.ClearParent();
        _entities.Somaria?.ClearParent();
    }
    protected override bool UpdateNativeTileContact(byte handler,Vector2 position,Vector2I facing,Vector2 input) =>
        _keyholes.UpdatePushAttempt(position,facing,input);
    /// <summary>Riding an object suppresses the ordinary tile warp check.</summary>
    public override bool CheckTileWarp(Player player) => !RidingObject && base.CheckTileWarp(player);
    /// <inheritdoc/>
    public void CheckRoomExit(Player player)
    {
        if (!player.ApplicationUpdateOwned)
            _transitions.CheckRoomExit(player);
    }
}
