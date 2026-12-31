namespace Oracles;

// $83 has no initcollisions/checkabutton or objectPreventLinkFromPassing call.
internal sealed class BombUpgradeFairyRoomEntity : NativeNpcRoomEntity,
    IRoomEntityUpdateFreeze, IPlayerRestriction
{
    private BombUpgradeFairyEvent? _owner;

    internal BombUpgradeFairyRoomEntity(NpcCharacter npc, OracleRuntimeState memory)
        : base(npc, memory, null, _ => npc.Record.DownAnimation, _ => npc.Message)
    {
        npc.SetAnimationRate(0);
        npc.SetBlocksLink(false);
        npc.DeferNativeGraphics();
        // Source state zero rejects the fairy before interactionInitGraphics.
        InitializationGraphics = () => _owner?.AdmissionAllowed == true ?
            InteractionGraphicsHeaders.For(AssetRoot).Get(npc.Record.Id, npc.Record.SubId) : null;
        InitializationGraphicsOnlyOnRoomArrival = false;
    }

    protected override int InitialNativeTextId => 0;

    internal void Bind(BombUpgradeFairyEvent owner) => _owner = owner;
    public bool FreezesRoomEntities => _owner?.BlocksGameplay == true;
    public bool FreezesInteractions => false; // wDisabledObjects=$80
    public bool DisablesSword => FreezesRoomEntities;
    public bool DisablesItems => FreezesRoomEntities;
    public bool DisablesMovement => FreezesRoomEntities;
    public bool DisablesMenus => FreezesRoomEntities;
    public bool DisablesPlayerContact => FreezesRoomEntities;
    public bool DisablesCompanion => FreezesRoomEntities;
    public override bool UpdatesDuringDialogue => NativeInitializationPending ||
        Initialized && !Finished && (ReadByte(0x40) & 0x80) != 0;
    public override bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;
    public override bool BlocksLink(Vector2 center) => false;
    public override NpcCharacter? FindTalkTarget(Player player) => null;

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        _owner?.InitializeActor(this);
        return false;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        _owner?.UpdateActorSlot(this, frame);
        if (!Finished && _owner is { } owner) WriteByte(0x44, owner.State);
        return true;
    }

    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending)
        {
            Initialized = true;
            InitializeNpc(default, spawns);
        }
        return Npc.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public override void ReleaseNativeInteractionSlot()
    {
        _owner?.RetireActor(this);
        _owner = null;
        base.ReleaseNativeInteractionSlot();
    }
}
