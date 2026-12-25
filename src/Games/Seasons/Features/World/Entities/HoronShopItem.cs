namespace Oracles;

// shopItem.s runs in placement order, before the shopkeeper's slot.
internal sealed class HoronShopItem : RoomEntityAdapter<ShopItem>, INativeInteractionRoomEntity,
    IFixedRoomEntity, IRoomEntityLifetime, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization
{
    private const int Enabled = 0x40, Id = 0x41, SubId = 0x42, State = 0x44, Substate = 0x45,
        VisibleFlags = 0x5a, RadiusY = 0x66, RadiusX = 0x67, ShelfY = 0x70, ShelfX = 0x71;
    private const int OnShelf = 1, Carried = 2, Purchase = 3, Return = 4, Received = 5;
    private const int ItemRadius = 7, LinkRadius = 6, NegativeReach = 6, PositiveReach = 5;
    internal const int RelatedObject = 0xd018, PriceChanged = 4;
    private const int ShelfPriority = 0x83, HeldPriority = 0x80, Height = 0x4f;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    private readonly NativeObjectInstruction _source;
    private readonly OracleRoomData _room;
    private readonly Lazy<Texture2D[]> _digits;
    private NativeInteractionState _state = null!;
    private bool _grabbable;
    internal ShopItem Item => Entity;
    internal int Page => _state.Page;
    public bool Finished { get; private set; }
    // shopItemPopStackAndDeleteSelf returns from updateInteractions itself.
    public bool EndsInteractionPass => Finished;
    public bool NativeInitializationPending => !Finished && !Entity.Initialized;
    private bool ShopLoaded => (_session.Memory.ReadField("wInShop") & 2) != 0;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => NativeInitializationPending && ShopLoaded
        ? ShopRules.GraphicsHeader(_room.AssetRoot, ResolveStock(publish: false)) : null;
    public bool UpdatesDuringDialogue => NativeInitializationPending;
    public bool UpdatesDuringRoomEntityFreeze => NativeInitializationPending || _state[State] is Purchase or Received;

    internal HoronShopItem(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room, Lazy<Texture2D[]> digits)
        : this(new ShopItem { Visible = false, ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex },
            session, data, source, room, digits) { }

    private HoronShopItem(ShopItem item, SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room, Lazy<Texture2D[]> digits)
        : base(item, item.SetTransitionDrawOffset, NativeObjectPool.Interaction)
    { _session = session; _data = data; _source = source; _room = room; _digits = digits; }

    public void BindNativeInteractionSlot(int slot)
    {
        _state = new(_session.Memory, slot);
        _state.Clear();
        _state[Enabled] = 1;
        _state[Id] = _source.Id;
        _state[SubId] = _source.SubId;
        _state.Position = new(_source.X, _source.Y);
    }

    public void ReleaseNativeInteractionSlot()
    {
        if (Entity.Held || Entity.Purchasing)
        {
            Drop();
            Entity.ReturnToShelf(_session.Link);
        }
        if (_state[State] is Purchase or Received) Unlock();
        _state.Clear();
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) Initialize();
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    private StockRecord? ResolveStock(bool publish)
    {
        const int secondEssence = 2, rickyFlute = 0x20;
        var inventory = _session.Inventory;
        if (!inventory.HasTreasure(TreasureId.Sword)) return null;
        var save = _session.Save;
        bool linked = _session.Memory.ReadField("wIsLinkedGame") != 0;
        bool canBuyFlute = !linked && !inventory.HasTreasure(TreasureId.Flute) &&
            (save.ReadField("wRickyState") & rickyFlute) == 0 &&
            (save.ReadField("wEssencesObtained") & secondEssence) != 0;
        byte flags = ShopRules.StockFlags(save.ReadField("wBoughtShopItems2"),
            canBuyFlute, inventory.HasTreasure(TreasureId.Bombchus));
        if (publish) save.WriteField("wBoughtShopItems2", flags);
        int flagsAddress = _session.Memory.FieldAddress("wBoughtShopItems2");
        int id = linked && _source.SubId == ShopRules.Shield ? ShopRules.GashaSeed : _source.SubId;
        return ShopRules.ResolveStock(address => address == flagsAddress ? flags : save.ReadWramByte(address),
            id, Page, _source.Y, _source.X, subId => _data.ShopItem(subId, _session.Entities.Treasures));
    }

    private void Initialize()
    {
        if (!ShopLoaded) return;
        if (ResolveStock(publish: true) is not { } stock)
        {
            Finished = true;
            return;
        }
        _state[SubId] = stock.Item.SubId;
        _state[State] = OnShelf;
        _state[RadiusX] = _state[RadiusY] = ItemRadius;
        _state[ShelfY] = _source.Y;
        _state[ShelfX] = stock.X;
        _state.Position = new(stock.X, stock.Y);
        _state[VisibleFlags] = ShelfPriority;
        Entity.Initialize(stock, _room, _digits.Value);
        Entity.Visible = true;
        UpdatePrice(clear: false);
    }

    // shopItemGetTilesForRupeeDisplay builds the native tile request. ShopItem draws
    // the same digits on the gameplay field and hides them while the product is held.
    private void UpdatePrice(bool clear)
    {
        const int tilePage = 0xd8, digitBase = 0x30, space = 0x20, header = 3, stride = 2, palette = 3;
        var memory = _session.Memory;
        string price = Entity.Record.Price.ToString(System.Globalization.CultureInfo.InvariantCulture);
        memory.SetField("wTmpcec0", (byte)Entity.Record.PriceTile);
        memory.SetField("wTmpcec0", tilePage, 1);
        memory.SetField("wTmpcec0", (byte)price.Length, 2);
        for (int i = 0; i < price.Length; i++)
        {
            int offset = header + i * stride;
            memory.SetField("wTmpcec0", (byte)(clear ? space : digitBase + price[i] - '0'), offset);
            memory.SetField("wTmpcec0", palette, offset + 1);
        }
        if (clear) memory.SetField("wTmpcec0", space, header + stride * 2);
        memory.SetField("wInShop", (byte)(memory.ReadField("wInShop") | PriceChanged));
    }

    internal bool TryGrab(Player player)
    {
        const int interactionGrab = 0x83, grabbedFlag = 2;
        if (Entity.Held) return true;
        if (!_grabbable || !Entity.CanPickup(player, ItemRadius, LinkRadius, NegativeReach, PositiveReach)) return false;
        _grabbable = false;
        Entity.Pickup(player);
        _state[Enabled] |= grabbedFlag;
        _state[State] = Carried;
        _state[Substate] = 0;
        _session.Memory.SetField("wLinkGrabState", interactionGrab);
        _session.Memory.SetWramByte(RelatedObject, Enabled);
        _session.Memory.SetWramByte(RelatedObject + 1, _state.Page);
        return true;
    }

    private void Drop()
    {
        _session.Memory.SetField("wLinkGrabState", 0);
        _session.Memory.SetField("wLinkGrabState2", 0);
        _state[Enabled] = 1;
    }

    internal void BeginSettlement(bool purchased)
    {
        _state[State] = purchased ? Purchase : Return;
        Entity.BeginPurchase(_session.Link);
        Drop();
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        switch (_state[State])
        {
            case 0: Initialize(); break;
            case OnShelf: _grabbable = true; break;
            case Carried:
                Entity.UpdateFrame(frame.Player);
                _state.Position = frame.Player.Position.Floor();
                _state[Height] = (int)(Entity.Position.Y - _state.Position.Y);
                if (_state[Substate] == 0)
                {
                    const int fullyLifted = 8;
                    _state[Substate] = 1;
                    _session.Memory.SetField("wLinkGrabState2", fullyLifted);
                    _state[VisibleFlags] = HeldPriority;
                    UpdatePrice(clear: true);
                    break;
                }
                const int faceButtons = 3, reach = 0x0d, shelfLimit = 0x3d;
                int dx = (int)frame.Player.Position.X - _state[ShelfX];
                if ((_session.Memory.ReadField("wGameKeysJustPressed") & faceButtons) == 0 ||
                    dx <= -reach || dx > reach || frame.Player.Position.Y >= shelfLimit ||
                    frame.Player.FacingVector != Vector2I.Up) break;
                goto case Return;
            case Return:
                Entity.ReturnToShelf(frame.Player);
                _state.Position = Entity.ShelfPosition;
                _state[Height] = 0;
                UpdatePrice(clear: false);
                _state[State] = OnShelf;
                _state[VisibleFlags] = ShelfPriority;
                Drop();
                break;
            case Purchase:
                var item = Entity.Record;
                _session.Inventory.AddRupees(-item.Price);
                _session.Inventory.GiveTreasure(item.TreasureId, item.Parameter);
                int sound = _session.Entities.Treasures.GetBehaviour(item.TreasureId).Sound;
                if (sound != SoundId.MusNone) _session.Sound.PlaySound(sound);
                _state[State] = Received;
                const int twoHanded = 1;
                _session.Link.RequestGetItemState(twoHanded);
                if (item.ItemTextId != 0) _session.ShowText(item.ItemTextId, _data.Text(item.ItemTextId));
                break;
            case Received:
                if (_session.Dialogue.IsOpen) break;
                Unlock();
                Entity.FinishPurchase(frame.Player);
                Finished = true;
                break;
        }
    }

    private void Unlock()
    {
        _session.DisabledObjects = 0;
        _session.Memory.SetField("wMenuDisabled", 0);
    }
}
