namespace Oracles;

internal sealed partial class MagnetSpinner : DungeonInteractionVisualEntity, IRoomEntity, IFixedRoomEntity,
    IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization
{
    private readonly SeasonsGameplaySession _session;
    private readonly byte[] _poses = UnicornsCaveData.Shared.Values("interactionCode7b@table_75c1", 32);
    private const byte MagnetTile = 0x3f;
    private const int RideUpdates = 20, CollisionRadius = 7;
    private readonly int _subId;
    private int _side = -1, _hold;
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public Node2D Node => this;

    private bool _initialized;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !_initialized
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(SeasonsInteractionId.MagnetSpinner, _subId) : null;

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        _initialized = Visible = true;
        return ScreenTransitionPresentation.Visible;
    }

    internal MagnetSpinner(SeasonsGameplaySession session, Vector2 position, int subId = 0)
    {
        _session = session;
        _subId = subId;
        InitializeVisual(DungeonInteractionVisual.LoadStandalone(SeasonsGameContent.AssetRoot, "magnet_spinner"), position);
        ZIndex = ObjectDrawPriority.BehindLinkZIndex;
        Visible = false;
    }

    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized) { PrepareForScreenTransition(spawns); return; }
        var memory = _session.Memory;
        var link = frame.Player;
        if (_hold > 0 && --_hold != 0) _session.Entities.PlatformRiding.PublishSideScroll(this, true);
        int magnet = memory.ReadField("wMagnetGloveState");
        // func_75e7 freezes the idle animation and rejects mounting until the selected orb bit is set.
        bool locked = (_subId & 0x80) != 0 && (memory.ReadField("wToggleBlocksState") & (1 << (_subId & 7))) == 0;
        if (_side >= 0 || !locked) AdvanceAnimation();
        if (_side < 0)
        {
            var room = _session.Room;
            room.WritePackedLayoutWithoutCollision((byte)room.GetPackedPosition(Position), MagnetTile);
            if (!LinkObjectBlocking.PreventPassing(link, Position, CollisionRadius, CollisionRadius)) return;
            int side = ((OracleObjectMovement.Shared.RelativeAngle(Position, link.Position) + 4) & ObjectAngle.Mask) >> 3;
            if (magnet == 0)
            {
                // interactionCode7b@func_754e requests Link state $02 only above the pole
                if (side == 0 && memory.ReadField("wLinkRidingObject") == 0 &&
                    memory.ReadField("wActiveTileIndex") == MagnetTile && link.NativeDispatchState == 1)
                {
                    memory.SetField("wLinkForceState", 2);
                    memory.SetField("wLinkStateParameter", 0);
                }
                return;
            }
            if (locked || AnimationParameter != 0) return;
            if (OracleObjectMath.StrictCardinalDirectionIndex(link.FacingVector) != (side ^ 2)) return;
            _side = side;
            _hold = RideUpdates;
            return;
        }
        _hold = RideUpdates;
        if ((magnet & Player.MagnetSouth) == 0) { _side = -1; return; }
        bool done = AnimationParameter == 0xff;
        if (done) _side = (_side + 1) & 3;
        int offset = (_side * 4 + (done ? 0 : AnimationParameter)) * 2;
        link.SetSpinnerTurnPosition(Position + new Vector2((sbyte)_poses[offset + 1], (sbyte)_poses[offset]), _side ^ 2);
        if (done) _side = -1;
    }
}

internal sealed partial class ReverseArmos : Node2D, IRoomEntity, IFixedRoomEntity
{
    private readonly SeasonsGameplaySession _session;
    private byte _position;
    private bool _moving;
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public Node2D Node => this;
    internal ReverseArmos(SeasonsGameplaySession session, byte position)
    {
        _session = session;
        _position = position;
    }
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        int signal = _session.Rooms.BlockPushAngle;
        if (signal == 0) return;
        if (_moving) _moving = false;
        else
        {
            int angle = (signal + ObjectAngle.Down) & ObjectAngle.Mask;
            byte next = unchecked((byte)(_position + (angle switch
            {
                ObjectAngle.Up => -16, ObjectAngle.Right => 1, ObjectAngle.Down => 16, _ => -1
            })));
            if (_session.Room.ReadNativeCollisionByte(next, _session.Memory) == 0)
            {
                if (!_session.Entities.TryCreateSynchronizedBlock(_position, angle)) return;
                _position = next;
                _moving = true;
            }
        }
        _session.Memory.SetField("wBlockPushAngle", 0);
    }
}
