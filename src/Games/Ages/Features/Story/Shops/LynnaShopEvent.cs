
namespace Oracles;

/// <summary>
/// Shared $46:$00/$01 and $47 shop flow: retail purchases, stock carrying,
/// theft prevention, and the hidden shop's chest-choice game.
/// </summary>
internal sealed partial class LynnaShopEvent : IRoomEntryEvent
{

    private readonly RoomEventContext _context;
    private readonly NativeScriptInputControl _purchaseInput;
    private readonly NativeScriptInputControl _theftInput;
    private bool _theftInProgress;
    private RoomEventResources? _resources;
    private RoomEventResources EventResources => _resources ??= new(_context, this);
    private readonly LynnaShopDatabase _normalDatabase = RoomEventSourceData.Shared.LynnaShop;
    private readonly LynnaShopDatabase _hiddenDatabase = RoomEventSourceData.Shared.HiddenShop;
    private readonly LynnaShopDatabase _advanceDatabase = RoomEventSourceData.Shared.AdvanceShop;
    private LynnaShopDatabase _database => _context.Rooms.ActiveGroup == 3 && _context.Rooms.CurrentRoom.Id == 0xfe
        ? _advanceDatabase : _context.Rooms.CurrentRoom.Id == _hiddenDatabase.Room
        ? _hiddenDatabase : _normalDatabase;
    private ShopItem? _item;
    private NpcCharacter? _shopkeeper;
    private LynnaShopEventStage _stage;
    private int _counter;
    private bool _cannotBuy;
    private bool _completesHeartContainer;
    private AdvanceShopTheftScriptHost? _advanceTheft;
    private readonly System.Collections.Generic.IReadOnlyList<CutsceneCommand> _advanceTheftCommands =
        CutsceneCommandCatalog.Load(AgesGameContent.AssetRoot + "cutscenes/advance_shop_theft_commands.tsv");

    public LynnaShopEvent(RoomEventContext context)
    {
        _context = context;
        _purchaseInput=new(context.Rooms.RuntimeState);
        _theftInput=new(context.Rooms.RuntimeState);
        context.RegisterHeartPiecePresentation(
            () => { if (_completesHeartContainer) context.Inventory.ResetCompletedHeartPieceSet(); },
            () =>
            {
                if (!_completesHeartContainer) return;
                _completesHeartContainer = false;
                context.Inventory.GiveCompletedHeartContainer(
                    context.Treasures.GetObject("TREASURE_OBJECT_HEART_CONTAINER_00"));
                context.Sound.PlaySound(SoundId.SndFilledHeartContainer);
                ShowText(0x0049);
            });
    }

    public bool HasState => _stage != LynnaShopEventStage.Inactive;
    public bool RequiresRoomEventUpdate => false;
    // shopkeeperState1 and its stopLink scripts own the native mask, not a
    // special Link cutscene or the legacy room-event freeze.
    public bool BlocksGameplay => !_theftInProgress && (_stage switch
    {
        LynnaShopEventStage.Inactive or LynnaShopEventStage.Holding or
            LynnaShopEventStage.ChestSelection => false,
        LynnaShopEventStage.ItemText or LynnaShopEventStage.DropRejected or
            LynnaShopEventStage.Restock => _purchaseInput.LinkDisabled,
        _ => true
    });
    public bool FreezesNonInteractionObjects => _stage!=LynnaShopEventStage.ItemText && BlocksGameplay;
    public bool MenusDisabled => _stage!=LynnaShopEventStage.ItemText && BlocksGameplay;
    internal LynnaShopEventStage Stage => _stage;

    public bool TryInteractPlayer(Player player)
    {
        if (!MatchesCurrentRoom())
            return false;
        if (TryInteractShopChest(player))
            return true;
        if (_stage == LynnaShopEventStage.Holding)
        {
            if (_item is null)
                throw new InvalidOperationException("Lynna shop lost its held item.");
            if (CanReturnHeldItem(player, _item))
                ReturnHeldItem();
            // the face button belongs to wLinkGrabState while carrying stock;
            // consume it even away from the shelf so Link cannot use an item.
            return true;
        }
        if (_stage != LynnaShopEventStage.Inactive)
            return true;

        ShopItem? candidate = null;
        foreach (ShopItem item in _context.Entities.Entities<ShopItem>())
        {
            if (!item.CanPickup(
                player, _database.ItemCollisionRadius,
                _database.LinkCollisionRadius,
                _database.GrabNegativePointOffset,
                _database.GrabPositivePointOffset))
            {
                continue;
            }
            if (candidate is null || item.Order < candidate.Order)
                candidate = item;
        }
        if (candidate is null)
            return false;

        _item = candidate;
        candidate.Pickup(player);
        _stage = LynnaShopEventStage.Holding;
        return true;
    }

