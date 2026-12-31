
namespace Oracles;

/// <summary>tingleScript's chart, Seed Satchel, and linked-game secret paths.</summary>
internal sealed class TingleEvent : IRoomEvent
{
    private readonly RoomEventContext _context;
    private RoomEventResources? _resources;
    private RoomEventResources EventResources => _resources ??= new(_context, this);
    private readonly TingleDatabase _database = new();
    private readonly TingleRecord _record;
    private TingleRoomEntity? _actor;
    private TimedSparkleRoomEntity? _upgradeGlow;
    private TingleEventStage _stage;
    private TingleAfterKooloo _afterKooloo;
    private int _counter;
    private int _choice;
    private bool _alreadyHasChart;
    private int _secretGeneration;
    private bool _secretPending;
    private bool _secretValid;

    internal Func<int, Action<bool>, bool>? OpenSecretMenu { get; set; }

    internal TingleEvent(RoomEventContext context)
    {
        _context = context;
        _record = _database.Record;
    }

    public bool HasState => _stage != TingleEventStage.Inactive;
    public bool BlocksGameplay => HasState;
    internal TingleEventStage Stage => _stage;
    internal TingleRoomEntity? Actor => _actor;
    internal int Counter => _counter;

    internal void OnRoomLoaded(int group, OracleRoomData room)
    {
        if (HasState)
            Cancel();
        _actor?.BindScript(null);
        _actor = null;
        if (group != _record.Group || room.Id != _record.Room)
            return;

        _actor = _context.Entities.Entities<TingleRoomEntity>().SingleOrDefault() ??
            throw new InvalidOperationException(
                "Room 0:79 did not instantiate INTERAC_TINGLE `$c8:$00.");
        _actor.BindScript(this);
    }

    internal bool TryInteractNpc(NpcCharacter npc)
    {
        if (HasState || _actor is null || !_actor.Grounded ||
            !ReferenceEquals(npc, _actor.Npc) ||
            _context.Rooms.ActiveGroup != _record.Group ||
            _context.Rooms.CurrentRoom.Id != _record.Room)
        {
            return false;
        }

        _actor.SetInteractionEnabled(false);
        _stage = TingleEventStage.ItemCheck;
        return true;
    }

    public bool RequiresRoomEventUpdate => false;
    void IRoomEvent.UpdateFrame() { }

