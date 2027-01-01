namespace Oracles;

// Seasons PART $2c: a visible, solid cannon checks the actual camera bounds
// and consumes one random draw on each shot, before attempting allocation.
internal sealed partial class CannonArrowShooterRoomEntity : DungeonInteractionVisualEntity,
    IRoomEntity, IFixedRoomEntity, IScreenTransitionPreloadRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, INativeObjectGraphicsInitialization
{
    internal const int PartId = 0x2c;
    private readonly RoomEntityManager _owner;
    private readonly OracleRoomData _room;
    private readonly byte[] _rules, _offsets;
    internal int SubId { get; }
    internal int State { get; private set; }
    internal int Counter { get; private set; }
    internal int Angle => SubId * 8;
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public Node2D Node => this;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => State == 0 ? PartGraphicsHeaders.For(AssetRoot).Get(PartId) : null;
    public bool UpdatesDuringDialogue => State == 0;
    public bool UpdatesDuringRoomEntityFreeze => State == 0;

    internal CannonArrowShooterRoomEntity(RoomEntityManager owner, OracleRoomData room, RoomObjectRecord source)
    {
        if (source.Kind != RoomObjectKind.ReservingPart || source.SubId is < 0 or > 3)
            throw new NotSupportedException($"{source.Source}: invalid cannon arrow shooter placement.");
        _owner = owner;
        _room = room;
        SubId = source.SubId;
        _rules = owner.FireParts.Table("cannon-arrow-rules");
        _offsets = owner.FireParts.Table("cannon-arrow-offsets");
        InitializeVisual(owner.FireParts.Definition(PartId).Visual, OracleRoomData.MetatileCenter((byte)source.PackedPosition),
            SubId, positionedOam: true, deferAnimationInitialization: true);
        Visible = false;
    }

    private void Initialize()
    {
        State = 1;
        SetAnimation(SubId);
        Counter = _owner.Random.Next().Value & _rules[0];
        _room.SetPackedTileCollision((byte)_room.GetPackedPosition(Position), _rules[5]);
        ZIndex = ObjectDrawPriority.FromVisible(0x82);
        Visible = true;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (State == 0) Initialize();
        return ScreenTransitionPresentation.Visible;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (State == 0) { Initialize(); return; }
        var camera = -_owner.ToScreen(Vector2.Zero);
        if (OracleObjectPosition.HighByte(Position.Y) >= unchecked((byte)((int)camera.Y + _rules[1])) ||
            OracleObjectPosition.HighByte(Position.X) >= unchecked((byte)((int)camera.X + _rules[2]))) return;
        if (Counter != 0 && --Counter != 0) return;
        Counter = (_owner.Random.Next().Value & _rules[3]) + _rules[4];
        var offset = new Vector2(unchecked((sbyte)_offsets[SubId * 2 + 1]), unchecked((sbyte)_offsets[SubId * 2]));
        _owner.TryCreateWallArrow(new(Position + offset, Angle, SubId: 1));
    }
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
}
