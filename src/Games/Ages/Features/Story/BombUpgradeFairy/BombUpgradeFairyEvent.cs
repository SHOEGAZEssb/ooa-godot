
namespace Oracles;

/// <summary>interactionCode83 and scriptHelp.bombUpgradeFairyScript_body.</summary>
internal sealed class BombUpgradeFairyEvent : RoomCutsceneCommandHost, IRoomEntryEvent,
    IUpdatesDuringDialogueRoomEvent
{
    private CutsceneCommandRunner _runner;
    private readonly List<BombFairyActor> _effects = [];
    private NpcCharacter? _fairy;
    private BombFairyActor? _appearancePuff;
    private LightningRoomEntity? _lightning;
    private Vector2? _linkTarget;
    private int _fadeDirection, _fadeCounter, _fadeDelay, _fadeOffset;
    private bool _collapsed;
    private bool _actorVisited, _ordinaryEffectVisit;
    internal BombUpgradeFairyEvent(RoomEventContext context) { Context = context; _runner = new(this); }
    public override RoomEventContext Context { get; }
    internal BombUpgradeFairyDatabase Database { get; } = new();
    public bool HasState => State != 0 || _effects.Count != 0 || _lightning is { Finished: false };
    public bool BlocksGameplay => InputControlHeld;
    public bool MenusDisabled => BlocksGameplay;
    public bool AllScreenTransitionsDisabled => BlocksGameplay;
    internal int State { get; private set; }
    internal int ScriptIndex => _runner.Instruction;
    internal int ScriptCounter => _runner.Counter;
    internal bool Fading => _fadeDirection != 0;
    private byte Signal { get => Read(0xcfc0); set => Write(0xcfc0, value); }
    private byte Read(int address) => Context.Entities.RuntimeState.ReadWramByte(address);
    private void Write(int address, int value) => Context.Entities.RuntimeState.SetWramByte(address, unchecked((byte)value));
    public bool Matches(int group, OracleRoomData room) => group == Database.Group && room.Id == Database.Room;
    public void Start(OracleRoomData room)
    {
        Cancel();
        var slot = Context.Entities.EntityAdapters<BombUpgradeFairyRoomEntity>().Single();
        slot.Bind(this);
        _fairy = slot.Npc;
    }

    internal bool AdmissionAllowed =>
        !Context.Rooms.SaveData.HasGlobalFlag(Database.GlobalFlag) &&
        Context.Rooms.SaveData.HasRoomFlag(Database.Group, Database.Room, 1);

    internal void InitializeActor(BombUpgradeFairyRoomEntity slot)
    {
        if (!ReferenceEquals(_fairy, slot.Npc)) return;
        if (!AdmissionAllowed)
        {
            _fairy = null;
            slot.Delete();
            return;
        }
        _fairy.InitializeDeferredGraphics();
        slot.WriteByte(0x40, slot.ReadByte(0x40) | 0x80);
        _fairy.SetCollisionRadii(1, 0x12);
        Write(0xcba8, Database.Capacity(Context.Inventory.MaxBombs)); Write(0xcba9, 0);
        Signal = 0; Write(0xcfd0, 0);
        State = 1;
    }

    internal void RetireActor(BombUpgradeFairyRoomEntity slot)
    {
        if (ReferenceEquals(_fairy, slot.Npc)) Cancel();
    }

    internal void UpdateActorSlot(BombUpgradeFairyRoomEntity slot, RoomEntityFrame frame)
    {
        if (!ReferenceEquals(_fairy, slot.Npc)) return;
        _actorVisited = true;
        UpdateFade();
        _ordinaryEffectVisit = !Context.DialogueOpen && !Context.Player.IsUsingHarp;
        switch (State)
        {
            case 1:
                if (Signal == 1 && !Context.DialogueOpen && Database.Contains(Context.Player.Position) &&
                    Context.Player.BombFairyVulnerable)
                {
                    _appearancePuff = Spawn("puff", _fairy!.Position, alwaysUpdate: false);
                    // clearAllParentItems/dropLinkHeldItem: release the held child,
                    // preserving other existing bombs, which freeze under $80.
                    Context.Player.ClearNativeItemParents();
                    Context.Player.DropHeldItemsForScript();
                    Context.Player.Face(Vector2I.Up);
                    Signal = 0;
                    // bombUpgradeFairy.s state1 writes both physical $80
                    // masks, then requests normal Link's state08 handler.
                    SetDisabledObjects(0x80);
                    SetNativeMenuDisabled(0x80);
                    Context.Player.RequestNativeState08Control(this);
                    State = 2;
                }
                break;
            case 2:
                if ((_appearancePuff!.Parameter & 0x80) == 0) break;
                State = 3;
                _fairy!.Position = new Vector2(_fairy.Position.X, 0x28);
                Spawn("sparkle", _fairy.Position, alwaysUpdate: true);
                _fairy.SetFixedDrawPriority(ObjectDrawPriority.InFrontOfLinkZIndex); // objectSetVisible81
                _fairy.SetScriptVisible(true);
                _runner = new CutsceneCommandRunner(this, _fairy.NativeState);
                _runner.Start(Database.Commands);
                Spawn("silver", new Vector2(0x5a, 0x3c));
                BombFairyActor gold = Spawn("silver", new Vector2(0x76, 0x3c), variant: 1);
                gold.Actor.SetBasePalette(6); gold.Actor.SetScriptPaletteOverride(Database.GoldPalette);
                break;
            case 3:
                _fairy!.AdvanceAnimationUpdates(1);
                if (Context.DialogueOpen || Fading) break;
                _linkTarget = frame.LinkTarget ?? frame.Player.EnemyContactPosition;
                _runner.AdvanceFrame();
                if (!_runner.Active)
                {
                    ReleaseInputControl(); Signal = 1;
                    // State08 restores standing on the next Link dispatch
                    // after the source interaction clears both masks.
                    _collapsed = false;
                    Spawn("puff", _fairy.Position, alwaysUpdate: true);
                    _fairy = null; State = 0;
                    slot.Delete();
                }
                break;
        }
    }

    public void UpdateFrame()
    {
        if (!_actorVisited)
        {
            UpdateFade();
        }
        bool ordinary = _actorVisited ? _ordinaryEffectVisit :
            !Context.DialogueOpen && !Context.Player.IsUsingHarp;
        _actorVisited = false;
        // updateInteractions chooses text eligibility once, before its slot pass.
        // New state-0 objects still initialize if a textbox was already active.
        for (int i = 0; i < _effects.Count; i++)
        {
            BombFairyActor effect = _effects[i];
            if (ordinary || effect.AlwaysUpdate || effect.State == 0) UpdateEffect(effect);
            if (effect.Finished) _effects.RemoveAt(i--);
        }
    }
    public void UpdateDuringDialogueFrame() => UpdateFrame();
    private BombFairyActor Spawn(string kind, Vector2 position, bool alwaysUpdate = false, int delay = 0, int variant = 0)
    {
        NpcRecord record = Database.Visual(kind, position) with { Var03 = variant };
        NpcCharacter actor = Context.Entities.Spawn<NpcCharacter>(new CutsceneNpcSpawn(record,
            $"BombFairy_{kind}"));
        actor.SetAnimationRate(0); actor.SetScriptAnimation(record.DownAnimation);
        actor.SetGraphicsSourceOffset(Database.SourceOffset(kind));
        actor.SetSourceGrayscaleInverted(Database.SourceGrayscaleInverted(kind));
        actor.SetScriptVisible(false);
        actor.SetFixedDrawPriority(kind is "silver" or "bomb" ? ObjectDrawPriority.BehindLinkZIndex : ObjectDrawPriority.FixedHighPriorityZIndex);
        var effect = new BombFairyActor(actor, kind, alwaysUpdate, delay);
        _effects.Add(effect);
        return effect;
    }
    private void UpdateEffect(BombFairyActor effect)
    {
        NpcCharacter actor = effect.Actor;
        if (effect.State == 0)
        {
            effect.State = 1;
            switch (effect.Kind)
            {
                case "silver": Spawn("puff", actor.Position); return;
                case "bomb": return;
                case "puff": Context.Sound.PlaySound(Database.PoofSound); break;
                case "debris": Context.Sound.PlaySound(SoundId.SndKillEnemy); break;
            }
            actor.SetScriptVisible(true); return;
        }
        switch (effect.Kind)
        {
            case "silver":
                if (effect.State == 1)
                {
                    // the source initializes relatedObj2 but reads relatedObj1.
                    // Unset pointer+$21 reads the clean ROM's zero-filled vector gap.
                    actor.SetScriptVisible(true); effect.State = 2; return;
                }
                if (Read(0xcfd0) == 0) return;
                Spawn("puff", actor.Position, alwaysUpdate: true); effect.Finish(); return;
            case "bomb":
                if (effect.State == 1)
                {
                    if (--effect.Counter != 0) return;
                    effect.State = 2;
                    Spawn("puff", actor.Position, alwaysUpdate: true); actor.SetScriptVisible(true); return;
                }
                if (Read(0xcfd0) == 0xff) { effect.Finish(); return; }
                effect.Counter = (effect.Counter - 1) & 0xff;
                if ((effect.Counter & 3) == 0) actor.SetBasePalette(actor.Record.Palette ^ 1);
                return;
            case "sparkle":
                if ((Signal & 1) != 0) { effect.Finish(); return; }
                actor.AdvanceAnimationUpdates(1);
                actor.SetScriptVisible((Context.Entities.FrameCounter & 1) == 0); return;
            case "puff": case "debris":
                if ((effect.Parameter & 0x80) != 0) { effect.Finish(); return; }
                actor.AdvanceAnimationUpdates(1); effect.Parameter = actor.CurrentAnimationParameter; return;
            default: throw new InvalidOperationException($"$83 unknown effect {effect.Kind}.");
        }
    }
    public override void ShowText(int textId, string message, int? textboxPosition)
    {
        int bcd = Read(0xcba8);
        message = message.Replace("\\num1", ((bcd >> 4) * 10 + (bcd & 15)).ToString(), StringComparison.Ordinal);
        if (message.Contains("\\opt(", StringComparison.Ordinal)) Context.ShowChoiceDialogue(message, textboxPosition: textboxPosition);
        else Context.ShowDialogue(message, textboxPosition);
    }
    private int TakeChoice() => EventResources.RequireDialogueChoice("$83 bombUpgradeFairyScript_body read an absent text option.");
    public override int ReadMemory(string binding) => binding == "wSelectedTextOption" ? TakeChoice() : throw UnsupportedCommand($"read {binding}");
    public override bool TextOptionEquals(int value) => TakeChoice() == value;
    public override void WriteMemory(string binding, int value)
    {
        if (binding != "wTmpcfc0.genericCutscene.cfd0") throw UnsupportedCommand($"write {binding}");
        Write(0xcfd0, value);
    }
    public override void ScriptEnded() { } // native state 3 consumes the script-end carry.
    public override void RunNativeHandler(string handler)
    {
        switch (handler)
        {
            case "bombUpgradeFairy_spawnBombsAroundLink":
                // the helper decrements B before each allocation: var03=3,2,1,0.
                for (int i = Database.Bombs.Length - 1; i >= 0; i--)
                    Spawn("bomb", Context.Player.Position + Database.Bombs[i].Offset, delay: Database.Bombs[i].Delay, variant: i);
                break;
            case "bombUpgradeFairy_lightningStrikesLink":
                // scriptHelper.bombUpgradeFairy_lightningStrikesLink uses the
                // target snapshot from the start of the native object pass,
                // checked PART allocation, and enabled bit 7. The part is
                // dispatched on its next physical visit before interactions.
                if (!Context.Entities.PartSlotAvailable) break;
                var lightning = new LightningRoomEntity(Context,
                    _linkTarget ?? Context.Player.EnemyContactPosition, signalCutscene: false,
                    subId: 1, var03: 0, allocatedByGetFreePartSlot: true, alwaysUpdate: true);
                lightning.Node.Name = "BombFairy_Lightning";
                _lightning = (LightningRoomEntity)Context.Entities.AddEntity(lightning);
                Context.Entities.PartSlots.PublishNativeEnabled(lightning, 0x81);
                break;
            case "bombUpgradeFairy_decreaseLinkHealth":
                if (Context.Inventory.ApplyFairyHealthPenalty()) Collapse();
                break;
            case "bombUpgradeFairy_loseAllBombs": Context.Inventory.ConfiscateBombs(); Collapse(); break;
            case "bombUpgradeFairy_giveBombUpgrade": Context.Inventory.ApplyFairyBombCapacityUpgrade(Read(0xcba8)); break;
            case "bombUpgradeFairy_setGlobalFlag": Context.Rooms.SaveData.SetGlobalFlag(Database.GlobalFlag); break;
            case "fadeoutToWhite": BeginFade(1, 1); break;
            case "bombUpgradeFairy_fadeinFromWhite": Write(0xcfd0, 0xff); BeginFade(-1, 4); break;
            default: throw UnsupportedCommand($"run {handler}");
        }
    }
    private void Collapse()
    {
        _collapsed = true;
        // bombUpgradeFairy_linkCollapsed queues wcc50; the native state08
        // visit consumes the animation request, not the interaction pass.
        Context.Entities.RuntimeState.SetField("wcc50", 0x02);
    }
    private void BeginFade(int direction, int delay)
    {
        EventResources.CaptureFullScreenFade();
        _fadeDirection = direction; _fadeDelay = delay; _fadeCounter = 1; _fadeOffset = direction > 0 ? 0 : 32;
    }
    private void UpdateFade()
    {
        if (!Fading || --_fadeCounter != 0) return;
        _fadeCounter = _fadeDelay; _fadeOffset += _fadeDirection;
        if (_fadeOffset >= 32 || _fadeOffset < 0) { _fadeDirection = 0; return; }
        Context.Fade.Color = new Color(1, 1, 1, Math.Min(_fadeOffset, 31) / 31f);
    }
    public void Cancel()
    {
        Context.Player.CancelOwnedNativeState08(this);
        ReleaseInputControl(); EventResources.ReleaseFullScreenFade();
        if (_collapsed) Context.Player.SetScriptedLinkAnimationMode(null);
        _collapsed = false;
        foreach (BombFairyActor effect in _effects) effect.Finish();
        _effects.Clear(); _lightning?.Cancel(); _lightning = null;
        _linkTarget = null;
        var fairy = _fairy;
        _fairy = null;
        if (fairy is not null && GodotObject.IsInstanceValid(fairy)) fairy.SetActive(false);
        _appearancePuff = null; _runner.Clear(); State = 0; _fadeDirection = 0; _actorVisited = false;
    }
}
