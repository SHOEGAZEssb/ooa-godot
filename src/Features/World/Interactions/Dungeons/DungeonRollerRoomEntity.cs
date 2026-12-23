namespace Oracles;

// interactionCode7a: the height comes from the placement's subid. The animation
// parameter ends each 16-pixel move, including a return to the original column.
internal sealed partial class DungeonRollerRoomEntity : DungeonInteractionVisualEntity, IRoomEntity, IFixedRoomEntity,
    IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization
{
    private readonly OracleRoomData _room;
    private readonly RoomEntityManager _world;
    private readonly RoomSession _rooms;
    private readonly int _subId, _originX, _radiusY;
    private int _angle, _infoWait;
    internal int State { get; private set; }
    internal int PushWait { get; private set; }
    internal int ReturnWait { get; private set; }
    internal int NativeSubId => _subId;
    internal int NativeAngle => _angle;
    internal int NativeAnimationCounter => AnimationCounter;
    internal int NativeAnimationParameter => AnimationParameter;
    internal Rect2 CollisionBounds => new(Position.Floor() - new Vector2(6, _radiusY), new(12, _radiusY * 2));
    public Node2D Node => this;
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => State == 0
        ? InteractionGraphicsHeaders.For(_rooms.AssetRoot).Get(InteractionId.Roller, _subId) : null;

    internal DungeonRollerRoomEntity(NativeObjectInstruction source, OracleRoomData room, RoomEntityManager world,
        RoomSession rooms, DungeonInteractionVisual visual)
    {
        _subId = source.SubId;
        if (_subId is < 0 or > 2 || visual.Animations.Length != 6)
            throw new InvalidOperationException($"{source.Source}: INTERAC_ROLLER $7a:${_subId:x2} requires six native poses.");
        _room = room;
        _world = world;
        _rooms = rooms;
        _originX = source.X;
        _radiusY = 8 * (_subId + 2);
        InitializeVisual(visual, new(source.X, source.Y), _subId * 2, positionedOam: true,
            deferAnimationInitialization: true);
        Visible = false;
        ZIndex = ObjectDrawPriority.FromVisible(0x83);
    }

    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Initialize();
        return ScreenTransitionPresentation.Visible;
    }
    private void Initialize()
    {
        if (State != 0) return;
        State = 1;
        SetAnimation(_subId * 2);
        PushWait = 30;
        ReturnWait = 60;
        Visible = true;
    }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (_world.TextActiveSource()) return;
        Initialize();
        var link = frame.Player;
        if (State == 2) { Move(link); return; }
        var memory = _world.RuntimeState;
        bool touching = LinkObjectBlocking.PreventPassing(link, Position.Floor(), _radiusY, 6);
        int angle = memory.ReadField("wLinkAngle");
        int yRange = _radiusY - 2;
        bool centered = (byte)((int)link.Position.Y - (int)Position.Y + yRange) < 2 * yRange + 1;
        if (touching && centered && angle is 8 or 24)
        {
            memory.SetField("wForceLinkPushAnimation", 1);
            int grab = memory.ReadField("wBraceletGrabbingNothing");
            if ((grab & 3) * 8 == angle)
            {
                ReturnWait = 60;
                if (CanRoll(angle))
                {
                    if (--PushWait == 0) StartMove(angle, link);
                    return;
                }
            }
            else if (link.Inventory.EquippedA != TreasureId.Bracelet && link.Inventory.EquippedB != TreasureId.Bracelet &&
                grab == 0 && memory.ReadField("wLinkInAir") == 0)
            {
                _infoWait = (_infoWait - 1) & 255;
                if (_infoWait != 0) { ReturnTowardOrigin(link); return; }
                if (_rooms.PrepareTileInfoMessage(0x510a) is { } message)
                    _world.OnRoomEntityDialogueRequested(0x510a, message, Position);
            }
        }
        _infoWait = 30;
        ReturnTowardOrigin(link);
    }
    private void ReturnTowardOrigin(Player link)
    {
        PushWait = 30;
        if ((int)Position.X != _originX && --ReturnWait == 0)
            StartMove(Position.X < _originX ? 8 : 24, link);
    }
    private bool CanRoll(int angle)
    {
        int y = ((int)Position.Y - _radiusY + 8) & 0xf0;
        int x = ((((int)Position.X >> 4) + (angle == 8 ? 1 : -1)) & 15) * 16;
        for (int i = 0; i < _subId + 2; i++)
        {
            if (_room.GetTerrainInfo(new(x, (y + 16 * i) & 255)).Collision is > 0 and < 16) return false;
        }
        return true;
    }
    private void StartMove(int angle, Player link)
    {
        State = 2;
        _angle = angle;
        SetAnimation(_subId * 2 + (angle == 8 ? 0 : 1));
        _world.RuntimeState.SetField("wInformativeTextsShown", (byte)(_rooms.InformativeTextsShown | 0x40));
        Move(link);
    }
    private void Move(Player link)
    {
        Position = NativeObjectMovement.ApplySpeed(_world.RuntimeState, OracleObjectPosition.FromPixels(Position),
            ObjectSpeed.Speed80, _angle).PrecisePosition;
        AdvanceAnimation();
        if (Player.EnemyCollisionOverlaps(link.EnemyContactPosition, CollisionBounds))
        {
            int walls = _world.RuntimeState.ReadWramByte(0xd033);
            if (walls is 0x53 or 0xac or 0x33 or 0xc3 or 0xcc or 0x3c)
                link.ForceSideScrollSquish();
            else
            {
                LinkObjectBlocking.PreventPassing(link, Position.Floor(), _radiusY, 6);
                int towardLink = OracleObjectMovement.Shared.RelativeAngle(Position, link.Position) < 16 ? 8 : 24;
                if ((walls & 15) != 0 && towardLink == _angle) link.AdvanceInteractionVelocity(ObjectSpeed.Speed100, _angle);
            }
        }
        if (AnimationParameter == 0xff)
        {
            PushWait = 30;
            ReturnWait = 60;
            State = 1;
        }
        else if (AnimationParameter == 0)
        {
            SetAnimationParameter(1);
            _world.OnSoundRequested(SoundId.SndRoller);
        }
    }
}
