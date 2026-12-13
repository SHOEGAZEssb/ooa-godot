namespace Oracles;

// PART $42:$80/$81 uses the first flame's slot for the first direction.
internal sealed partial class MothulaFlameRoomEntity : DungeonInteractionVisualEntity, IRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IPostObjectLinkContactRoomEntity, INativePartHealthRoomEntity, IObjectCollisionHeightRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private readonly PoisonMothData _data;
    private readonly RoomEntityManager _world;
    private readonly OracleRoomData _room;
    private readonly MothulaFlameSpawn _birth;
    private const int InitialTurnDelay = 2, TurnStep = 2, FlightHeight = -6;
    private int _angle, _wait = InitialTurnDelay, _turnDelay = InitialTurnDelay, _phase;
    private bool _initialized, _pendingDelete;
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
    public Node2D Node => this;
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public bool Finished { get; private set; }
    public int CollisionZ => _initialized ? FlightHeight : _birth.ZHigh;
    public void ClearHealthAndCollision() => _pendingDelete = true;
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
    internal MothulaFlameRoomEntity(MothulaFlameSpawn birth, PoisonMothData data, RoomEntityManager world, OracleRoomData room)
    {
        _birth = birth;
        _data = data;
        _world = world;
        _room = room;
        var flame = data.Flame;
        InitializeVisual(new(world.AssetRoot, "mothula-flame", [flame.Sprite], flame.TileBase, flame.Palette,
            true, flame.Animations), birth.Position, 1);
        _angle = birth.Angle;
        Visible = false;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (_pendingDelete) { Finished = true; return; }
        if (!_initialized)
        {
            if (_angle < 0)
            {
                _angle = _birth.LowHealth ? 3 : 4;
                int count = _birth.LowHealth ? 5 : 3;
                if (!_world.PartSlots.CanAllocate(count)) return;
                int first = _birth.LowHealth ? 3 : 0;
                for (int i = 0; i < count; i++)
                    _world.TryCreatePart(_birth with { Angle = _data.Flames[first+i] });
            }
            _initialized = true;
            Visible = true;
            ZIndex = ObjectDrawPriority.FromVisible(0x82);
            Position += Vector2.Down * (_birth.ZHigh - FlightHeight);
            return;
        }
        // partCode42 branches on Z, not carry, after the room collision probe.
        if (NativePartBoundary.IsScreenBoundaryAtPoint(_room, Position))
        { Finished = true; return; }
        if (--_wait == 0)
        {
            _phase = (_phase + 1) & 1;
            // LDD (HL),A writes the increased delay back to counter2
            // before copying it to counter1. Turns spread farther apart.
            _turnDelay += _phase;
            _wait = _turnDelay;
            _angle = (_angle + TurnStep) & 31;
        }
        Position = NativeObjectMovement.ApplySpeed(_world.RuntimeState, OracleObjectPosition.FromPixels(Position),
            ObjectSpeed.Speed300, _angle).PrecisePosition;
        AdvanceAnimation();
    }
    public void HandleLinkContact(Player player)
    {
        if (!_initialized || Finished || _pendingDelete || !player.EnemyContactHeightOverlaps(CollisionZ)) return;
        var radii = new Vector2(_data.Flame.RadiusX, _data.Flame.RadiusY);
        var bounds = new Rect2(Position.Floor() - radii, radii * 2);
        // partActiveCollisions[$42] admits Link and shield levels 2 and 3.
        if (player.CanAcceptShieldCollision && player.TryBlockWithShield(bounds, minimumLevel: 2))
            _pendingDelete = true;
        else if (player.NativeObjectVulnerable && player.OverlapsEnemyCollision(bounds, CollisionZ))
            _pendingDelete = player.ApplyEnemyContactDamage(Position, _data.Flame.Damage, RingDamageSource.Generic);
    }

    public override void _Draw()
    {
        if (Visible && !Finished)
            DrawTexture(CurrentTexture, CurrentDrawOffset + Vector2.Down * CollisionZ + TransitionDrawOffset);
    }
}

internal sealed record MothulaFlameSpawn(Vector2 Position, int ZHigh, bool LowHealth, int Angle = -1) : PartSlotSpawn;
