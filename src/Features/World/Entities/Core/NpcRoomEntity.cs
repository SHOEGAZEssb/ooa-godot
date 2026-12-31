
namespace Oracles;

internal class NpcRoomEntity : NpcCharacterRoomEntityAdapter,
    IFixedRoomEntity, IRoomBlocker, ITalkTarget, IOrdinaryNpcEntity, IRoomEntityLifetime,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, IScreenTransitionPreloadRoomEntity,
    INativeObjectGraphicsInitialization
{
    private readonly bool _initializeStoryOnce, _animateBeforeDialogue, _deleteIfInactiveOnInitialization, _scripted;
    internal NpcInitializationTail InitializationTail { private get; set; } = NpcInitializationTail.RunScript;
    internal int? NativeInitialVisibleFlags { private get; set; }
    internal int? NativeInitialOamFlags { private get; set; }
    protected virtual bool Initialized { get; set; }
    internal byte? OrdinaryInitializationGraphics { private get; set; }
    internal bool InitializationGraphicsBeforePredicate { private get; set; } = true;
    // Some original dispatchers check their imported admission predicate
    // before every physical visit, not just before initializing graphics.
    internal Func<bool>? RecurringNativeAdmission { private get; set; }
    public virtual bool RefreshVisibility => RecurringNativeAdmission is null || !Initialized;
    // Native handlers that end in interactionAnimateAsNpc resolve physical
    // overlap during the interaction visit, after Link has already moved.
    internal bool NativePostMovementCollision { private get; set; }
    private bool ResolvesPostMovementCollision => _scripted || NativePostMovementCollision ||
        (_initializeStoryOnce && !Entity.Record.CanFace);
    byte? INativeObjectGraphicsInitialization.PendingGraphicsHeader =>
        Initialized || (!InitializationGraphicsBeforePredicate && !(RecurringNativeAdmission?.Invoke() ?? Entity.Active))
            ? null : OrdinaryInitializationGraphics;
    public bool Finished { get; protected set; }
    internal override bool ReservesInitializationSlot => _deleteIfInactiveOnInitialization && !Initialized;
    public virtual bool UpdatesDuringDialogue => _deleteIfInactiveOnInitialization && !Initialized;
    public virtual bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;
    internal NpcInteractionCommandHost? Script { get; set; }
    // Ordinary source adapters may install the script in state0 before
    // the interpreter publishes its first cursor.
    internal int NativeGenericHandlerState => Initialized ? 1 : 0;
    internal int? NativeGenericScriptCursor => Initialized && !Finished && Npc.Active && Script is GenericNpcScriptHost generic
        ? generic.NativeScriptCursor : null;
    private Func<bool>? _pendingDialogue;
    private bool _storyInitialized;
    public bool RefreshDialogue => Script is not GenericNpcScriptHost { RetainsText: true };
    internal void RestartConversation()
    {
        if (Script is not GenericNpcScriptHost conversation) return;
        Initialized = false;
        conversation.Restart(Npc);
    }
    public virtual bool RefreshStoryState => !_initializeStoryOnce || !_storyInitialized;
    public virtual void CompleteStoryInitialization() => _storyInitialized = true;
    public NpcCharacter Npc => Entity;
    internal NpcRoomEntity(NpcCharacter npc, bool initializeStoryOnce = false,
        bool animateBeforeDialogue = false, bool deleteIfInactiveOnInitialization = false)
        : base(RequireOrdinaryGeneric(npc), npc.SetTransitionDrawOffset)
    {
        _initializeStoryOnce=initializeStoryOnce; _animateBeforeDialogue=animateBeforeDialogue;
        _deleteIfInactiveOnInitialization=deleteIfInactiveOnInitialization;
    }
    protected NpcRoomEntity(NpcCharacter npc) : this(npc, deleteInactiveScripted: false) { }
    protected NpcRoomEntity(NpcCharacter npc, bool deleteInactiveScripted) : base(npc,npc.SetTransitionDrawOffset)
    { _initializeStoryOnce=true; _scripted=true; _deleteIfInactiveOnInitialization=deleteInactiveScripted; }
    protected virtual bool CanUpdateNpc => true;
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished || !AdmitRecurringVisit()) return;
        if ((!CanUpdateNpc && !ReservesInitializationSlot) ||
            Script is GenericNpcScriptHost && !Entity.Active && !_deleteIfInactiveOnInitialization) return;
        if (!Initialized)
        {
            Initialized=true;
            BeforeInitializationPredicate(frame, spawns);
            DeleteIfRejectedByInitialization();
            if (!Finished) PublishNativeInitialAppearance();
            if (Finished || !InitializeNpc(frame,spawns)) return;
        }
        if (Finished || UpdateNativeNpc(frame,spawns)) return;
        // Link sets pressedAButton in its earlier update. Most ordinary
        // handlers run the generic script before facing and animation;
        // Ambi $4d:$0a and Ralph $37:$12 run npcFaceLinkAndAnimate
        // first. Text freezes the interaction on the next pass.
        if (_animateBeforeDialogue) AdvanceNpc(frame);
        Script?.AdvanceObjectUpdate(frame.Player);
        if (Finished) return;
        if (_pendingDialogue?.Invoke() == true) _pendingDialogue = null;
        if (!_animateBeforeDialogue) AdvanceNpc(frame);
        Entity.ProjectNativePosition();
    }
    private void PublishNativeInitialAppearance()
    {
        if (NativeInitialVisibleFlags is int visible)
            Entity.SetExplicitDrawPriority(ObjectDrawPriority.FromVisible(visible), (visible & 0x40) != 0);
        if (NativeInitialOamFlags is int flags)
            Entity.SetSourceOamFlags(flags);
    }
    protected virtual void BeforeInitializationPredicate(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) { }
    protected virtual bool InitializeNpc(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished || InitializationTail == NpcInitializationTail.Return) return false;
        if (InitializationTail == NpcInitializationTail.Animate)
        {
            AdvanceNpc(frame);
            return false;
        }
        if (InitializationTail == NpcInitializationTail.RunScriptTwice) Script!.AdvanceObjectUpdate(frame.Player);
        return true;
    }
    private bool AdmitRecurringVisit()
    {
        if (RecurringNativeAdmission is null) return true;
        bool admitted = RecurringNativeAdmission();
        Entity.SetFlagVisible(admitted);
        if (admitted) return true;
        // The rejected object deletes its bound allocation now. No later
        // save refresh may restore a deleted placement before room loading.
        Initialized = true;
        Finished = true;
        Entity.NativeActivationChanged?.Invoke(false);
        return false;
    }

    private void DeleteIfRejectedByInitialization()
    {
        if (!_deleteIfInactiveOnInitialization || Entity.Active) return;
        Finished = true;
        // The visibility predicate may already have hidden the presentation.
        // interactionDelete releases its allocation on this state-zero visit.
        Entity.NativeActivationChanged?.Invoke(false);
    }
    protected virtual bool UpdateNativeNpc(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns) => false;
    ScreenTransitionPresentation IScreenTransitionPreloadRoomEntity.PrepareForScreenTransition(Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        // The restricted incoming pass admits pending state-zero handlers,
        // including scripted actors which may delete on their source predicate.
        if (player is not null && !Initialized && (Script is GenericNpcScriptHost ||
            _scripted && _deleteIfInactiveOnInitialization))
            UpdateFrame(new(player, 0, false, null), spawns);
        return PrepareForScreenTransition(spawns);
    }
    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished || !Initialized && !AdmitRecurringVisit()) return ScreenTransitionPresentation.Hidden;
        if (!_scripted && !Initialized)
        {
            Initialized=true; DeleteIfRejectedByInitialization();
            if (!Finished) PublishNativeInitialAppearance();
        }
        return Finished ? ScreenTransitionPresentation.Hidden : base.PrepareForScreenTransition(spawns);
    }
    protected virtual void AdvanceNpc(RoomEntityFrame frame)
    {
        if (_initializeStoryOnce && !Entity.Record.CanFace)
            Entity.AnimateAsNpcOneUpdate(frame.Player);
        else Entity.FaceLinkAndAnimateOneUpdate(frame.Player, preventPassing: ResolvesPostMovementCollision);
    }
    public bool TryQueueDialogue(Func<bool> tryShowDialogue)
    { if (_scripted) return false; _pendingDialogue = tryShowDialogue; return true; }
    public virtual bool BlocksBeforeInteractions => !ResolvesPostMovementCollision;
    public virtual bool BlocksLink(Vector2 linkCenter) => Entity.BlocksLinkCenter(linkCenter);
    public bool TryRunTalkScript(NpcInteractionTarget target, Player player, DialogueBox dialogue) =>
        Script?.TryInteract(target, player, dialogue) == true;
    public virtual NpcCharacter? FindTalkTarget(Player player) =>
        !Finished && _pendingDialogue is null && (Script is null || Script is {HasState:true,InputDisabled:false,CanSelect:true} && Entity.ScriptButtonSensitive) &&
        Entity.CanTalkTo(player) ? Entity : null;
    private static NpcCharacter RequireOrdinaryGeneric(NpcCharacter npc)
    {
        if (npc.Record.Implementation !=
            NpcImplementationClassification.OrdinaryGeneric)
        {
            throw new InvalidOperationException(
                $"NPC {npc.Record.Group}:{npc.Record.Room:x2} " +
                $"${npc.Record.Id:x2}:${npc.Record.SubId:x2} " +
                $"var03=${npc.Record.Var03:x2} cannot use the ordinary NPC " +
                $"adapter with classification {npc.Record.Implementation}.");
        }
        return npc;
    }
}

internal enum NpcInitializationTail { Return, Animate, RunScript, RunScriptTwice }