    internal void UpdateActor(TingleRoomEntity actor)
    {
        if (!ReferenceEquals(actor, _actor) ||
            _context.DialogueOpen && !_context.Dialogue.AllowsNativeScriptCommands)
            return;

        switch (_stage)
        {
            case TingleEventStage.ItemCheck:
                // checkabutton proceeds to jumpifitemobtained, whose native
                // handler yields before either chart branch executes.
                _context.Player.ApplyNativeScriptProtection();
                _alreadyHasChart = _context.Inventory.HasTreasure(_record.IslandChartTreasure);
                _stage = TingleEventStage.ItemChecked;
                break;
            case TingleEventStage.ItemChecked:
                if (_alreadyHasChart)
                {
                    EventResources.ScriptInput.SetEnabled(_context.Player, false);
                    BeginOwnedChartConversation();
                }
                else
                {
                    bool met = _context.Rooms.SaveData.HasGlobalFlag(_record.MetFlag);
                    if (!met) _context.Rooms.SaveData.SetGlobalFlag(_record.MetFlag);
                    ShowChoice(met ? 0x1e01 : 0x1e00);
                    _stage = TingleEventStage.FriendPrompt;
                }
                break;
            case TingleEventStage.FriendPrompt:
                EventResources.ScriptInput.SetDisabledObjects(0x11);
                _stage = TingleEventStage.FriendChoiceTable;
                break; // setdisabledobjectsto11 itself yields.
            case TingleEventStage.FriendChoiceTable:
                _choice = TakeChoice();
                _stage = TingleEventStage.FriendChoice;
                break; // jumptable_memoryaddress ends this native visit.
            case TingleEventStage.FriendChoice:
                ResolveFriendChoice(_choice);
                break;
            case TingleEventStage.FriendAcceptedText:
                _stage = TingleEventStage.ChartOfferCheckText;
                break;
            case TingleEventStage.ChartOfferCheckText:
                GrantChart();
                break;
            case TingleEventStage.ChartReward:
                if (_counter == 0 || --_counter == 0)
                    _stage = TingleEventStage.ChartWait;
                break;
            case TingleEventStage.ChartWait: // wait 1 expires and checktext yields.
                _stage = TingleEventStage.ChartCheckText;
                break;
            case TingleEventStage.ChartCheckText:
                Show(0x1e04);
                _stage = TingleEventStage.PostChartText;
                break;
            case TingleEventStage.PostChartText:
                BeginKooloo(TingleAfterKooloo.PostChartWait);
                break;
            case TingleEventStage.EndText:
                _stage = TingleEventStage.EndCheckText;
                break; // checktext yields before callscript.
            case TingleEventStage.EndCheckText:
                BeginKooloo(TingleAfterKooloo.Finish);
                break;
            case TingleEventStage.KoolooSignal:
                // writeobjectbyte var3f yields independently of setanimation.
                _stage = TingleEventStage.KoolooSetAnimation;
                break;
            case TingleEventStage.KoolooSetAnimation:
                RequireActor().StartKooloo();
                _stage = TingleEventStage.KoolooShowText;
                break;
            case TingleEventStage.KoolooShowText:
                Show(0x1e05);
                _stage = TingleEventStage.KoolooText;
                break;
            case TingleEventStage.KoolooText:
                _stage = TingleEventStage.KoolooAnimation;
                break;
            case TingleEventStage.KoolooAnimation:
                if (_actor is { KoolooComplete: true })
                    _stage = TingleEventStage.KoolooReturn;
                break; // retscript yields before the caller resumes.
            case TingleEventStage.KoolooReturn:
                FinishKooloo();
                break;
            case TingleEventStage.PostChartWait:
                _counter--;
                if (_counter == 0)
                    BeginRickyDeparture();
                break;
            case TingleEventStage.RickyDepartureState:
                _context.Entities.RuntimeState.SpecialObjectSlotState = AnimalCompanionState.Scripted;
                Finish(enableInput: false);
                break;
            case TingleEventStage.SatchelPrompt:
                _choice = TakeChoice();
                _stage = TingleEventStage.SatchelChoice;
                break;
            case TingleEventStage.SatchelChoice:
                ResolveSatchelChoice(_choice);
                break;
            case TingleEventStage.UpgradeAcceptedText:
                _stage = TingleEventStage.UpgradeSetAnimation;
                break; // writeobjectbyte var3f.
            case TingleEventStage.UpgradeSetAnimation:
                RequireActor().StartKooloo();
                _stage = TingleEventStage.UpgradeShowText;
                break;
            case TingleEventStage.UpgradeShowText:
                Show(0x1e0c);
                _stage = TingleEventStage.UpgradeAnnouncement;
                break;
            case TingleEventStage.UpgradeAnnouncement:
                _stage = TingleEventStage.UpgradeAnimation;
                break;
            case TingleEventStage.UpgradeAnimation:
                if (_actor is { KoolooComplete: true })
                {
                    _upgradeGlow = (TimedSparkleRoomEntity?)_context.Entities.TryCreateInteraction(
                        new TimedSparkleSpawn(_context.Player.Position.Floor(),
                            _record.UpgradeGlowWait, _database.UpgradeGlowVisual));
                    _counter = _record.UpgradeGlowWait;
                    _stage = TingleEventStage.UpgradeGlowWait;
                }
                break;
            case TingleEventStage.UpgradeGlowWait:
                _counter--;
                if (_counter == 0)
                {
                    _upgradeGlow = null;
                    GrantSatchelUpgrade();
                }
                break;
            case TingleEventStage.UpgradeReward:
                if (_counter == 0 || --_counter == 0)
                    _stage = TingleEventStage.UpgradeCheckText;
                break;
            case TingleEventStage.UpgradeCheckText:
                _context.Inventory.RefillSeedSatchel();
                if (_context.Inventory.SeedSatchelLevel == 3)
                    ShowLevelThreeResponse();
                else
                    Finish();
                break;
            case TingleEventStage.PostgamePrompt:
                _choice = TakeChoice();
                _stage = TingleEventStage.PostgameChoice;
                break;
            case TingleEventStage.PostgameChoice:
                ResolvePostgameChoice(_choice);
                break;
            case TingleEventStage.SecretEntry:
                if (_secretPending) break;
                _counter = 30;
                _stage = TingleEventStage.SecretWait;
                break;
            case TingleEventStage.SecretWait:
                if (--_counter == 0)
                    ResolveSecretResult();
                break;
        }
    }

