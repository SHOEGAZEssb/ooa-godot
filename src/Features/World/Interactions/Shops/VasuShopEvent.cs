
namespace Oracles;

/// <summary>
/// Coordinates Vasu Jewelers scripts, rewards, ring menus and secrets. Serial exchange supports the
/// no-cable timeout only.
/// </summary>
internal sealed class VasuShopEvent(RoomSession rooms, RoomEntityManager entities,
    InventoryState inventory, Player player, DialogueBox dialogue,
    Action<int, string, int, bool, int> showText) : IRoomEvent, INpcInteractionScripts
{
    private string AssetRoot => rooms.AssetRoot;
    private readonly NativeScriptInputControl _input = new(entities.RuntimeState);
    private readonly VasuShopDatabase _database = VasuShopDatabase.For(rooms.AssetRoot);
    private NpcCharacter? _npc, _pendingVasu;
    private GroundTreasurePickup? _reward;
    private EventStage _stage;
    private int _counter;
    private int _pendingRing = -1;
    private RingMenuController? _ringMenu;
    private Func<Action<bool>, bool>? _openRingSecretMenu;
    private Action? _cancelRingSecretMenu;
    private (string First, string Second) _ringSecret;
    private bool _ringSecretValid;

    public IReadOnlyList<NpcInteractionHandler> Handlers =>
    [
        NpcInteractionHandler.ForNpc("vasu.s", (target, _) => TryInteractNpc(target.Npc)),
        NpcInteractionHandler.ForEntityScripts(dialogue)
    ];
    // The active physical actor owns its script dispatch, before later interaction slots.
    public bool RequiresRoomEventUpdate => false;
    void INpcInteractionScripts.Update(double delta) { }
    void IRoomEvent.UpdateFrame() { }

    internal void UpdateActor(NpcCharacter npc)
    {
        if (ReferenceEquals(_pendingVasu, npc))
        {
            _pendingVasu = null;
            // vasu.s state 4 runs checkabutton/disableinput after Link's visit.
            BeginVasu(npc);
            return;
        }
        if (!ReferenceEquals(_npc, npc)) return;
        // The tutorial's wait 1; setdisabledobjectsto11 precedes checktext.
        if (_reward is not null && _counter > 0 && --_counter == 0)
            _input.SetDisabledObjects(0x11);
        if (DialogueClosed()) UpdateScript();
    }

    public bool HasState => _pendingVasu is not null || _stage != EventStage.Inactive;
    public bool BlocksGameplay => _stage is not (EventStage.Inactive or EventStage.SnakeRetreat);
    internal EventStage Stage => _stage;
    internal int Counter => _counter;
    internal VasuShopDatabase Database => _database;
    internal OracleRuntimeState RuntimeState => entities.RuntimeState;

    internal void BindRingMenu(RingMenuController menu) => _ringMenu = menu;

    internal void SetRingSecretMenuOpener(Func<Action<bool>, bool> opener) =>
        _openRingSecretMenu = opener ?? throw new ArgumentNullException(nameof(opener));
    internal void SetRingSecretMenuCancellation(Action cancel) =>
        _cancelRingSecretMenu = cancel ?? throw new ArgumentNullException(nameof(cancel));

    public bool TryInteractNpc(NpcCharacter npc)
    {
        if (HasState || rooms.ActiveGroup != _database.Group ||
            rooms.CurrentRoom.Id != _database.Room)
        {
            return false;
        }

        if (npc.Record is { Id: InteractionId.Vasu, SubId: 0x00 })
            _pendingVasu = npc;
        else if (npc.Record is { Id: InteractionId.Vasu, SubId: 0x01 })
            BeginBlueSnake(npc);
        else if (npc.Record is { Id: InteractionId.Vasu, SubId: 0x06 })
            BeginRedSnake(npc);
        else if (npc.Record is { Id: InteractionId.RingHelpBook, SubId: 0x00 })
            BeginBasicsBook(npc);
        else if (npc.Record is { Id: InteractionId.RingHelpBook, SubId: 0x01 })
            BeginSecretsBook(npc);
        else
            return false;
        return true;
    }

    private void UpdateScript()
    {
        switch (_stage)
        {
            case EventStage.VasuFirstExplanation:
                if (DialogueClosed())
                    ContinueVasuExplanation(TakeChoice());
                break;
            case EventStage.VasuRingBoxOffer:
                if (DialogueClosed())
                {
                    GiveTreasure("TREASURE_OBJECT_RING_BOX_00");
                    _stage = EventStage.VasuRingBoxReward;
                }
                break;
            case EventStage.VasuRingBoxReward:
                if (_reward is { Finished: true })
                {
                    RemoveReward();
                    ShowText(0x303f);
                    _stage = EventStage.VasuFriendshipOffer;
                }
                break;
            case EventStage.VasuFriendshipOffer:
                if (DialogueClosed())
                {
                    GiveRing(_database.RingFriendship);
                    _stage = EventStage.VasuFriendshipReward;
                }
                break;
            case EventStage.VasuFriendshipReward:
                if (_reward is { Finished: true })
                {
                    RemoveReward();
                    ShowText(0x3033);
                    _stage = EventStage.VasuAppraisalHandoff;
                }
                break;
            case EventStage.VasuAppraisalHandoff:
                if (DialogueClosed())
                {
                    OpenRingMenu(
                        RingMenuMode.Appraisal,
                        EventStage.VasuFirstAppraisalMenu,
                        EventStage.VasuFirstAppraisalWait);
                }
                break;
            case EventStage.VasuFirstAppraisalMenu:
            case EventStage.VasuFirstListMenu:
            case EventStage.VasuNormalMenuActive:
                // GameRoot services the owning ring menu before room events;
                // these states are retained for validation and cancellation.
                break;
            case EventStage.VasuFirstAppraisalWait:
                if (--_counter <= 0)
                {
                    ShowText(0x3013);
                    _stage = EventStage.VasuFirstListIntroduction;
                }
                break;
            case EventStage.VasuFirstListIntroduction:
                if (DialogueClosed())
                {
                    OpenRingMenu(
                        RingMenuMode.List,
                        EventStage.VasuFirstListMenu,
                        EventStage.VasuFirstListWait);
                }
                break;
            case EventStage.VasuFirstListWait:
                if (--_counter <= 0)
                {
                    ShowText(0x3008);
                    _stage = EventStage.VasuFirstFinalText;
                }
                break;
            case EventStage.VasuFirstFinalText:
                if (DialogueClosed())
                {
                    MarkRingBoxIntroductionComplete();
                    Finish();
                }
                break;
            case EventStage.VasuLinkedGreeting:
                if (DialogueClosed())
                {
                    if (inventory.HasTreasure(TreasureId.RingBox))
                        CompleteLinkedIntroduction();
                    else
                    {
                        ShowText(0x303b);
                        _stage = EventStage.VasuLinkedRingBoxOffer;
                    }
                }
                break;
            case EventStage.VasuLinkedRingBoxOffer:
                if (DialogueClosed())
                {
                    GiveTreasure("TREASURE_OBJECT_RING_BOX_00");
                    _stage = EventStage.VasuLinkedRingBoxReward;
                }
                break;
            case EventStage.VasuLinkedRingBoxReward:
                if (_reward is { Finished: true })
                {
                    RemoveReward();
                    CompleteLinkedIntroduction();
                }
                break;
            case EventStage.VasuNormalMenu:
                if (DialogueClosed())
                    ResolveVasuNormalChoice(TakeChoice());
                break;
            case EventStage.VasuNormalMenuWait:
                if (--_counter <= 0)
                    FinishNormalRingMenu();
                break;
            case EventStage.VasuFinalText:
                if (DialogueClosed())
                    Finish();
                break;
            case EventStage.VasuHundredthText:
                if (DialogueClosed())
                {
                    rooms.SaveData.SetGlobalFlag(
                        _database.GlobalAppraisedHundredth, value: false);
                    GiveRing(_database.RingHundredth);
                    _stage = EventStage.VasuSpecialReward;
                }
                break;
            case EventStage.VasuSpecialText:
                if (DialogueClosed())
                {
                    GiveRing(_pendingRing);
                    _stage = EventStage.VasuSpecialReward;
                }
                break;
            case EventStage.VasuSpecialReward:
                if (_reward is { Finished: true })
                {
                    RemoveReward();
                    Finish();
                }
                break;
            case EventStage.RedInitial:
                if (DialogueClosed())
                {
                    if (TakeChoice() == 0)
                    {
                        _counter = _database.RedSnakeWait;
                        _stage = EventStage.RedDelay;
                    }
                    else
                        BeginSnakeRetreat();
                }
                break;
            case EventStage.RedDelay:
                if (--_counter <= 0)
                {
                    ShowChoice(0x300a);
                    _stage = EventStage.RedTopic;
                }
                break;
            case EventStage.RedTopic:
                if (DialogueClosed())
                {
                    ShowChoice(TakeChoice() == 1 ? 0x300c : 0x300b);
                    _stage = EventStage.RedMore;
                }
                break;
            case EventStage.RedMore:
                if (DialogueClosed())
                {
                    if (TakeChoice() == 0)
                    {
                        _counter = _database.RedSnakeWait;
                        _stage = EventStage.RedDelay;
                    }
                    else
                        BeginSnakeRetreat();
                }
                break;
            case EventStage.RedLinkedMenu:
                if (DialogueClosed())
                {
                    int choice = TakeChoice();
                    if (choice == 2)
                    {
                        ShowText(0x3010);
                        _stage = EventStage.SnakeFinalText;
                    }
                    else
                    {
                        if (choice == 0) OpenRingSecretMenu();
                        else GenerateRingSecret();
                    }
                }
                break;
            case EventStage.RedSecretInputMenu:
                break;
            case EventStage.RedSecretInputWait:
                if (--_counter <= 0)
                {
                    ShowText(_ringSecretValid ? 0x3027 : 0x301e);
                    _stage = EventStage.SnakeFinalText;
                }
                break;
            case EventStage.RedSecretListen:
                if (DialogueClosed())
                {
                    if (TakeChoice() == 0) ShowRingSecret();
                    else
                    {
                        ShowText(0x3010);
                        _stage = EventStage.SnakeFinalText;
                    }
                }
                break;
            case EventStage.BlueInitial:
                if (DialogueClosed())
                {
                    if (TakeChoice() == 0)
                        BeginBlueFortune();
                    else
                    {
                        ShowText(0x302e);
                        _stage = EventStage.SnakeFinalText;
                    }
                }
                break;
            case EventStage.BlueLinkedMenu:
                if (DialogueClosed())
                {
                    switch (TakeChoice())
                    {
                        case 0:
                            BeginBlueFortune();
                            break;
                        case 1:
                            ShowChoice(0x3028);
                            _stage = EventStage.BlueLinkSetup;
                            break;
                        default:
                            ShowText(0x302e);
                            _stage = EventStage.SnakeFinalText;
                            break;
                    }
                }
                break;
            case EventStage.BlueFortuneSetup:
                if (DialogueClosed())
                {
                    _ = TakeChoice();
                    _counter = _database.BlueSnakeCableTimeout;
                    _stage = EventStage.BlueCableTimeout;
                }
                break;
            case EventStage.BlueLinkSetup:
                if (DialogueClosed())
                {
                    _ = TakeChoice();
                    DeferredMenu("blueSnake_linkOrFortune: Game Link transfer");
                    BeginSnakeRetreat();
                }
                break;
            case EventStage.BlueCableTimeout:
                if (--_counter <= 0)
                {
                    ShowText(0x300f);
                    _stage = EventStage.SnakeFinalText;
                }
                break;
            case EventStage.SnakeFinalText:
                if (DialogueClosed())
                    BeginSnakeRetreat();
                break;
            case EventStage.SnakeRetreat:
                if (_npc?.CurrentAnimationParameter != 0)
                    FinishSnakeRetreat();
                break;
            case EventStage.BookSecretsInitial:
                if (DialogueClosed())
                {
                    if (TakeChoice() == 0)
                    {
                        ShowText(0x301a);
                        _stage = EventStage.BookSecretsText;
                    }
                    else
                        Finish();
                }
                break;
            case EventStage.BookSecretsText:
                if (DialogueClosed())
                    Finish();
                break;
            case EventStage.BookBasicsInitial:
                if (DialogueClosed())
                {
                    if (TakeChoice() == 0)
                    {
                        ShowChoice(0x3025);
                        _stage = EventStage.BookBasicsTopic;
                    }
                    else
                        Finish();
                }
                break;
            case EventStage.BookBasicsTopic:
                if (DialogueClosed())
                    ResolveBookTopic(TakeChoice());
                break;
            case EventStage.BookBasicsFortune:
            case EventStage.BookBasicsLink:
                if (DialogueClosed())
                {
                    if (TakeChoice() == 0)
                    {
                        ShowChoice(0x3025);
                        _stage = EventStage.BookBasicsTopic;
                    }
                    else
                        Finish();
                }
                break;
        }
    }

    public void Cancel()
    {
        if (_stage == EventStage.RedSecretInputMenu)
            (_cancelRingSecretMenu ?? throw new InvalidOperationException(
                "Vasu's red snake has no secret-menu cancellation owner."))();
        if (_stage is EventStage.VasuFirstAppraisalMenu or EventStage.VasuFirstListMenu or
            EventStage.VasuNormalMenuActive)
            RingMenu.CancelOwner();
        RemoveReward();
        if (_npc is not null)
        {
            if (_npc.Record.Id == InteractionId.Vasu && _npc.Record.SubId != 0)
                _npc.SetScriptAnimation(_database.Animation(InteractionId.Vasu, _npc.Record.SubId));
            _npc.SetScriptButtonSensitive(true);
        }
        _npc = _pendingVasu = null;
        _stage = EventStage.Inactive;
        _counter = 0;
        _pendingRing = -1;
        _ringSecret = default;
        _ringSecretValid = false;
        _input.Cancel();
    }

    private void BeginVasu(NpcCharacter npc)
    {
        Start(npc);
        OracleSaveData save = rooms.SaveData;
        if (!save.HasGlobalFlag(_database.GlobalObtainedRingBox))
        {
            bool linkedFirst = save.IsLinkedGame &&
                (save.ReadWramByte(_database.ObtainedRingBoxAddress) &
                    _database.LinkedFirstMask) == 0;
            if (linkedFirst)
            {
                ShowText(0x303e);
                _stage = EventStage.VasuLinkedGreeting;
            }
            else
            {
                ShowChoice(0x3000);
                _stage = EventStage.VasuFirstExplanation;
            }
            return;
        }

        if (TryStartSpecialRing())
            return;
        ShowChoice(0x3003);
        _stage = EventStage.VasuNormalMenu;
    }

    private void BeginRedSnake(NpcCharacter npc)
    {
        StartSnake(npc);
        if (UseLinkedSnakeScript())
        {
            ShowChoice(0x3018);
            _stage = EventStage.RedLinkedMenu;
        }
        else
        {
            ShowChoice(0x3009);
            _stage = EventStage.RedInitial;
        }
    }

    private void OpenRingSecretMenu()
    {
        Func<Action<bool>, bool> opener = _openRingSecretMenu ??
            throw new InvalidOperationException("scriptHelper.s:redSnake_openSecretInputMenu has no MENU_SECRET owner.");
        _stage = EventStage.RedSecretInputMenu;
        if (!opener(valid =>
            {
                if (_stage != EventStage.RedSecretInputMenu) return;
                _ringSecretValid = valid;
                _counter = 1;
                _stage = EventStage.RedSecretInputWait;
            }))
            throw new InvalidOperationException("scriptHelper.s:redSnake_openSecretInputMenu could not acquire MENU_SECRET.");
    }

    private void GenerateRingSecret()
    {
        OracleSaveData save = rooms.SaveData;
        save.MarkRingSecretGenerated();
        _ringSecret = LinkedGameNpcDatabase.For(AssetRoot).GenerateRingSecretText(save);
        ShowRingSecret();
    }

    private void ShowRingSecret()
    {
        string message = _database.Text(0x301d)
            .Replace("\\secret1", _ringSecret.First, StringComparison.Ordinal)
            .Replace("\\secret2", _ringSecret.Second, StringComparison.Ordinal);
        showText(0x301d, message, _database.TextboxPosition, true, DialogueBox.NonExitableFlag);
        _stage = EventStage.RedSecretListen;
    }

    private void BeginBlueSnake(NpcCharacter npc)
    {
        StartSnake(npc);
        if (UseLinkedSnakeScript())
        {
            ShowChoice(0x3024);
            _stage = EventStage.BlueLinkedMenu;
        }
        else
        {
            ShowChoice(0x301f);
            _stage = EventStage.BlueInitial;
        }
    }

    private void BeginSecretsBook(NpcCharacter npc)
    {
        Start(npc);
        ShowChoice(0x3019);
        _stage = EventStage.BookSecretsInitial;
    }

    private void BeginBasicsBook(NpcCharacter npc)
    {
        Start(npc);
        ShowChoice(0x3020);
        _stage = EventStage.BookBasicsInitial;
    }

    private void Start(NpcCharacter npc)
    {
        _npc = npc;
        _npc.SetScriptButtonSensitive(false);
        _pendingRing = -1;
        if (npc.Record.Id == InteractionId.Vasu && npc.Record.SubId == 0)
            _input.SetEnabled(player, false);
    }

    private void StartSnake(NpcCharacter npc)
    {
        Start(npc);
        // vasu.s state1 writes $01 directly, without disableinput's item-parent side effects.
        _input.SetDisabledObjects(1);
        _input.SetMenuDisabled(1);
        npc.SetScriptAnimation(_database.Animation(InteractionId.Vasu, npc.Record.SubId + 1));
    }

    private void ContinueVasuExplanation(int choice)
    {
        if (choice != 0)
        {
            ShowChoice(0x303a);
            return;
        }
        if (inventory.HasTreasure(TreasureId.RingBox))
        {
            ShowText(0x303f);
            _stage = EventStage.VasuFriendshipOffer;
        }
        else
        {
            ShowText(0x303b);
            _stage = EventStage.VasuRingBoxOffer;
        }
    }

    private void CompleteLinkedIntroduction()
    {
        OracleSaveData save = rooms.SaveData;
        save.SetGlobalFlag(_database.GlobalObtainedRingBox);
        bool changed = save.WriteWramByte(
            _database.ObtainedRingBoxAddress,
            (byte)(save.ReadWramByte(_database.ObtainedRingBoxAddress) |
                _database.LinkedFirstMask));
        if (changed)
            save.CommitInventoryChange();
        Finish();
    }

    private bool TryStartSpecialRing()
    {
        OracleSaveData save = rooms.SaveData;
        (int Earned, int Got, int Ring, int Text)[] rewards =
        [
            (_database.GlobalEarnedSlayer, _database.GlobalGotSlayer,
                _database.RingSlayer, 0x3036),
            (_database.GlobalEarnedWealth, _database.GlobalGotWealth,
                _database.RingWealth, 0x3037),
            (_database.GlobalEarnedVictory, _database.GlobalGotVictory,
                _database.RingVictory, 0x3039)
        ];
        foreach ((int earned, int got, int ring, int text) in rewards)
        {
            if (!save.HasGlobalFlag(earned) || save.HasGlobalFlag(got))
                continue;
            // vasu_checkEarnedSpecialRing sets the received flag before the
            // script displays the congratulatory text.
            save.SetGlobalFlag(got);
            _pendingRing = ring;
            ShowText(text);
            _stage = EventStage.VasuSpecialText;
            return true;
        }
        return false;
    }

    private void ResolveVasuNormalChoice(int choice)
    {
        if (choice == 2)
        {
            ShowText(0x3008);
            _stage = EventStage.VasuFinalText;
            return;
        }
        if (choice == 0 && inventory.UnappraisedRingCount == 0)
        {
            ShowText(0x3014);
            _stage = EventStage.VasuFinalText;
            return;
        }
        if (choice == 1 && !HasAppraisedRings())
        {
            ShowText(0x3015);
            _stage = EventStage.VasuFinalText;
            return;
        }

        OpenRingMenu(
            choice == 0 ? RingMenuMode.Appraisal : RingMenuMode.List,
            EventStage.VasuNormalMenuActive,
            EventStage.VasuNormalMenuWait);
    }

    private bool HasAppraisedRings()
    {
        for (int ring = 0; ring < 0x40; ring++)
            if (inventory.HasAppraisedRing(ring))
                return true;
        return false;
    }

    private bool UseLinkedSnakeScript() =>
        inventory.HasTreasure(TreasureId.RingBox) &&
        (rooms.SaveData.HasGlobalFlag(_database.GlobalFinishedGame) ||
         rooms.SaveData.IsLinkedGame || rooms.SaveData.ReadField("wFileIsHeroGame") != 0);

    private void BeginBlueFortune()
    {
        _input.SetDisabledObjects(0x11);
        ShowChoice(0x300e);
        _stage = EventStage.BlueFortuneSetup;
    }

    private void ResolveBookTopic(int choice)
    {
        switch (choice)
        {
            case 0:
                ShowChoice(0x303d);
                _stage = EventStage.BookBasicsFortune;
                break;
            case 1:
                ShowChoice(0x3026);
                _stage = EventStage.BookBasicsLink;
                break;
            default:
                Finish();
                break;
        }
    }

    private void BeginSnakeRetreat()
    {
        if (_npc is null || _npc.Record.Id != InteractionId.Vasu || _npc.Record.SubId == 0)
            throw new InvalidOperationException("Only a Vasu snake can enter retreat state.");
        _npc.SetScriptAnimation(_database.Animation(InteractionId.Vasu, _npc.Record.SubId + 2));
        dialogue.ResumeNativeText();
        _input.SetDisabledObjects(0);
        _input.SetMenuDisabled(0);
        _stage = EventStage.SnakeRetreat;
    }

    private void FinishSnakeRetreat()
    {
        _npc!.SetScriptAnimation(_database.Animation(InteractionId.Vasu, _npc.Record.SubId));
        Finish();
    }

    private void GiveTreasure(string objectName)
    {
        TreasureObjectRecord treasure =
            entities.Treasures.GetObject(objectName);
        CreateReward(
            treasure,
            _database.RingBoxGrabMode,
            GroundTreasureInventoryWrite.TreasureObject);
    }

    private void GiveRing(int ring)
    {
        TreasureObjectRecord treasure =
            entities.Treasures.GetObject("TREASURE_OBJECT_RING_00");
        CreateReward(
            treasure,
            _database.RingGrabMode,
            GroundTreasureInventoryWrite.UnappraisedRing,
            ring);
    }

    private void CreateReward(
        TreasureObjectRecord treasure,
        int grabMode,
        GroundTreasureInventoryWrite inventoryWrite,
        int inventoryParameter = -1)
    {
        if (_reward is not null)
            throw new InvalidOperationException("Vasu already has an active reward.");
        Vector2 position = player.Position;
        var request = new GroundTreasureGrantRequest(
            _database.Group,
            _database.Room,
            0,
            Mathf.FloorToInt(position.Y),
            Mathf.FloorToInt(position.X),
            treasure.Name,
            $"scriptHelper.s:{(treasure.TreasureId == TreasureId.RingBox ? "vasu_giveRingBox" : "vasu_giveRingInVar3a")}")
        {
            SpawnMode = TreasureSpawnMode.Instant,
            GrabMode = grabMode,
            InventoryWrite = inventoryWrite,
            InventoryParameter = inventoryParameter,
            // The ring object's imported $09 flags set ROOMFLAG_ITEM at
            // grant; the Ring Box object's $02 flags deliberately do not.
            RoomFlagTiming = (treasure.NativeFlags & 8) != 0
                ? GroundTreasureRoomFlagTiming.OnActivation : GroundTreasureRoomFlagTiming.Never,
            TextboxPosition = _database.TextboxPosition,
            ExpectedTreasureId = treasure.TreasureId,
            ExpectedSubId = treasure.SubId,
            ExpectedObjectParameter = treasure.Parameter
        };
        // asm15 allocates INTERAC_TREASURE; it owns initialization, text, pose and retirement.
        if (!entities.InteractionSlotAvailable)
            throw new InvalidOperationException("Vasu has no interaction slot for the reward.");
        _reward = entities.SpawnGroundTreasure(request);
        _reward.QueueNativeGrant();
        if (_stage is EventStage.VasuRingBoxOffer or EventStage.VasuLinkedRingBoxOffer or EventStage.VasuFriendshipOffer)
            _counter = 1;
    }

    private void RemoveReward()
    {
        if (_reward is null)
            return;
        _reward.Finish(player);
        _reward = null;
    }

    private void Finish(bool restoreSensitivity = true)
    {
        dialogue.ResumeNativeText();
        RemoveReward();
        if (_npc?.Record is { Id: InteractionId.Vasu, SubId: 0 }) _input.SetEnabled(player, true);
        if (_npc is not null && restoreSensitivity)
            _npc.SetScriptButtonSensitive(true);
        _npc = null;
        _stage = EventStage.Inactive;
        _counter = 0;
        _pendingRing = -1;
    }

    // showtextnonexitablelowindex stops its text thread at $80, allowing
    // the native script to continue without first closing the window.
    private bool DialogueClosed() => !dialogue.IsOpen || dialogue.AllowsNativeScriptCommands;

    private int TakeChoice() =>
        dialogue.TryTakeChoiceResult(out int choice) ? choice :
            throw new InvalidOperationException($"Vasu Jewelers stage {_stage} closed without a text-option result.");

    private void ShowText(int textId) =>
        showText(textId, _database.Text(textId), _database.TextboxPosition, false, 0);

    private void ShowChoice(int textId) =>
        showText(textId, _database.Text(textId), _database.TextboxPosition, true,
            // blueSnake_linkOrFortune uses ordinary showText for these two.
            textId is 0x300e or 0x3028 ? 0 : DialogueBox.NonExitableFlag);

    private RingMenuController RingMenu => _ringMenu ?? throw new InvalidOperationException(
        "Vasu Jewelers has no ring-menu controller.");

    private void OpenRingMenu(RingMenuMode mode, EventStage activeStage, EventStage returnStage)
    {
        if (!RingMenu.Open(mode, () => _stage = returnStage))
            throw new InvalidOperationException(
                $"Vasu Jewelers could not open {mode}; another modal owns the menu lifecycle.");
        // vasu_openRingMenu writes $01; the calling script arms wait 10 before yielding.
        _input.SetDisabledObjects(1);
        _counter = _database.MenuCloseWait;
        _stage = activeStage;
    }

    private void FinishNormalRingMenu()
    {
        if (rooms.SaveData.HasGlobalFlag(
            _database.GlobalAppraisedHundredth))
        {
            ShowText(0x3038);
            _stage = EventStage.VasuHundredthText;
            return;
        }
        ShowText(0x3008);
        _stage = EventStage.VasuFinalText;
    }

    private void MarkRingBoxIntroductionComplete()
    {
        OracleSaveData save = rooms.SaveData;
        save.SetGlobalFlag(_database.GlobalObtainedRingBox);
        bool changed = save.WriteWramByte(
            _database.ObtainedRingBoxAddress,
            (byte)(save.ReadWramByte(_database.ObtainedRingBoxAddress) |
                _database.LinkedFirstMask));
        if (changed)
            save.CommitInventoryChange();
    }

    private static void DeferredMenu(string source) =>
        GD.PushWarning(
            $"Vasu Jewelers reached deferred source boundary '{source}'; " +
            "Game Link cable transfer is not implemented.");
}

