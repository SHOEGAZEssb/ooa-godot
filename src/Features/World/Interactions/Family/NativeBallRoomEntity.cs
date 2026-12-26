namespace Oracles;

// INTERAC_BALL $95 shares one state-zero graphics/visibility visit and its
// physical flight with both the family and restored-family signal owners.
internal class NativeBallRoomEntity(Room149Ball ball, Action<Room149Ball> advance)
    : RoomEntityAdapter<Room149Ball>(ball, ball.SetTransitionDrawOffset, NativeObjectPool.Interaction),
        IFixedRoomEntity, IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity,
        IUpdatesDuringRoomEntityFreeze, INativeInteractionRoomEntity, INativeObjectGraphicsInitialization
{
    internal NativeBallRoomEntity(Room149Ball ball, OracleRuntimeState runtime)
        : this(ball, actor =>
        {
            if (actor.Idle)
            {
                int signal = runtime.ReadWramByte(0xcfd3);
                if (signal != 0) actor.Launch(signal);
                return;
            }
            actor.UpdateFrame();
            if (actor.Idle) runtime.SetWramByte(0xcfd3, 0);
        }) { }

    internal int State { get; private set; }
    public bool NativeInitializationPending => State == 0;
    public bool UpdatesDuringDialogue => State == 0;
    public bool UpdatesDuringRoomEntityFreeze => State == 0;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => State == 0
        ? InteractionGraphicsHeaders.For(Entity.AssetRoot).Get(0x95, 0) : null;

    protected virtual bool ShowInitializedBall => true;

    private void InitializeNative()
    {
        if (State != 0) return;
        State = 1;
        Entity.SetActive(ShowInitializedBall);
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        InitializeNative();
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (State == 0)
        {
            InitializeNative();
            return;
        }
        advance(Entity);
    }
}