    public bool TryInteractNpc(NpcCharacter npc)
    {
        if (!MatchesCurrentRoom() || npc.Record.Id != InteractionId.Shopkeeper ||
            npc.Record.SubId != _database.ShopkeeperSubId ||
            _stage is not (LynnaShopEventStage.Inactive or LynnaShopEventStage.Holding or LynnaShopEventStage.ChestSelection))
        {
            return false;
        }

        _shopkeeper = npc;
        npc.SetScriptButtonSensitive(false);
        FaceShopkeeperTowardPlayer();
        if (_chestGame)
        {
            BeginChestConversation();
            return true;
        }
        if (_stage == LynnaShopEventStage.Holding)
        {
            if (_item is null)
                throw new InvalidOperationException("Lynna shop lost its held product.");
            // state2 selects the same purchase script for every keeper
            // outside the chest game; only its capacity predicate differs.
            _stage = LynnaShopEventStage.CounterPress;
        }
        else
        {
            ShowText(HasAvailableStock() ? _database.Advance ? 0x0e20 : 0x0e00 : 0x0e26);
            _stage = LynnaShopEventStage.ShopkeeperText;
        }
        return true;
    }

    public void UpdateFrame() { }

    internal void AdvanceKeeperSlot(LynnaShopkeeperRoomEntity slot)
    {
        if (!MatchesCurrentRoom()) return;
        if (_context.DialogueOpen)
        {
            UpdateChestPrizeVisual();
            if (_context.Dialogue.AllowsNativeScriptCommands) AdvanceCheckout();
            return;
        }
        if (_advanceTheft is { } theft) { theft.Advance(); return; }
        UpdateChestPrizeVisual();
        if (UpdateHiddenShop())
            return;
        switch (_stage)
        {
            case LynnaShopEventStage.Holding:
                if (_item is null)
                    throw new InvalidOperationException("Lynna shop lost its held product.");
                if (_database.Hidden ? _context.Player.Position.Y < _database.TheftLinkY
                    : _context.Player.Position.Y > _database.TheftLinkY)
                    BeginTheftPrevention();
                break;

            case LynnaShopEventStage.ShopkeeperText:
                if (DialogueClosed())
                    FinishShopkeeperTalk();
                break;

            // The interaction pass follows Link's A-button probe. State 1 turns
            // and locks Link, state 2 loads the script, then the product table yields.
            case LynnaShopEventStage.CounterPress:
                _purchaseInput.SetDisabledObjects(ShopFreeze);
                _stage = LynnaShopEventStage.LoadOffer;
                break;
            case LynnaShopEventStage.LoadOffer:
                _cannotBuy = ShopRules.PreparePurchase(ShopMemory, _context.Inventory, _item!.Record, _database.ShopkeeperSubId);
                _stage = LynnaShopEventStage.SelectOffer;
                break;
            case LynnaShopEventStage.SelectOffer:
                _stage = LynnaShopEventStage.ShowOffer;
                break;
            case LynnaShopEventStage.ShowOffer:
                if (_item!.Record.SubId is 0x00 or 0x14 && !_context.Inventory.HasTreasure(TreasureId.RingBox))
                {
                    ShowText(0x0e0b);
                    _stage = LynnaShopEventStage.PurchaseRejected;
                }
                else
                {
                    ShowChoice(_item.Record.PromptTextId, _item.Record.Price, DialogueBox.NonExitableFlag);
                    _stage = LynnaShopEventStage.PurchasePrompt;
                }
                break;
            case LynnaShopEventStage.PurchasePrompt:
            case LynnaShopEventStage.CheckPrice:
            case LynnaShopEventStage.CheckCapacity:
                AdvanceCheckout();
                break;
            case LynnaShopEventStage.ConfirmSale:
                // Once the retained option has closed, disablemenu drops Link's
                // grab. retscript yields before the caller's scriptend.
                BeginSale();
                _stage = LynnaShopEventStage.FinishSaleScript;
                break;
            case LynnaShopEventStage.FinishSaleScript:
                // shopkeeperState4 selects state 3 after $47's turn this pass.
                _purchaseInput.SetDisabledObjects(ShopFreeze);
                _stage = LynnaShopEventStage.GrantPurchase;
                break;
            case LynnaShopEventStage.NotEnoughRupees:
                // shopkeeperCancelPurchase writes var3a, then enableallobjects yields.
                _stage = LynnaShopEventStage.UnlockRejected;
                break;
            case LynnaShopEventStage.UnlockRejected:
                _purchaseInput.SetDisabledObjects(0);
                _stage = LynnaShopEventStage.DropRejected;
                break;
            case LynnaShopEventStage.DropRejected:
            case LynnaShopEventStage.PurchaseRejected:
                _purchaseInput.SetDisabledObjects(0);
                _item!.BeginPurchase(_context.Player);
                _stage = LynnaShopEventStage.Restock;
                break;

            case LynnaShopEventStage.TheftDown:
                if (MoveShopkeeper(Vector2.Down, 2))
                    BeginTheftMove(LynnaShopEventStage.TheftLeft, Vector2I.Left, 12);
                break;

            case LynnaShopEventStage.TheftLeft:
                if (MoveShopkeeper(Vector2.Left, 2))
                {
                    ShowText(0x0e07);
                    _stage = LynnaShopEventStage.TheftText;
                }
                break;

            case LynnaShopEventStage.TheftText:
                if (DialogueClosed())
                    BeginTheftMove(LynnaShopEventStage.TheftRight, Vector2I.Right, 12);
                break;

            case LynnaShopEventStage.TheftRight:
                if (MoveShopkeeper(Vector2.Right, 2))
                    BeginTheftMove(LynnaShopEventStage.TheftUp, Vector2I.Up, 4);
                break;

            case LynnaShopEventStage.TheftUp:
                if (MoveShopkeeper(Vector2.Up, 2))
                    FinishTheftPrevention();
                break;
        }
    }