    public void Cancel()
    {
        _secretGeneration++;
        _secretPending = false;
        if (Godot.GodotObject.IsInstanceValid(_upgradeGlow))
            _upgradeGlow!.Cancel();
        _upgradeGlow = null;
        EventResources.ScriptInput.Cancel();
        _actor?.SetInteractionEnabled(true);
        _stage = TingleEventStage.Inactive;
        _counter = 0;
    }

    private void BeginOwnedChartConversation()
    {
        if (_actor is null)
            throw new InvalidOperationException("Tingle interaction lost its actor.");
        if (!_actor.HasEnoughSeedTypes)
        {
            ShowEndText(0x1e04);
            return;
        }

        int level = _context.Inventory.SeedSatchelLevel;
        if (level >= 3)
        {
            ShowLevelThreeResponse();
            return;
        }
        if (level == 2 &&
            _context.Rooms.SaveData.HasGlobalFlag(AgesGlobalFlag.FinishedGame))
        {
            ShowChoice(0x1e09);
            _stage = TingleEventStage.PostgamePrompt;
            return;
        }
        if (_context.Rooms.SaveData.HasGlobalFlag(_record.UpgradeFlag))
        {
            ShowEndText(0x1e08);
            return;
        }

        ShowChoice(0x1e06);
        _stage = TingleEventStage.SatchelPrompt;
    }

    private void ResolveFriendChoice(int choice)
    {
        if (choice != 0)
        {
            ShowEndText(0x1e03);
            return;
        }
        EventResources.ScriptInput.SetEnabled(_context.Player, false);
        Show(0x1e02);
        _stage = TingleEventStage.FriendAcceptedText;
    }

    private void GrantChart()
    {
        var reward = _context.Entities.TrySpawnScriptTreasure(_record.IslandChartTreasure, 0, _context.Player, "tingleScript:$de");
        _counter = reward is null ? 0 : CutsceneGiveItemCommand.SuccessDelay;
        _stage = TingleEventStage.ChartReward;
    }

    private void ResolveSatchelChoice(int choice)
    {
        if (choice != 0)
        {
            ShowEndText(0x1e03);
            return;
        }
        _context.Rooms.SaveData.SetGlobalFlag(_record.UpgradeFlag);
        Show(0x1e07);
        _stage = TingleEventStage.UpgradeAcceptedText;
    }

    private void GrantSatchelUpgrade()
    {
        var reward = _context.Entities.TrySpawnScriptTreasure(_record.SatchelTreasure, 4, _context.Player, "tingleScript:$de");
        _counter = reward is null ? 0 : CutsceneGiveItemCommand.SuccessDelay;
        _stage = TingleEventStage.UpgradeReward;
    }

    private void ResolvePostgameChoice(int choice)
    {
        if (choice != 0)
        {
            ShowEndText(0x1e0a);
            return;
        }

        _secretPending = true;
        _secretValid = false;
        int generation = _secretGeneration;
        if (OpenSecretMenu is null ||
            !OpenSecretMenu(_record.SecretIndex, valid =>
            {
                if (generation != _secretGeneration) return;
                _secretValid = valid;
                _secretPending = false;
            }))
            throw new InvalidOperationException(
                "scripts/ages/scripts.s:tingleScript could not acquire MENU_SECRET for TINGLE_SECRET $07.");
        _stage = TingleEventStage.SecretEntry;
    }

