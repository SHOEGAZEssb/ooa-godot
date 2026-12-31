namespace Oracles;

// The placed interaction and PART take opposite room-flag branches on their
// own state-zero visits. The movable interaction remains until the room reload.
internal sealed class TriforceStonePlacedRoomEntity(NpcCharacter npc, NativeObjectPool pool,
    int id, int subId, ImpaStoneActorRecord record, int pushHoldFrames, Func<byte> roomFlags, Action<int> restoreTile)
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
    private Vector2 _precisePosition = npc.Position;
    private readonly int _pushHoldFrames = pushHoldFrames;
    // Native allocation clears counter1. The source handler writes the
    // hold duration on its first non-pushing substate-zero visit.
    private int _pushCounter;
    private int _moveCounter;
    private bool _pushCounterPublished;
    internal int PushCounter => _pushCounter;
    internal int MoveCounter => _moveCounter;
    internal int Substate { get; private set; }
    internal int Angle { get; private set; }
    internal int Speed { get; private set; }
    internal Vector2 PrecisePosition => _precisePosition;
    internal int? NativeCounter1 => Substate switch
    {
        0 when _initialized => _pushCounter,
        1 => _moveCounter,
        _ => null
    };

    internal void ResetPushCounter()
    {
        _pushCounter = _pushHoldFrames;
        _pushCounterPublished = true;
    }

    internal bool CountPush()
    {
        _pushCounterPublished = true;
        _pushCounter = (_pushCounter - 1) & 0xff;
        return _pushCounter == 0;
    }

    internal void BeginPush(int angle, int speed, int frames)
    {
        _precisePosition = Entity.Position;
        Angle = angle;
        Speed = speed;
        _moveCounter = frames;
        Substate = 1;
    }

    internal bool AdvancePush(OracleRuntimeState memory)
    {
        if (Substate != 1 || _moveCounter <= 0) return false;
        if (--_moveCounter == 0) return true;
        Entity.Position = NativeObjectMovement.ApplySpeed(memory, ref _precisePosition, Speed, Angle);
        return false;
    }

    internal void FinishPush(int x)
    {
        // Only xh is overwritten by the source; xl stays from the actual movement.
        _precisePosition.X = x + (_precisePosition.X - Mathf.Floor(_precisePosition.X));
        Entity.Position = OracleObjectMath.ToPixelPosition(_precisePosition);
        Substate = 2;
    }

    private bool IsMoved => (roomFlags() & (record.LeftRoomFlag | record.RightRoomFlag)) != 0;
    internal bool Survives => _initialized ? !Finished : IsMoved == (NativePool == NativeObjectPool.Part);
    internal int Id => id;
    internal int SubId => subId;
    internal int State => _initialized ? 1 : 0;
    internal NpcCharacter Npc => Entity;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized) { Initialize(); return; }
        // The first normal stone visit publishes @notPushing's counter,
        // unless the room event already performed the centered-push visit.
        if (NativePool == NativeObjectPool.Interaction && !Finished &&
            Substate == 0 && !_pushCounterPublished)
            ResetPushCounter();
    }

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
            _precisePosition = Entity.Position;
            restoreTile(x);
        }
        Entity.SetScriptVisible(true);
    }
}
