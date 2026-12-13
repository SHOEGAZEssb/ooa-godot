namespace Oracles;

// shopkeeper.s, INTERAC_SHOPKEEPER $46:$00 (Horon Village).
internal sealed class HoronShopkeeper : NativeNpcRoomEntity, IPlayerRestriction
{
    private const int Enabled = 0x40, State = 0x44, Direction = 0x48, Angle = 0x49, Pressed = 0x71,
        Result = 0x7a, ItemPage = 0x7b, Passed = 0x7d;
    internal const int Product = 0x77, AlreadyOwned = 0x78, Member = 0x7e;
    private const int Waiting = 1, Talk = 2, BlockPassage = 3, Running = 4, BehindCounter = 6;
    private const int Radius = 6, CounterWidth = 0x14, PassageHeight = 0x30, PassageWidth = 8;
    private const int Freeze = 0x81, FaceRight = 1;
    internal const string Welcome = "shopkeeperScript_lynnaShopWelcome";
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    public override bool UpdatesDuringDialogue => true;
    public override bool UpdatesDuringRoomEntityFreeze => true;
    public bool DisablesSword => false;
    public bool DisablesItems => true;
    public bool DisablesRingTransformations => true;

    internal HoronShopkeeper(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    { _session = session; _data = data; }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        ConsumePriceUpdate();
        const int alwaysUpdate = 0x80, lockChests = 0x80, initialAngle = 4;
        WriteByte(Enabled, ReadByte(Enabled) | alwaysUpdate);
        _session.Memory.SetField("wcca2", lockChests);
        WriteByte(Angle, initialAngle);
        WriteByte(Member, _session.Inventory.HasTreasure(SeasonsTreasureId.MembersCard) ? 1 : 0);
        Npc.SetCollisionRadii(Radius, CounterWidth);
        Npc.SetBlocksLink(true);
        Npc.SetScriptVisible(true);
        Script = new HoronShopScriptHost(this, _session, _data);
        Npc.SetScriptButtonSensitive(true);
        Npc.AnimateAsNpcOneUpdate(frame.Player);
        return false;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        ConsumePriceUpdate();
        switch (ReadByte(State))
        {
            case Waiting:
            case BehindCounter:
                WaitForLink(frame.Player);
                break;
            case Talk:
                SelectConversation();
                break;
            case BlockPassage:
                Load("shopkeeperScript_blockLinkAccess");
                break;
            case Running:
                Script!.AdvanceObjectUpdate(frame.Player);
                if (!Script.HasState) CompleteConversation();
                break;
        }
        Npc.AnimateAsNpcOneUpdate(frame.Player);
        return true;
    }

    private void ConsumePriceUpdate()
    {
        const int scrolling = 2;
        var memory = _session.Memory;
        int shop = memory.ReadField("wInShop");
        if ((shop & HoronShopItem.PriceChanged) != 0 && memory.ReadField("wScrollMode") != scrolling)
            memory.SetField("wInShop", (byte)(shop & ~HoronShopItem.PriceChanged));
    }

    private void WaitForLink(Player link)
    {
        bool behind = ReadByte(State) == BehindCounter;
        if (!behind && _session.Dialogue.IsOpen) return;
        if (ReadByte(Pressed) != 0)
        {
            WriteByte(Pressed, 0);
            Npc.SetScriptButtonSensitive(false);
            int angle = OracleObjectMovement.Shared.RelativeAngle(Npc.Position.Floor(), link.Position.Floor());
            const int quarter = ObjectAngle.FullTurn / 4;
            int direction = ((angle + quarter / 2) & ObjectAngle.Mask) / quarter;
            WriteByte(Angle, angle);
            WriteByte(Direction, direction);
            SetAnimation(direction);
            _session.DisabledObjects = Freeze;
            WriteByte(State, Talk);
            return;
        }

        var delta = link.Position.Floor() - Npc.Position.Floor();
        if (behind)
        {
            if (delta.X > 0) Resume();
            return;
        }
        if (ReadByte(Passed) == 0 && link.EnemyContactHeightOverlaps(0) &&
            OracleObjectMath.ObjectAxisOverlaps((int)delta.Y, PassageHeight, (int)NpcCharacter.LinkCollisionRadius) &&
            OracleObjectMath.ObjectAxisOverlaps((int)delta.X, PassageWidth, (int)NpcCharacter.LinkCollisionRadius))
        {
            Npc.SetCollisionRadii(PassageHeight, PassageWidth);
            WriteByte(State, BlockPassage);
            return;
        }
        const int exitLimit = 0x69;
        if (delta.X <= 0)
        {
            const int firstPage = 0xd0;
            Npc.SetCollisionRadii(Radius, Radius);
            WriteByte(State, BehindCounter);
            WriteByte(Passed, firstPage + _session.Entities.InteractionSlots.RequireIndex(this));
        }
        else if ((int)link.Position.Y > exitLimit && _session.Memory.ReadField("wLinkGrabState") != 0)
        {
            _session.DisabledObjects = Freeze;
            link.SetScriptedCoordinateHigh(horizontal: false, exitLimit);
            Npc.SetCollisionRadii(Radius, Radius);
            Load("shopkeeperSubid2Script_stopLink");
        }
        else Npc.SetCollisionRadii(Radius, CounterWidth);
    }