    private void ResolveSecretResult()
    {
        if (!_secretValid)
        {
            ShowEndText(0x1e0d);
            return;
        }
        Show(0x1e0e);
        _context.Rooms.SaveData.SetGlobalFlag(_record.BeganSecretFlag);
        _stage = TingleEventStage.UpgradeAcceptedText;
    }

    private void ShowLevelThreeResponse()
    {
        if (!_context.Rooms.SaveData.HasGlobalFlag(AgesGlobalFlag.FinishedGame))
        {
            ShowEndText(0x1e08);
            return;
        }
        string secret = new LinkedGameNpcDatabase(AgesGameContent.AssetRoot).GenerateSecret(
            _record.ReturnSecretIndex, _context.Rooms.SaveData);
        _context.Rooms.SaveData.SetGlobalFlag(_record.DoneSecretFlag);
        _context.ShowDialogue(_database.Text(0x1e0f).Replace(
            "\\secret1", secret, StringComparison.Ordinal));
        _stage = TingleEventStage.EndText;
    }

    private void BeginKooloo(TingleAfterKooloo after)
    {
        _afterKooloo = after;
        _stage = TingleEventStage.KoolooSignal; // callscript yields.
    }

    private void FinishKooloo()
    {
        if (_afterKooloo == TingleAfterKooloo.PostChartWait)
        {
            _counter = _record.PostChartWait;
            _stage = TingleEventStage.PostChartWait;
        }
        else
        {
            Finish();
        }
    }

    private void BeginRickyDeparture()
    {
        var memory=_context.Entities.RuntimeState;
        // tingleScript writes these bytes even if the physical companion slot is inactive.
        memory.SetWramByte(0xd103,2);
        // writememory continues; setdisabledobjectsto11 yields before the
        // script writes the companion's state. Do not touch the menu byte.
        EventResources.ScriptInput.SetDisabledObjects(0x11);
        _stage = TingleEventStage.RickyDepartureState;
    }

    private void ShowEndText(int textId)
    {
        Show(textId);
        _stage = TingleEventStage.EndText;
    }

    private void Show(int textId) =>
        _context.ShowDialogue(_database.Text(textId), sourceTextId: textId);

    private void ShowChoice(int textId) =>
        _context.ShowChoiceDialogue(_database.Text(textId),
            textboxFlags: textId is 0x1e00 or 0x1e01 or 0x1e06 ? DialogueBox.NonExitableFlag : 0,
            sourceTextId: textId);

    private int TakeChoice() =>
        EventResources.RequireDialogueChoice("Tingle prompt closed without a choice result.");

    private TingleRoomEntity RequireActor() =>
        _actor ?? throw new InvalidOperationException("Tingle interaction lost its actor.");

    private void Finish(bool enableInput = true)
    {
        if (enableInput) EventResources.ScriptInput.SetEnabled(_context.Player, true);
        else EventResources.ScriptInput.Relinquish();
        _actor?.SetInteractionEnabled(true);
        _secretGeneration++;
        _secretPending = false;
        _stage = TingleEventStage.Inactive;
        _counter = 0;
    }
}

internal enum TingleEventStage
{
    Inactive,
    ItemCheck,
    ItemChecked,
    FriendPrompt,
    FriendChoiceTable,
    FriendChoice,
    FriendAcceptedText,
    ChartOfferCheckText,
    ChartReward,
    ChartWait,
    ChartCheckText,
    PostChartText,
    EndText,
    EndCheckText,
    KoolooSignal,
    KoolooSetAnimation,
    KoolooShowText,
    KoolooText,
    KoolooAnimation,
    KoolooReturn,
    PostChartWait,
    RickyDepartureState,
    SatchelPrompt,
    SatchelChoice,
    UpgradeAcceptedText,
    UpgradeSetAnimation,
    UpgradeShowText,
    UpgradeAnnouncement,
    UpgradeAnimation,
    UpgradeGlowWait,
    UpgradeReward,
    UpgradeCheckText,
    PostgamePrompt,
    PostgameChoice,
    SecretEntry,
    SecretWait
}

internal enum TingleAfterKooloo
{
    Finish,
    PostChartWait
}