internal enum EventStage
{
    Inactive,
    VasuFirstExplanation,
    VasuRingBoxOffer,
    VasuRingBoxReward,
    VasuFriendshipOffer,
    VasuFriendshipReward,
    VasuAppraisalHandoff,
    VasuFirstAppraisalMenu,
    VasuFirstAppraisalWait,
    VasuFirstListIntroduction,
    VasuFirstListMenu,
    VasuFirstListWait,
    VasuFirstFinalText,
    VasuLinkedGreeting,
    VasuLinkedRingBoxOffer,
    VasuLinkedRingBoxReward,
    VasuNormalMenu,
    VasuNormalMenuActive,
    VasuNormalMenuWait,
    VasuFinalText,
    VasuHundredthText,
    VasuSpecialText,
    VasuSpecialReward,
    RedInitial,
    RedDelay,
    RedTopic,
    RedMore,
    RedLinkedMenu,
    RedSecretInputMenu,
    RedSecretInputWait,
    RedSecretListen,
    BlueInitial,
    BlueLinkedMenu,
    BlueFortuneSetup,
    BlueLinkSetup,
    BlueCableTimeout,
    SnakeFinalText,
    SnakeRetreat,
    BookSecretsInitial,
    BookSecretsText,
    BookBasicsInitial,
    BookBasicsTopic,
    BookBasicsFortune,
    BookBasicsLink
}