    public void Cancel()
    {
        _purchaseInput.Cancel();
        _theftInput.Cancel();
        _theftInProgress = false;
        _advanceTheft?.Cancel();_advanceTheft=null;
        if (_item?.Purchasing == true)
        {
            if (GodotObject.IsInstanceValid(_item))
                _item.FinishPurchase(_context.Player);
            _context.Player.CancelGetItemState();
        }
        if (_item?.Held == true)
        {
            // Room teardown can retire the stock node before the event.
            // Release Link's pose without touching a retired presentation.
            if (GodotObject.IsInstanceValid(_item))
                _item.ReturnToShelf(_context.Player);
            else
                _context.Player.EndCarriedObjectPose();
        }
        if (_shopkeeper is not null && GodotObject.IsInstanceValid(_shopkeeper))
        {
            _shopkeeper.SetCollisionRadii(
                _database.ShopkeeperRadiusY, _database.ShopkeeperRadiusX);
            _shopkeeper.SetScriptAnimation(_database.Animation(InteractionId.Shopkeeper, _database.IdleAnimation));
            _shopkeeper.SetScriptButtonSensitive(true);
        }
        _context.Player.EndCutsceneControl(this);
        _item = null;
        _shopkeeper = null;
        _stage = LynnaShopEventStage.Inactive;
        _counter = 0;
        _cannotBuy = false;
        CancelChestGame();
        _completesHeartContainer = false;
        _context.Player.EndCutsceneControl(this);
    }

    private const byte ShopFreeze = 0x81;

    internal void AdvanceStockSlot(LynnaShopItemRoomEntity slot)
    {
        if (!ReferenceEquals(slot.Node, _item)) return;
        // $47 states 3/4/5 run on their own admitted visit, before or
        // after the keeper according to the actual physical allocation.
        switch (_stage)
        {
            case LynnaShopEventStage.GrantPurchase:
                GrantPurchase();
                break;
            case LynnaShopEventStage.Restock:
                ReturnHeldItem();
                break;
            case LynnaShopEventStage.ItemText:
                if (DialogueClosed()) FinishPurchase();
                break;
        }
    }

    private void AdvanceCheckout()
    {
        switch (_stage)
        {
            case LynnaShopEventStage.PurchasePrompt:
                if (TakeChoice() != 0)
                {
                    _context.Dialogue.ResumeNativeText();
                    _stage = LynnaShopEventStage.PurchaseRejected;
                }
                else _stage = LynnaShopEventStage.CheckPrice;
                break;
            case LynnaShopEventStage.CheckPrice:
                if (ShopMemory.ReadField("wShopHaveEnoughRupees") != 0)
                {
                    ShowText(0x0e06);
                    _stage = LynnaShopEventStage.NotEnoughRupees;
                }
                else _stage = LynnaShopEventStage.CheckCapacity;
                break;
            case LynnaShopEventStage.CheckCapacity:
                if (_cannotBuy)
                {
                    const byte alreadyOwned = 2;
                    ShopMemory.SetField("wcbad", alreadyOwned);
                    ShowText(0x0e05);
                    _stage = LynnaShopEventStage.PurchaseRejected;
                }
                else
                {
                    _context.Dialogue.ResumeNativeText();
                    _stage = LynnaShopEventStage.ConfirmSale;
                }
                break;
        }
    }

