
namespace Oracles;

// PART_DETECTION_HELPER $0e uses the actual shared PART allocation order.
// Invisible rays test Link before moving, then test one collision quadrant.
internal sealed class DetectionHelperRoomEntity : IRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IUpdatesDuringRoomEntityFreeze, IUpdatesDuringDialogueRoomEntity,
    IScreenTransitionPreloadRoomEntity
{
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    private readonly RoomEntityManager _owner;
    private readonly Func<IDetectionSource?> _resolveSource;
    private readonly int _subid, _variation;
    private int _angle, _counter1, _counter2, _cycle, _speedY, _speedX;
    internal int State { get; private set; }
    internal int Health { get; set; }
    internal int SubId => _subid;
    internal int Var03 => _subid == 0 ? _cycle : _variation;
    internal int Angle => _angle;
    internal int Counter1 => _counter1;
    internal int Counter2 => _counter2;
    internal int NativeSpeed => unchecked((byte)_speedY);
    internal int NativeAnimationCounter => State == 0 ? 0 : 0x7f;
    public Node2D Node { get; } = new() { Visible = false };
    public bool Finished { get; private set; }
    public bool UpdatesDuringRoomEntityFreeze => State == 0;
    public bool UpdatesDuringDialogue => State == 0;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        InitializeStateZero();
        return ScreenTransitionPresentation.Hidden;
    }
    internal DetectionHelperRoomEntity(RoomEntityManager owner, Func<IDetectionSource?> resolveSource,
        int subid = 0, Vector2 position = default, int angle = 0, int variation = 0)
    { _owner = owner; _resolveSource = resolveSource; _subid = subid; _variation = variation; Node.Position = OracleObjectPosition.FromPixels(position).PixelPosition; _angle = angle; }
    internal static void TryCreate(RoomEntityManager owner, NativeNpcRoomEntity parent)
    {
        if (owner.PartSlotAvailable)
            owner.AddEntity(new DetectionHelperRoomEntity(owner, () => parent.Finished ? null : parent, position: parent.Npc.Position));
    }

    private void TryCreateRay(int subid, int variation)
    {
        if (_owner.PartSlotAvailable)
            _owner.AddEntity(new DetectionHelperRoomEntity(_owner, _resolveSource, subid, Node.Position, _angle, variation));
    }

    private void InitializeStateZero()
    {
        if (State != 0) return;
        State = 1; Health = 1; // partCommon state0 reloads its source properties.
        if (_subid == 0) { _counter1 = _counter2 = 1; return; }
        if (_subid >= 2) { _counter1 = 4; _angle = (_angle + (_subid == 2 ? -1 : 1) * 2 * (_variation + 1)) & 31; }
        var velocity = NativeObjectMovement.Velocity(_owner.RuntimeState, 0x64, _angle);
        _speedY = unchecked((short)(velocity.YFixed * 4)); _speedX = unchecked((short)(velocity.XFixed * 4));
        _owner.RuntimeState.SetField("wTmpcec0", unchecked((byte)_speedY));
        _owner.RuntimeState.SetField("wTmpcec0", unchecked((byte)(_speedY >> 8)), 1);
        _owner.RuntimeState.SetField("wTmpcec0", unchecked((byte)_speedX), 2);
        _owner.RuntimeState.SetField("wTmpcec0", unchecked((byte)(_speedX >> 8)), 3);
    }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (State == 0)
        {
            InitializeStateZero();
            return;
        }
        if (Health == 0) { Finished = true; return; }
        var source = _resolveSource();
        if (_subid == 0)
        {
            if (source is null) { Finished = true; return; }
            Node.Position = OracleObjectPosition.FromPixels(source.DetectionPosition).PixelPosition;
            _angle = source.DetectionAngle;
            if (--_counter1 == 0) { _counter1 = 15; TryCreateRay(1, 0); }
            if (--_counter2 == 0)
            {
                _counter2 = 6; _cycle = (_cycle + 1) & 3;
                TryCreateRay(2, _cycle);
                TryCreateRay(3, _cycle);
            }
            return;
        }
        if (_subid >= 2 && --_counter1 == 0) { Finished = true; return; }
        Vector2 radius = _subid == 1 ? (((_angle + 4) & 8) == 0 ? new(1, 2) : new(2, 1)) : new(2, 2);
        if (Player.EnemyCollisionOverlaps(frame.Player.Position.Floor(), new Rect2(Node.Position.Floor() - radius, radius * 2)))
        {
            source?.SignalDetection();
            Finished = true; return;
        }
        Node.Position = OracleObjectPosition.FromPixels(Node.Position).Add(_speedY, _speedX).PrecisePosition;
        if (_owner.ActiveRoom.HasSimpleCollision(Node.Position, _owner.RuntimeState)) Finished = true;
    }
}
