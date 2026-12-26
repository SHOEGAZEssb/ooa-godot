
namespace Oracles;

internal sealed class TokayNpcRoomEntity(TokayCharacter npc, Action<TokayCharacter> initializeAccessory, OracleRuntimeState memory)
    : NpcCharacterRoomEntityAdapter(npc, npc.SetTransitionDrawOffset),
      IFixedRoomEntity, IRoomBlocker, ITalkTarget, IOrdinaryNpcEntity,
      IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, IRoomEntityLifetime, INativeObjectGraphicsInitialization,
      IScreenTransitionPreloadRoomEntity, IAlwaysUpdateDuringScreenTransitionRoomEntity, ITasNpcSlotState
{
    private bool _deleted;
    private bool _graphicsAdmitted;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !_graphicsAdmitted && !Finished
        ? InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(npc.Record.Id, npc.Record.SubId) : null;
    public bool Finished=>_deleted;
    internal void DeleteActor(){_deleted=true;Entity.SetActive(false);}
    internal TokayNpcScriptHost? Script { get; set; }
    private bool _scriptInitialized;
    internal Action? NativeUpdate { get; set; }
    internal override bool ReservesInitializationSlot => npc.Record.SubId is 0x0b or 0x0f or 0x10;
    public NpcCharacter Npc => Entity;
    // $0b/$0f/$10 test their visibility predicates only in state0. Publishing
    // room flag80 or wDimitriState bit1 must
    // retain a live actor until its own scriptend/update, including a peer
    // still waiting behind tokayRunSubid0f's additional scroll gate.
    public bool RefreshVisibility => Entity.Record.SubId is not (0x0b or 0x0f or 0x10);
    public bool UpdatesDuringDialogue => (Script is not null||NativeUpdate is not null) && !_scriptInitialized || Entity.Record.SubId is 0x05 or 0x0e or 0x0f or 0x10 or 0x11 or 0x1e;
    public bool UpdatesDuringRoomEntityFreeze => ReservesInitializationSlot&&!_scriptInitialized || NativeUpdate is not null && (!_scriptInitialized||Entity.Record.SubId==5) || Script is not null && (!_scriptInitialized || Entity.Record.SubId is 0x0e or 0x0f or 0x10 or 0x11 or 0x1e);
    // tokay.s @initSubid05 sets the always-update bit; the other
    // listed subids fall through into that same state-zero handler.
    private bool AlwaysUpdatesDuringScroll => npc.Record.SubId is 0x05 or 0x0e or 0x0f or 0x10 or 0x11 or 0x1e;

    public ScreenTransitionPresentation PrepareForScreenTransition(Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        var presentation = PrepareForScreenTransition(spawns);
        if (player is null || !AlwaysUpdatesDuringScroll || Finished || !npc.Active) return presentation;
        // The native state-zero handler loads the script and falls through
        // to tokayState1 on this same physical interaction visit.
        UpdateFrame(new RoomEntityFrame(player, memory.FrameCounter, false, null), spawns);
        return npc.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public void UpdateDuringScreenTransition(RoomEntityFrame frame)
    {
        if (AlwaysUpdatesDuringScroll && !Finished)
            UpdateFrame(frame, []);
    }

    TasNpcSlotSnapshot? ITasNpcSlotState.CaptureNativeNpcSlot() =>
        npc.Record.SubId is 0x0f or 0x10 && _scriptInitialized && Script is { } script
            ? new(1, OracleObjectPosition.FromPixels(script.PrecisePosition), true,
                Counter1: script.NativeCounter1, ScriptCommandIndex: script.CurrentCommandIndex)
            : null;

    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        // The rejected linked-game predicate still has a state-zero visit
        // after graphics admission, before freeing its source placement.
        _graphicsAdmitted = true;
        if (ReservesInitializationSlot && !npc.Active) { _scriptInitialized = true; DeleteActor(); return ScreenTransitionPresentation.Hidden; }
        // Holder state zero allocates its accessory before the next physical
        // interaction page is visited, including during incoming scrolling.
        if (npc is TokayHoldingItemCharacter && npc.Active && !_scriptInitialized)
        {
            _scriptInitialized = true;
            initializeAccessory(npc);
        }
        return base.PrepareForScreenTransition(spawns);
    }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        _graphicsAdmitted = true;
        if(!npc.Active){if(ReservesInitializationSlot){_scriptInitialized=true;_deleted=true;}return;}
        if(NativeUpdate is not null){_scriptInitialized=true;NativeUpdate();return;}
        if (Script is not null)
        {
            if (!_scriptInitialized)
            {
                _scriptInitialized=true;
                initializeAccessory(npc);
                if (Entity.Record.SubId is not (0x0e or 0x0f or 0x10 or 0x11 or 0x1e)) return;
            }
            if(Entity.Record.SubId==0x1e){Script.AdvanceVine(frame.Player);return;}
            if(Entity.Record.SubId==0x0b){Script.AdvanceEscape(frame.Player);return;}
            if(Entity.Record.SubId is 0x0f or 0x10){Script.AdvanceDimitri(frame.Player);return;}
            // $0e/$11's always-update native animation precedes its text-gated
            // script, including the initialization fallthrough.
            if (Entity.Record.SubId is 0x0e or 0x11)
            {
                npc.RunNativeUpdate(frame.Player);
                Script.Advance(frame.Player);
                return;
            }
            Script.Advance(frame.Player);
        }
        npc.UpdateNative(frame.Player);
    }
    // These tokayState1 handlers call interactionAnimateAsNpc or its
    // facing variant: Link moves first, then the native NPC tail separates
    // overlapping high coordinates, retaining the fractional movement.
    public bool BlocksBeforeInteractions => Entity.Record.SubId is not
        (>= 0x05 and <= 0x0a or >= 0x0d and <= 0x19 or >= 0x1d and <= 0x1f);
    public bool BlocksLink(Vector2 center) => Entity.BlocksLinkCenter(center);
    public NpcCharacter? FindTalkTarget(Player player) =>
        Entity.CanTalkTo(player) ? Entity : null;
}