    private void BeginSale()
    {
        if (_item is null)
            throw new InvalidOperationException("Lynna shop purchase has no product.");
        _purchaseInput.SetMenuEnabled(_context.Player, false);
        _item.BeginPurchase(_context.Player);
    }

    private void GrantPurchase()
    {
        ItemRecord item = _item!.Record;
        _completesHeartContainer = item.TreasureId == TreasureId.HeartPiece && _context.Inventory.HeartPieces == 3;
        _context.Inventory.AddRupees(-item.Price);
        TreasureObjectRecord treasure = new TreasureObjectRecord(
            $"SHOP_ITEM_{item.SubId:x2}",
            item.TreasureId,
            item.SubId,
            item.Parameter,
            item.ItemTextId,
            0,
            _database.Text(item.ItemTextId));
        if (item.TreasureId == TreasureId.None)
            GiveRandomRing(item.Parameter);
        else
            _context.Inventory.GiveTreasure(treasure);
        if (_database.Hidden || _database.Advance)
            MarkHiddenPurchase(item.SubId);
        if (item.SubId == 0x13)
            SetBoughtItems1Mask(_database.NormalGashaBoughtMask);

        int sound = _context.Treasures.GetBehaviour(item.TreasureId == TreasureId.None ? TreasureId.Ring : item.TreasureId).Sound;
        if (sound != SoundId.MusNone)
            _context.Sound.PlaySound(sound);
        _context.ShowDialogue(treasure.Message, _database.TextboxPosition, sourceTextId: item.ItemTextId);
        _stage = LynnaShopEventStage.ItemText;
        _context.Player.RequestGetItemState(0x01);
    }

    private void SetBoughtItems1Mask(int mask)
    {
        OracleSaveData save = _context.Rooms.SaveData;
        byte previous = save.ReadWramByte(_database.BoughtItems1Address);
        if (save.WriteWramByte(
            _database.BoughtItems1Address, (byte)(previous | mask)))
        {
            save.CommitInventoryChange();
        }
    }

    private void FinishPurchase()
    {
        // shopItemState5 clears both masks before deleting the bought item.
        _purchaseInput.SetDisabledObjects(0);_purchaseInput.SetMenuDisabled(0);
        if (_item is { } item)
        {
            item.FinishPurchase(_context.Player);
            // The stock reports EndsInteractionPass to the physical walker,
            // which retires the removed slot before the next update.
        }
        _item = null;
        FinishShopkeeperTalk();
    }

    private void ReturnHeldItem()
    {
        _item?.ReturnToShelf(_context.Player);
        _item = null;
        FinishShopkeeperTalk();
    }

    private void FinishShopkeeperTalk()
    {
        if (_shopkeeper is not null)
        {
            _shopkeeper.SetCollisionRadii(
                _database.ShopkeeperRadiusY, _database.ShopkeeperRadiusX);
            _shopkeeper.SetScriptAnimation(_database.Animation(InteractionId.Shopkeeper, _database.IdleAnimation));
            _shopkeeper.SetScriptButtonSensitive(true);
        }
        _shopkeeper = null;
        _stage = LynnaShopEventStage.Inactive;
        _cannotBuy = false;
    }

    private bool CanReturnHeldItem(Player player, ShopItem item) =>
        player.FacingVector == Vector2I.Up &&
        player.Position.Y < _database.SelectionLinkYLimit &&
        player.Position.X > item.ShelfPosition.X - _database.SelectionXRadius &&
        player.Position.X < item.ShelfPosition.X + _database.SelectionXRadius;

    private bool HasAvailableStock()
    {
        foreach (ShopItem item in _context.Entities.Entities<ShopItem>())
            if (item.Initialized && !item.Removed)
                return true;
        return false;
    }

