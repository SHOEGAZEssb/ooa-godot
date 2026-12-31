namespace Oracles;

internal sealed class TokayShopItemRoomEntity(TokayShopItem item, RoomEntityManager entities, TokayTradingEvent trading)
    : RoomEntityAdapter<TokayShopItem>(item, item.SetTransitionDrawOffset, NativeObjectPool.Interaction),
        IFixedRoomEntity, IRoomBlocker, IRoomEntityLifetime, INativeInteractionRoomEntity,
        INativeAButtonRoomEntity, INativeObjectGraphicsInitialization, IScreenTransitionPreloadRoomEntity,
        IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private NativeInteractionState _state = null!;
    private TokayShopItemScriptHost? _script;
    private int _slot;
    private int _graphicsSubid = -1;
    public bool Finished => Entity.Removed;
    public bool NativeInitializationPending => !Finished && (_state?[0x44] ?? 0) == 0;
    public bool UpdatesDuringDialogue => true;
    public bool UpdatesDuringRoomEntityFreeze => true;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !Finished && !PurchasedOrUnavailable &&
        CurrentVariant != _graphicsSubid ? InteractionGraphicsHeaders.For(AssetRoot).Get(0x81, CurrentVariant) : null;

    private InventoryState Inventory => trading.Context.Inventory;
    private bool PurchasedOrUnavailable => Entity.OriginalSubId switch
    {
        0 => trading.Context.Rooms.SaveData.HasGlobalFlag(trading.Shop.BoughtFeatherFlag),
        1 => trading.Context.Rooms.SaveData.HasGlobalFlag(trading.Shop.BoughtBraceletFlag),
        _ => NativeInitializationPending && !trading.Context.Rooms.SaveData.HasGlobalFlag(trading.Shop.BoughtBraceletFlag)
    };
    private int CurrentVariant => Entity.OriginalSubId switch
    {
        0 => Inventory.HasTreasure(TreasureId.Feather) ? 2 : 0,
        1 => Inventory.HasTreasure(TreasureId.Bracelet) ? 3 : 1,
        _ => NativeInitializationPending ? Math.Clamp(4 + Math.Max(0, Inventory.ShieldLevel - 1), 4, 6) : _state[0x43]
    };

    public void BindNativeInteractionSlot(int slot)
    {
        _slot = slot;
        _state = new(entities.RuntimeState, slot);
        _state.Clear();
        _state[0x40] = 1; _state[0x41] = 0x81; _state[0x42] = Entity.OriginalSubId;
        _state.Position = Entity.Position;
    }

    public void ReleaseNativeInteractionSlot()
    {
        _script?.Cancel();
        _state.Clear();
        Entity.Remove();
    }

    internal void Delete() => Entity.Remove();

    public bool TryQueueAButton(Player player)
    {
        if (Finished || _script is null || (_state[0x71] & 1) != 0 ||
            !NativeAButtonProbe.Contains(player, _state.Position, _state[0x66], _state[0x67])) return false;
        _script.Queue();
        return true;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        if (NativeInitializationPending)
        {
            Initialize();
            return;
        }

        // interactionAnimateAsNpc resolves the stock collision after Link's
        // physical movement; it must not cancel his native speed beforehand.
        LinkObjectBlocking.PreventPassing(frame.Player,_state.Position,_state[0x66],_state[0x67]);
        Entity.UpdateFrame();
        Entity.ZIndex = ObjectDrawPriority.RelativeToLink(Entity.Position.Y, frame.Player);
        _state[0x5a] = 0xc0 | ObjectDrawPriority.ToVisibleBucket(Entity.ZIndex);
        SampleInventory();
        if (PurchasedOrUnavailable) { Entity.Visible = false; _state[0x5a] &= 0x7f; }
        else TransformStock(CurrentVariant);
        _script!.Advance();
    }

    private void Initialize()
    {
        int initialVariant = CurrentVariant;
        bool unavailable = PurchasedOrUnavailable;
        _state[0x44] = 1;
        _state[0x40] |= 0x80;
        _state[0x73] = 0x0a;
        _state[0x66] = _state[0x67] = trading.Shop.ItemCollisionRadius;
        _state[0x43] = Entity.OriginalSubId >= 4 ? initialVariant : Entity.OriginalSubId;
        if (unavailable) { Delete(); return; }
        SampleInventory();
        TransformStock(initialVariant);
        Entity.DeleteOnInitialization = false;
        Entity.UpdateFrame();
        _state[0x5a] = 0x82;
        _script = new(trading, this, _state);
        entities.RegisterAButtonInteractionSlot(_slot);
    }

    private void SampleInventory()
    {
        for (int offset = 0x78; offset <= 0x7b; offset++) _state[offset] = 0;
        int seed = _state[0x43] == 0 ? TreasureId.MysterySeeds : TreasureId.ScentSeeds;
        if (Inventory.HasTreasure(TreasureId.SeedSatchel) && Inventory.HasTreasure(seed))
        {
            int amount = seed == TreasureId.MysterySeeds ? Inventory.MysterySeeds : Inventory.ScentSeeds;
            int value = amount + 1; // raw packed BCD from checkTreasureObtained
            _state[0x79] = value;
            if (value >= 0x10) _state[0x78] = value;
        }
        _state[0x7a] = Inventory.HasTreasure(TreasureId.Shovel) ? 1 : 0;
        if (Inventory.HasTreasure(TreasureId.Shield)) _state[0x7d] = 1;
        if (Entity.OriginalSubId < 2)
            _state[0x7c] = Entity.OriginalSubId == 0 ? TreasureId.Feather : TreasureId.Bracelet;
    }

    private void TransformStock(int variant)
    {
        _state[0x42] = variant;
        // checkTransformItem calls interactionInitGraphics on every visit.
        if (_graphicsSubid == variant)
        {
            _state[0x60] = Entity.NativeInitialAnimationCounter;
            _state[0x61] = Entity.NativeInitialAnimationParameter;
            return;
        }
        _graphicsSubid = variant;
        int treasure = variant switch { 0 => TreasureId.Feather, 1 => TreasureId.Bracelet,
            2 or 3 => TreasureId.Shovel, _ => TreasureId.Shield };
        var visual = trading.Shop.Visual(variant) with { Order = Entity.Placement.Order, Y = Entity.Placement.Y, X = Entity.Placement.X };
        Entity.Initialize(visual, Entity.OriginalSubId, variant, treasure, trading.Shop.ItemCollisionRadius);
        _state[0x60] = Entity.NativeInitialAnimationCounter;
        _state[0x61] = Entity.NativeInitialAnimationParameter;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) Initialize();
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public bool BlocksBeforeInteractions => false;
    public bool BlocksLink(Vector2 linkCenter) => Entity.BlocksLink(linkCenter);
}
