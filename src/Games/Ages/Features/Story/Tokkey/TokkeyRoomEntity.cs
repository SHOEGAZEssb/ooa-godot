namespace Oracles;

// INTERAC_TOKKEY: initial graphics and script installation belong to state zero.
internal sealed class TokkeyRoomEntity : NativeNpcRoomEntity
{
    private TokkeyEvent? _owner;
    internal void Bind(TokkeyEvent owner) => _owner = owner;

    internal TokkeyRoomEntity(NpcCharacter npc, OracleRuntimeState runtime)
        : base(npc, runtime, null, _ => npc.Record.DownAnimation, _ => npc.Message)
    {
        InitializationGraphics = () => InteractionGraphicsHeaders.For(AssetRoot).Get(npc.Record.Id, npc.Record.SubId);
        InitializationGraphicsOnlyOnRoomArrival = false;
        npc.DeferNativeGraphics();
    }

    protected override int InitialNativeTextId => 0;

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Npc.InitializeDeferredGraphics();
        Npc.SetScriptVisible(true);
        Npc.SetExplicitDrawPriority(ObjectDrawPriority.BehindLinkZIndex);
        SetHighTextIndex(0x2c);
        _owner?.InitializeActor(this);
        return false;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        _owner?.UpdateActorSlot();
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
