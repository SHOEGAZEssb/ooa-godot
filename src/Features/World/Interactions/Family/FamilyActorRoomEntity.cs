namespace Oracles;

// Spawned household actors share input registration and lifetime. A native
// spawner can allocate the actor mid-pass, before its first state-zero visit.
internal abstract class FamilyActorRoomEntity(NpcCharacter npc, bool initialized = false)
    : NpcCharacterRoomEntityAdapter(npc, npc.SetTransitionDrawOffset), INativeInteractionRoomEntity,
        IFixedRoomEntity, IRoomBlocker, ITalkTarget, IOrdinaryNpcEntity
{
    private const int Enabled = 0x40, Id = 0x41, SubId = 0x42, Var03 = 0x43, State = 0x44,
        RadiusY = 0x66, RadiusX = 0x67, TextHigh = 0x73;
    private OracleRuntimeState? _memory;
    private Player? _link;
    internal FamilyNpcScriptHost? Script { get; set; }
    public NpcCharacter Npc => Entity;
    internal bool NativePresentationInitialized => Npc.NativeState is { } state ? state[State] != 0 : initialized;

    internal void BindSpawn(OracleRuntimeState memory, Player link)
    {
        _memory = memory;
        _link = link;
    }

    public bool NativeInitializationPending => Npc.NativeState is { } state && state[State] == 0;
    public void BindNativeInteractionSlot(int slot)
    {
        if (_memory is null) return;
        var state = new NativeInteractionState(_memory, slot);
        state.Clear();
        state[Enabled] = 1;
        state[Id] = Npc.Record.Id;
        state[SubId] = Npc.Record.SubId;
        state[Var03] = Npc.Record.Var03;
        state.Position = Npc.Position;
        Npc.BindNativeState(state);
    }

    public void ReleaseNativeInteractionSlot()
    {
        if (Npc.NativeState is not { } state) return;
        Script?.Cancel();
        Npc.BindNativeState(null);
        state.Clear();
    }

    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (_link is not null && NativeInitializationPending)
            UpdateFrame(new(_link, _memory!.FrameCounter, false, null), spawns);
        return base.PrepareForScreenTransition(spawns);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!Npc.Active) return;
        if (Npc.NativeState is { } state)
        {
            if (state[State] != 0) { AdvanceActor(frame); return; }
            const int blossomTextBank = 0x44;
            state[State] = 1;
            state[RadiusY] = state[RadiusX] = (int)NpcCharacter.CollisionRadius;
            if (Npc.Record.Id == InteractionId.Blossom) state[TextHigh] = blossomTextBank;
            Npc.SetScriptVisible(true);
        }
        else
        {
            if (initialized) { AdvanceActor(frame); return; }
            initialized = true;
            Npc.ShowInitializedPresentation();
        }
        InitializeActor(frame.Player);
    }

    protected virtual void InitializeActor(Player player)
    {
        Npc.PreventPlayerPassing(player);
        Npc.UpdateDrawPriority(player, withTerrainEffects: true);
    }
    protected abstract void AdvanceActor(RoomEntityFrame frame);
    public bool BlocksLink(Vector2 center) => Npc.BlocksLinkCenter(center);
    public NpcCharacter? FindTalkTarget(Player player) => Npc.CanTalkTo(player) ? Npc : null;
    public bool TryRunTalkScript(NpcInteractionTarget target, Player player, DialogueBox dialogue) =>
        Script?.TryInteract(target, player) == true;
}
