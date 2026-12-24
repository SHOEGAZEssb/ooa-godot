namespace Oracles;

// subrosianShop.s uses the live subid to select a price, script, graphics and reward.
internal sealed class SubrosianMarketItem : NativeNpcRoomEntity
{
    private const int Ribbon = 0, BombUpgrade = 1, Shield = 0x0a, MembersCard = 0x0d;
    private const int Enabled = 0x40, State = 0x44, Pressed = 0x71, CanBuy = 0x7b, Result = 0x7d;
    private const int OnShelf = 1, Offering = 2, Purchased = 3, Refused = 0x80, BlockMenu = 0x80;
    private const int CurrencyOffset = 0x77, CurrencyAmount = 0x78, OrePriceIndex = 0x79;
    private const int Substate = 0x45, HoldItem = 1, Fuse = 2, Explosion = 3, Refill = 4;
    private const int PriceStride = 4, RewardStride = 2, InventoryPage = 0xc600;
    private readonly SeasonsGameplaySession _session;
    private readonly SeasonsTalkNpcDatabase _data;
    private readonly NativeObjectInstruction _source;
    private readonly OracleRoomData _room;
    private int ItemSubtype => ReadByte(0x42);
    private const int Counter1 = 0x46, Counter2 = 0x47;
    private bool _fading;
    public override bool UpdatesDuringDialogue => true;
    public override bool UpdatesDuringRoomEntityFreeze => true;

    internal SubrosianMarketItem(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
        NativeObjectInstruction source, OracleRoomData room)
        : base(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text)
    {
        _session = session;
        _data = data;
        _source = source;
        _room = room;
        Npc.DeferNativeGraphics();
    }

