namespace Oracles;

// The placed interaction and PART take opposite room-flag branches on their
// own state-zero visits. The movable interaction remains until the room reload.
internal sealed class TriforceStonePlacedRoomEntity(NpcCharacter npc, NativeObjectPool pool,
    int id, int subId, ImpaStoneActorRecord record, Func<byte> roomFlags, Action<int> restoreTile)
    : RoomEntityAdapter<NpcCharacter>(npc, npc.SetTransitionDrawOffset, pool), IFixedRoomEntity,
      IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity,
      IUpdatesDuringRoomEntityFreeze, INativeObjectGraphicsInitialization
{
    public bool GraphicsOnlyOnRoomArrival => false;
    // PART attributes precede its handler; the interaction checks its room flag first.
    public byte? PendingGraphicsHeader => _initialized || Finished ? null
        : NativePool == NativeObjectPool.Part ? PartGraphicsHeaders.For(AssetRoot).Get(id)
        : Survives ? InteractionGraphicsHeaders.For(AssetRoot).Get(id, subId) : null;
    private bool _initialized;
    private bool IsMoved => (roomFlags() & (record.LeftRoomFlag | record.RightRoomFlag)) != 0;
    internal bool Survives => _initialized ? !Finished : IsMoved == (NativePool == NativeObjectPool.Part);
    internal int Id => id;
    internal int SubId => subId;
    internal int State => _initialized ? 1 : 0;
    internal NpcCharacter Npc => Entity;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Initialize();
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Initialize();
        return Finished || !Entity.Visible ? ScreenTransitionPresentation.Hidden : ScreenTransitionPresentation.Visible;
    }

    private void Initialize()
    {
        if (_initialized) return;
        bool survives = Survives;
        _initialized = true;
        if (!survives) { Finished = true; return; }
        if (NativePool == NativeObjectPool.Part)
        {
            int x = (roomFlags() & record.LeftRoomFlag) != 0 ? record.LeftX : record.RightX;
            Entity.Position = new Vector2(x, Entity.Position.Y);
            restoreTile(x);
        }
        Entity.SetScriptVisible(true);
    }
}
