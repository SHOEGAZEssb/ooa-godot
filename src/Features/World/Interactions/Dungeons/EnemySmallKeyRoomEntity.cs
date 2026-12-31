namespace Oracles;

// dungeonStuff.s $12:$01 returns before state0 while scrolling.
internal sealed partial class EnemySmallKeyRoomEntity : Node2D, IRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IScreenTransitionPreloadRoomEntity
{
    private readonly CutsceneCommandRunner _script;
    private readonly GroundTreasureGrantRequest _treasure;
    private ICollection<RoomEntitySpawn> _spawns = null!;
    private bool _initialized;

    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public Node2D Node => this;
    public bool Finished => !_script.Active;
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
    internal int NativeState => _initialized ? 1 : 0;
    internal bool PlayerDying { get; private set; }

    internal EnemySmallKeyRoomEntity(RoomEntityManager owner, GroundTreasureGrantRequest treasure)
    {
        _treasure = treasure;
        Position = new(treasure.X, treasure.Y);
        _script = new(new EnemySmallKeyScriptHost(this, owner, treasure));
        _script.Start(DungeonRewardDatabase.For(owner.AssetRoot).SmallKeyCommands);
        TreeExiting += _script.Clear;
        Visible = false;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        _initialized = true;
        PlayerDying = frame.Player?.IsDying == true;
        _spawns = spawns;
        _script.AdvanceFrame();
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
        ScreenTransitionPresentation.Hidden;

    public void SetTransitionDrawOffset(Vector2 offset) { }
    internal void SpawnSmallKey() => _spawns.Add(new GroundTreasureGrantSpawn(_treasure));
}