    private static int SelectItem(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data, int shelf)
    {
        const int thirdEssence = 1 << 2;
        var prices = data.NativeTable("market-prices");
        var bought = session.Save.ReadField("wBoughtSubrosianShopItems");
        for (int item = shelf; item * PriceStride < prices.Length; item++)
        {
            if (item == Shield && (session.Inventory.ShieldLevel >= 2 || session.Inventory.HasTreasure(TreasureId.Shield))) continue;
            if (item == MembersCard && ((session.Save.ReadField("wEssencesObtained") & thirdEssence) == 0 ||
                session.Inventory.HasTreasure(SeasonsTreasureId.MembersCard))) continue;
            if ((bought & prices[item * PriceStride]) == 0) return item;
        }
        throw new InvalidOperationException($"subrosianShop.s: no stock for shelf ${shelf:x2}, flags ${bought:x2}.");
    }

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        const int alwaysUpdate = 0x80;
        WriteByte(Enabled, ReadByte(Enabled) | alwaysUpdate);
        // The placed shelf subtype remains in its slot until state zero selects stock.
        int selected = SelectItem(_session, _data, ItemSubtype);
        if (selected != ItemSubtype)
        {
            WriteByte(0x42, selected);
            Vector2 position = Npc.Position;
            _data.Create(_source with { SubId = selected }, _room, _session.World.SpritePalettes, Npc);
            Npc.Position = position;
        }
        else Npc.InitializeDeferredGraphics();
        var prices = _data.NativeTable("market-prices");
        for (int i = 1; i < PriceStride; i++)
            WriteByte(CurrencyOffset + i - 1, prices[ItemSubtype * PriceStride + i]);
        Npc.SetScriptVisible(true);
        Npc.SetExplicitDrawPriority(ObjectDrawPriority.BehindLinkZIndex);
        Script = new SubrosianMarketScriptHost(this, _session, _data, ItemSubtype);
        Npc.SetScriptButtonSensitive(true);
        return false;
    }

    private int CurrencyAddress => InventoryPage | ReadByte(CurrencyOffset);
    private int CurrencyCost => ReadByte(CurrencyAmount);
    internal int OreCost => _session.Entities.Treasures.RupeeValue(ReadByte(OrePriceIndex));

    private bool CanAfford() => ItemSubtype == Ribbon
        ? _session.Inventory.HasTreasure(SeasonsTreasureId.StarOre)
        : _session.Inventory.OreChunks >= OreCost &&
            (CurrencyCost == 0 || _session.Save.ReadWramByte(CurrencyAddress) >= CurrencyCost);

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (ReadByte(State) == Purchased)
        {
            AdvancePurchase(frame.Player);
            return true;
        }
        Npc.AnimateAsNpcOneUpdate(frame.Player);
        if (ReadByte(State) == OnShelf)
        {
            if (ReadByte(Pressed) == 0) return true;
            WriteByte(Pressed, 0);
            WriteByte(Result, 0);
            WriteByte(CanBuy, CanAfford() ? 1 : 0);
            WriteByte(State, Offering);
            return true;
        }
        Script!.AdvanceObjectUpdate(frame.Player);
        if (Script.HasState) return true;
        if ((ReadByte(Result) & Refused) != 0)
        {
            WriteByte(State, OnShelf);
            Script.BindObject(Npc);
            Npc.SetScriptButtonSensitive(true);
            return true;
        }
        WriteByte(State, Purchased);
        _session.Memory.SetField("wMenuDisabled", BlockMenu);
        return true;
    }

    private void AdvancePurchase(Player player)
    {
        switch (ReadByte(Substate))
        {
            case 0:
                Npc.SetScriptButtonSensitive(false);
                Npc.SetBlocksLink(false);
                Npc.SetExplicitDrawPriority(ObjectDrawPriority.FixedHighPriorityZIndex);
                const int itemHeight = 14, xHigh = 0x4d, yHigh = 0x4b;
                Vector2 link = OracleObjectMath.ToPixelPosition(player.Position);
                WriteByte(xHigh, (int)link.X);
                WriteByte(yHigh, (int)link.Y - itemHeight);
                // $cc6a/$cc6b request LINK_STATE_04 with parameter $01. Link
                // owns the pose and its text/mask release on subsequent updates.
                player.RequestGetItemState(1);
                Pay();
                // The original initializes both slot counters for every purchase.
                WriteByte(Counter1, FuseUpdates);
                WriteByte(Counter2, FlashPeriod);
                if (ItemSubtype == BombUpgrade)
                {
                    WriteByte(Substate, Fuse);
                    return;
                }
                WriteByte(Substate, HoldItem);
                GiveItem();
                break;
            case HoldItem:
                if (!_session.Dialogue.IsOpen) Finish();
                break;
            default:
                AdvanceBombUpgrade();
                break;
        }
    }

    private void Pay()
    {
        // giveTreasure removes the Star Ore when granting the Ribbon.
        if (ItemSubtype == Ribbon) return;
        if (CurrencyCost > 0)
        {
            int balance = _session.Save.ReadWramByte(CurrencyAddress);
            // the ROM stores both operands in packed BCD.
            const int unitsMask = 0x0f, decimalBorrowCorrection = 6;
            int difference = balance - CurrencyCost;
            if ((balance & unitsMask) < (CurrencyCost & unitsMask)) difference -= decimalBorrowCorrection;
            _session.Save.WriteWramByte(CurrencyAddress, (byte)difference);
        }
        _session.Inventory.SpendOreChunks(OreCost);
    }

    private void GiveItem()
    {
        var rewards = _data.NativeTable("market-rewards");
        int treasure = rewards[ItemSubtype * RewardStride], parameter = rewards[ItemSubtype * RewardStride + 1];
        if (treasure == TreasureId.Ring)
        {
            var tiers = GashaSpotDatabase.For(_session.Rooms.AssetRoot);
            _session.Inventory.GiveUnappraisedRing(tiers.SelectRing(parameter, _session.Entities.NextRandomValue()));
        }
        else _session.Inventory.GiveTreasure(treasure, parameter);
        int message = _data.NativeTable("market-messages")[ItemSubtype];
        _session.ShowText(message, _data.Text(message));
        if (treasure != TreasureId.HeartPiece) _session.Sound.PlaySound(SoundId.SndGetItem);
    }

    private const int FuseUpdates = 128, FlashPeriod = 4, WhiteHoldUpdates = 30;
    private void AdvanceBombUpgrade()
    {
        const int explosionAnimation = 8, upgradeMessage = 0x2b0e;
        var transition = _session.Transitions;
        if (_fading && transition.NativePaletteFadeActive) transition.AdvanceNativeWhiteFade();
        switch (ReadByte(Substate))
        {
            case Fuse:
                WriteByte(Counter1, ReadByte(Counter1) - 1);
                if (ReadByte(Counter1) != 0)
                {
                    WriteByte(Counter2, ReadByte(Counter2) - 1);
                    if (ReadByte(Counter2) == 0)
                    {
                        WriteByte(Counter2, FlashPeriod);
                        Npc.SetBasePalette(Npc.Record.Palette ^ 1);
                    }
                    return;
                }
                // subrosianShop.s uses the normal bomb's OAM base and flags with the shop's animation.
                var bomb = new BombDatabase(_session.Rooms.AssetRoot).Data;
                Npc.SetScriptSprite(bomb.ExplosionSprite, bomb.ExplosionTileBase, bomb.ExplosionPalette,
                    _data.Animation(SeasonsInteractionId.SubrosianShop, explosionAnimation));
                _session.Sound.PlaySound(SoundId.SndBigExplosion2);
                _fading = true;
                transition.BeginNativeWhiteFade(true);
                WriteByte(Substate, Explosion);
                WriteByte(Counter2, WhiteHoldUpdates);
                break;
            case Explosion:
                Npc.AdvanceAnimationUpdates(1);
                if (transition.NativePaletteFadeActive) return;
                WriteByte(Counter2, ReadByte(Counter2) - 1);
                if (ReadByte(Counter2) != 0) return;
                Npc.SetScriptVisible(false);
                _session.Inventory.IncreaseBombCapacityAndRefill();
                transition.BeginNativeWhiteFade(false);
                WriteByte(Substate, Refill);
                break;
            case Refill:
                if (transition.NativePaletteFadeActive) return;
                Finish();
                _session.ShowText(upgradeMessage, _data.Text(upgradeMessage));
                break;
        }
    }

    private void Finish()
    {
        _session.DisabledObjects = 0;
        _session.Memory.SetField("wMenuDisabled", 0);
        Delete();
    }

    public override void ReleaseNativeInteractionSlot()
    {
        if (_fading) _session.Transitions.CancelNativeWhiteFade(clearPresentation: true);
        base.ReleaseNativeInteractionSlot();
    }
}