    private void Load(string name)
    {
        WriteByte(State, Running);
        ((HoronShopScriptHost)Script!).Load(name);
    }

    private void SelectConversation()
    {
        var inventory = _session.Inventory;
        if (!inventory.HasTreasure(TreasureId.Sword))
        {
            Load("shopkeeperScript_notOpenYet");
            return;
        }
        var stock = _session.Entities.EntityAdapters<HoronShopItem>();
        if (_session.Memory.ReadField("wLinkGrabState") == 0)
        {
            Load(stock.Any(item => !item.Finished) ? Welcome : "shopkeeperScript_boughtEverything");
            return;
        }
        const int heldPage = HoronShopItem.RelatedObject + 1;
        int page = _session.Memory.ReadWramByte(heldPage);
        var item = stock.Single(slot => slot.Page == page).Item.Record;
        WriteByte(ItemPage, page);
        WriteByte(Product, item.SubId);
        byte tooExpensive = (byte)(inventory.Rupees < item.Price ? 1 : 0);
        _session.Memory.SetField("wShopHaveEnoughRupees", tooExpensive);
        _session.Memory.SetField("wcbad", tooExpensive);
        static byte Bcd(int value) => (byte)((value / 10 % 10 << 4) | value % 10);
        _session.Memory.SetField("wTextNumberSubstitution", Bcd(item.Price));
        _session.Memory.SetField("wTextNumberSubstitution", Bcd(item.Price / 100), 1);
        bool full = item.SubId switch
        {
            HoronShopItem.Hearts => inventory.HealthQuarters == inventory.MaxHealthQuarters,
            HoronShopItem.Bombs => inventory.Bombs == inventory.MaxBombs,
            HoronShopItem.Shield or HoronShopItem.IronShield or HoronShopItem.MirrorShield =>
                inventory.HasTreasure(TreasureId.Shield),
            HoronShopItem.Flute => inventory.HasTreasure(TreasureId.Flute),
            HoronShopItem.GashaSeed => false,
            _ => throw new NotSupportedException($"shopkeeper.s: cannot sell $47:${item.SubId:x2}.")
        };
        WriteByte(AlreadyOwned, full ? 1 : 0);
        Load("shopkeeperScript_purchaseItem");
    }

    private void CompleteConversation()
    {
        const int refused = 0xff;
        _session.DisabledObjects = 0;
        int result = ReadByte(Result);
        if (result != 0)
        {
            WriteByte(Result, 0);
            bool purchased = result != refused;
            if (purchased) _session.DisabledObjects = Freeze;
            _session.Entities.EntityAdapters<HoronShopItem>().Single(slot => slot.Page == ReadByte(ItemPage))
                .BeginSettlement(purchased);
        }
        Script!.BindObject(Npc);
        Resume();
    }

    private void Resume()
    {
        WriteByte(State, Waiting);
        Npc.SetCollisionRadii(Radius, _session.Link.Position.X > Npc.Position.X ? CounterWidth : Radius);
        SetAnimation(FaceRight);
        Npc.SetScriptButtonSensitive(true);
    }
}