    private void BeginTheftPrevention()
    {
        _shopkeeper = _context.RequireNpc(
            _database.Group, _database.Room, InteractionId.Shopkeeper, _database.ShopkeeperSubId, "Lynna shopkeeper");
        _shopkeeper.SetScriptButtonSensitive(false);
        _shopkeeper.SetCollisionRadii(
            _database.ShopkeeperRadiusY, _database.ShopkeeperRadiusY);
        _context.Player.SetScriptedCoordinateHigh(
            horizontal: false, coordinate: _database.TheftLinkY);
        _theftInProgress = true;
        _theftInput.SetDisabledObjects(0x81);
        if (_database.Advance)
        {
            _stage=LynnaShopEventStage.TheftDown;
            _advanceTheft=new(_context,_shopkeeper,_advanceTheftCommands,
                () => _theftInput.SetDisabledObjects(0),
                () => { _advanceTheft=null;FinishTheftPrevention(); });
            return;
        }
        if (_database.Hidden)
        {
            BeginHiddenTheft();
            return;
        }
        _context.Sound.PlaySound(SoundId.SndClink);
        BeginTheftMove(LynnaShopEventStage.TheftDown, Vector2I.Down, 4);
    }

    private void BeginTheftMove(
        LynnaShopEventStage stage,
        Vector2I direction,
        int counter)
    {
        _stage = stage;
        _counter = counter;
        _shopkeeper!.SetScriptAnimation(
            _database.Animation(InteractionId.Shopkeeper, AnimationForDirection(direction)));
    }

    private bool MoveShopkeeper(Vector2 direction, int pixels)
    {
        if (_shopkeeper is null)
            throw new InvalidOperationException("Lynna theft script has no shopkeeper.");
        _shopkeeper.SetStatePosition(
            _shopkeeper.Position + direction * pixels);
        _counter--;
        return _counter == 0;
    }

    private void FinishTheftPrevention()
    {
        _shopkeeper!.SetCollisionRadii(
            _database.ShopkeeperRadiusY, _database.ShopkeeperRadiusX);
        _shopkeeper.SetScriptAnimation(_database.Animation(InteractionId.Shopkeeper, _database.IdleAnimation));
        _shopkeeper.SetScriptButtonSensitive(true);
        _shopkeeper = null;
        if (!_database.Advance) _theftInput.SetDisabledObjects(0);
        _theftInProgress = false;
        _stage = LynnaShopEventStage.Holding;
    }

    private void FaceShopkeeperTowardPlayer()
    {
        if (_shopkeeper is null)
            return;
        Vector2 delta = _context.Player.Position - _shopkeeper.Position;
        Vector2I direction = Mathf.Abs(delta.X) > Mathf.Abs(delta.Y)
            ? (delta.X >= 0 ? Vector2I.Right : Vector2I.Left)
            : (delta.Y >= 0 ? Vector2I.Down : Vector2I.Up);
        _shopkeeper.SetScriptAnimation(
            _database.Animation(InteractionId.Shopkeeper, AnimationForDirection(direction)));
    }

    private static int AnimationForDirection(Vector2I direction) =>
        direction == Vector2I.Up ? 0
        : direction == Vector2I.Right ? 1
        : direction == Vector2I.Down ? 2
        : 3;

    private bool MatchesCurrentRoom() =>
        _context.Rooms.ActiveGroup == _database.Group &&
        _context.Rooms.CurrentRoom.Id == _database.Room;

    private bool DialogueClosed() => !_context.DialogueOpen;

    private int TakeChoice() =>
        EventResources.RequireDialogueChoice("Lynna shop prompt closed without a text-option result.");

    private void ShowText(int textId) =>
        _context.ShowDialogue(_database.Text(textId), _database.TextboxPosition, sourceTextId: textId);

    private void ShowChoice(int textId, int price, int flags = 0) =>
        _context.ShowChoiceDialogue(
            _database.Text(textId).Replace(
                "\\num1", price.ToString(), StringComparison.Ordinal),
            textboxPosition: _database.TextboxPosition, textboxFlags: flags, sourceTextId: textId);
}

internal enum LynnaShopEventStage
{
    Inactive,
    Holding,
    ShopkeeperText,
    CounterPress, LoadOffer, SelectOffer, ShowOffer, PurchasePrompt,
    CheckPrice, CheckCapacity, ConfirmSale, FinishSaleScript, GrantPurchase,
    NotEnoughRupees, UnlockRejected, DropRejected, Restock,
    PurchaseRejected,
    ItemText,
    TheftDown,
    TheftLeft,
    TheftText,
    TheftRight,
    TheftUp,
    HiddenMove, HiddenTheftText, ChestPrompt, ChestDeclined, ChestPrepareRight,
    ChestPrepareLeft, ChestInstructions, ChestSelection, ChestTalk, ChestWrong,
    ChestCorrect, ChestPrize, ChestRingText
}
