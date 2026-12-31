namespace Oracles;

// INTERAC_SYMMETRY_NPC: graphics and the state-zero predicate precede script dispatch.
internal sealed class SymmetryRoomEntity : NativeNpcRoomEntity, IRoomEntityUpdateFreeze
{
    private readonly SymmetryDatabase _database;
    private readonly OracleSaveData? _save;
    private SymmetryEvent? _owner;
    public bool FreezesRoomEntities => _owner?.BlocksGameplay == true;
    // scripts use $91 and the nut uses $01; neither disables INTERACTIONs.
    public bool FreezesInteractions => false;
    internal void Bind(SymmetryEvent owner) => _owner = owner;

    public SymmetryRoomEntity(NpcCharacter npc, SymmetryDatabase database, OracleSaveData? save,
        OracleRuntimeState runtime)
        : base(npc, runtime, null, _ => npc.Record.DownAnimation, _ => npc.Message)
    {
        _database = database; _save = save;
        InitializationGraphics = () => InteractionGraphicsHeaders.For(AssetRoot).Get(npc.Record.Id, npc.Record.SubId);
        InitializationGraphicsOnlyOnRoomArrival = false;
        npc.DeferNativeGraphics();
        npc.SetDialogue(0, string.Empty, canFace: true);
        npc.SetScriptButtonSensitive(false);
    }

    protected override int InitialNativeTextId => 0;

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Npc.InitializeDeferredGraphics();
        Npc.SetSourceOamFlags(InteractionGraphicsHeaders.For(AssetRoot)
            .GetInitialOamFlags(Npc.Record.Id, Npc.Record.SubId));
        Npc.SetScriptVisible(true);
        Npc.SetExplicitDrawPriority(ObjectDrawPriority.BehindLinkZIndex);
        SetHighTextIndex(0x2d);
        if (Npc.Record.SubId == 0x0c && _save?.HasGlobalFlag(_database.Constant("placed-flag")) != true)
        {
            _owner?.RetireActor(this);
            Delete();
        }
        return false; // original interactionSetScript returns without executing it.
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        _owner?.UpdateActor(this);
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
