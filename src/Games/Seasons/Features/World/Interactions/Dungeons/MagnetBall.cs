namespace Oracles;

// INTERAC $12:$05 and $64 transfer the static-object pointer to reserved ITEM $dd.
internal sealed partial class MagnetBallSource : DungeonInteractionVisualEntity, IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization
{
    private readonly SeasonsGameplaySession _session;
    private readonly StaticObjectRecord _source;
    private int _state, _wait, _z, _speedZ;
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public Node2D Node => this;
    public bool Finished { get; private set; }

    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => _state == 0
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(_source.Id, _source.SubId) : null;

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        AdvanceSource();
        return Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    internal MagnetBallSource(SeasonsGameplaySession session, StaticObjectRecord source)
    {
        _session = session;
        _source = source;
        InitializeVisual(DungeonInteractionVisual.LoadStandalone(SeasonsGameContent.AssetRoot, "magnet_ball"), new(source.X, source.Y));
        Visible = false;
    }

    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => AdvanceSource();

    private void AdvanceSource()
    {
        bool solved = _session.Save.HasRoomFlag(4, _source.Room, OracleSaveData.RoomFlag80);
        switch (_state)
        {
            case 0:
                Visible = true;
                _state = 4;
                if (_source.Id == SeasonsInteractionId.FallingMagnetBall)
                {
                    if (!solved)
                    {
                        _z = -(_source.Y + 16) << 8;
                        Visible = false;
                        _state = 1;
                    }
                    return;
                }
                break;
            case 1:
                if (!solved) return;
                _session.Sound.PlaySound(SoundId.SndSolvePuzzle);
                _state = 2;
                _wait = 30;
                Visible = true;
                Position = new(_source.X, _source.Y + (_z >> 8));
                return;
            case 2:
                if (--_wait != 0) return;
                _state = 3;
                goto case 3;
            case 3:
                _z += _speedZ;
                _speedZ += 0x10;
                Position = new(_source.X, _source.Y + Math.Min(0, _z >> 8));
                if (_z < 0) return;
                if (_speedZ > 0x100) { _z = 0; _speedZ = -_speedZ / 2; return; }
                _state = 4;
                break;
            case 5: Finished = true; return;
        }
        // the outgoing item retains $dd until clearObjectsWithEnabled2.
        if (MagnetBall.SlotOccupied(_session.Memory)) return;
        _session.Entities.AddEntity(new MagnetBall(_session, _source));
        _state = 5;
    }
}

internal sealed partial class MagnetBall : DungeonInteractionVisualEntity, IRoomEntity, IRoomEntityLifetime,
    IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization
{
    private const int Base = 0xdd00, Diameter = 16, Radius = 6, MaxMomentum = 0x40;
    internal static bool SlotOccupied(OracleRuntimeState memory) => memory.ReadWramByte(Base) != 0;
    private readonly SeasonsGameplaySession _session;
    private readonly StaticObjectRecord _source;
    private Vector2 _precise;
    private int _horizontal, _vertical, _angle, _speed = ObjectSpeed.Speed40;
    private int _z, _speedZ, _bounces;
    private bool _coasting, _collisionEnabled;
    public bool Finished { get; private set; }
    public Node2D Node => this;
    private readonly byte[] _speeds = UnicornsCaveData.Shared.Values("itemCode29@magnetBallSpeeds", 8);
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !Finished && !Visible
        ? ItemGraphicsHeaders.For(AssetRoot).Get(ItemId.MagnetBall) : null;

    internal MagnetBall(SeasonsGameplaySession session, StaticObjectRecord source)
    {
        _session = session;
        _source = source;
        _precise = new(source.X, source.Y);
        InitializeVisual(DungeonInteractionVisual.LoadStandalone(SeasonsGameContent.AssetRoot, "magnet_ball"), _precise);
        Visible = false;
        // the interaction allocates the reserved item after updateItems.
        var memory = session.Memory;
        memory.SetWramByte(Base, 1);
        memory.SetWramByte(Base + 1, ItemId.MagnetBall);
        memory.SetWramByte(Base + 0x0b, (byte)source.Y);
        memory.SetWramByte(Base + 0x0d, (byte)source.X);
        int address = StaticObjectState.Address(memory, source.Slot);
        memory.SetWramByte(Base + 0x16, (byte)address);
        memory.SetWramByte(Base + 0x17, (byte)(address >> 8));
    }

    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
    public void OnRetired() => new NativeObjectSlotBytes(_session.Memory, Base).Clear();

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        return Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    internal bool Touches(Vector2 point, int radiusX, int radiusY) => Visible && !Finished &&
        Math.Abs(point.X - Position.X) < Radius + radiusX && Math.Abs(point.Y - Position.Y) < Radius + radiusY;

    internal void UpdateItem(Player link, bool frozen)
    {
        if (Finished || frozen && Visible) return;
        var memory = _session.Memory;
        if (!Visible)
        {
            Visible = true;
            // itemCode29 retains collision while stationary in the wall flame shooter room.
            if (_session.Room is { Group: 4, Id: 0x94 }) memory.SetWramByte(Base + 3, 1);
            memory.SetWramByte(Base + 0x1a, 0xc3);
            memory.SetWramByte(Base + 0x20, (byte)AnimationCounter);
            memory.SetWramByte(Base + 0x30, (byte)_source.Y);
            memory.SetWramByte(Base + 0x31, (byte)_source.X);
        }
        if (_bounces != 0)
        {
            FallOverCliff();
            Publish();
            return;
        }
        if (memory.ReadWramByte(Base + 3) == 0) _collisionEnabled = false;
        if (GroundHazard() == HazardType.None)
            StaticObjectState.Write(memory, _source with { X = Math.Clamp((int)Position.X, 24, 216), Y = Math.Clamp((int)Position.Y, 24, 152) });
        var radii = link.NativeLinkCollisionRadii;
        if ((memory.ReadField("wLinkInAir") & 0x80) == 0 && link.NativeDispatchState == 1 &&
            RoomEntityManager.ObjectCollisionXYOverlaps(new(Position - Vector2.One * Radius, Vector2.One * (2 * Radius)),
                new(link.Position - radii, radii * 2)))
            link.AdvanceInteractionVelocity(OracleObjectMath.ObjectContainsPoint(Position, link.Position, Radius, Radius)
                    ? ObjectSpeed.Speed80 : ObjectSpeed.Speed300,
                OracleObjectMovement.Shared.RelativeAngle(Position, link.Position));

        int state = memory.ReadField("wMagnetGloveState");
        Vector2 facing = link.FacingVector;
        const int centerTolerance = 12;
        int towardLink = OracleObjectMovement.Shared.RelativeAngle(Position, link.Position);
        int towardBall = ((towardLink + 4) & ObjectAngle.CardinalMask) ^ ObjectAngle.HalfTurn;
        bool centered = OracleObjectMath.ObjectCenteredOnEitherAxis(Position, link.Position, centerTolerance);
        if (state != 0 && centered && towardBall == OracleObjectMath.StrictCardinalDirectionIndex(link.FacingVector) * 8 &&
            (!_coasting || Math.Max(_vertical, _horizontal) < 16))
        {
            _coasting = false;
            _speed = ObjectSpeed.Speed100;
            bool repel = (state & Player.MagnetSouth) != 0;
            Vector2 target = repel ? link.Position : link.Position + facing * Diameter;
            if (!repel && Touches(target, 0, 0))
            {
                _horizontal = _vertical = 0;
                int keys = memory.ReadField("wLinkAngle") == 0xff ? 0 : memory.ReadField("wGameKeysPressed");
                if ((keys & 0xc0) != 0) Move((keys & 0x40) != 0 ? ObjectAngle.Up : ObjectAngle.Down, ObjectSpeed.Speed100);
                if ((keys & 0x30) != 0) Move((keys & 0x10) != 0 ? ObjectAngle.Right : ObjectAngle.Left, ObjectSpeed.Speed100);
            }
            else if (facing.X == 0)
            {
                if (target.X != Position.X) Move(target.X < Position.X ? ObjectAngle.Left : ObjectAngle.Right, ObjectSpeed.Speed100);
                if (_bounces == 0)
                {
                    _vertical = Math.Min(255, _vertical + 1);
                    Approach(target.Y, Position.Y, ObjectAngle.Up, repel, _vertical);
                }
            }
            else
            {
                if (target.Y != Position.Y) Move(target.Y < Position.Y ? ObjectAngle.Up : ObjectAngle.Down, ObjectSpeed.Speed100);
                if (_bounces == 0)
                {
                    _horizontal = Math.Min(255, _horizontal + 1);
                    Approach(target.X, Position.X, ObjectAngle.Left, repel, _horizontal);
                }
            }
        }
        else
        {
            Coast(ref _vertical);
            Coast(ref _horizontal);
            // itemCode29 saves before movement but tests for a drop after both axes coast.
            var hazard = GroundHazard();
            if (hazard != HazardType.None)
            {
                StaticObjectState.Write(memory, _source);
                _session.Entities.SpawnItemHazardEffect(Position, hazard == HazardType.Water ? HazardType.Water : HazardType.Hole);
                Finished = true;
                Visible = false;
            }
        }
        // itemCode29 scans every grounded enemy when ordinary collisions are disabled.
        if (!_collisionEnabled && !Finished)
            foreach (var slot in _session.Entities.EnemySlots.OccupiedSlots())
            {
                var enemy=slot.Entity;
                if(enemy is IObjectCollisionHeightRoomEntity { CollisionZ: < 0 })continue;
                if(enemy is INativeGroundObstacleTarget target)target.PreventPassingGroundObject(Position,Radius,Radius);
                else if(enemy.PresentationNode is EnemyCharacter character)character.PreventPassingGroundObject(Position,Radius,Radius);
            }
        Publish();
    }

    // objectCheckIsOnHazard samples five pixels below the center, only on the ground.
    private HazardType GroundHazard() => _z < 0 ? HazardType.None :
        _session.Room.GetTerrainInfo(Position + Vector2.Down * 5).Hazard;

    private void Publish()
    {
        var memory = _session.Memory;
        memory.SetWramByte(Base + 4, (byte)(_bounces == 0 ? 1 : 2));
        memory.SetWramByte(Base + 9, (byte)_angle);
        memory.SetWramByte(Base + 0x10, (byte)_speed);
        memory.SetWramByte(Base + 0x32, (byte)(_coasting ? 1 : 0));
        memory.SetWramByte(Base + 0x0a, unchecked((byte)(int)(_precise.Y * 256)));
        memory.SetWramByte(Base + 0x0b, (byte)_precise.Y);
        memory.SetWramByte(Base + 0x0c, unchecked((byte)(int)(_precise.X * 256)));
        memory.SetWramByte(Base + 0x0d, (byte)_precise.X);
        memory.SetWramByte(Base + 0x0f, unchecked((byte)(_z >> 8)));
        memory.SetWramByte(Base + 0x33, (byte)_vertical);
        memory.SetWramByte(Base + 0x34, (byte)_horizontal);
    }

    private void Approach(float target, float current, int negativeAngle, bool repel, int momentum)
    {
        _speed = Speed(momentum);
        _angle = negativeAngle ^ ((target < current) == repel ? ObjectAngle.HalfTurn : 0);
        if (target != current) Move(_angle, _speed);
    }

    private void FallOverCliff()
    {
        NativeObjectMovement.ApplySpeed(_session.Memory, ref _precise, _speed, _angle);
        if (OracleObjectMath.UpdateSpeedZ(ref _z, ref _speedZ, 0x20))
        {
            _session.Sound.PlaySound(SoundId.SndDropEssence);
            if (--_bounces > 0) { _speedZ = -0xe0; _speed = ObjectSpeed.Speed80; }
        }
        Position = _precise.Floor() + Vector2.Down * (_z >> 8);
    }

    private int Speed(int momentum) => momentum >= MaxMomentum ? ObjectSpeed.Speed300 : _speeds[momentum >> 3];

    private void Coast(ref int momentum)
    {
        if (momentum == 0) return;
        _coasting = true;
        momentum = Math.Max(0, Math.Min(momentum, MaxMomentum) - 2);
        Move(_angle, Speed(momentum));
    }

    private void Move(int angle, int speed)
    {
        _angle = angle;
        _speed = speed;
        Vector2 axis = angle switch { ObjectAngle.Up => Vector2.Up, ObjectAngle.Down => Vector2.Down,
            ObjectAngle.Left => Vector2.Left, _ => Vector2.Right };
        var probe = Position + axis * 8;
        var edge = axis.Orthogonal() * 4;
        if (Blocked(probe + edge) || Blocked(probe - edge))
        {
            int first = _session.Room.GetMetatile(probe + edge) - 0xb0;
            int second = _session.Room.GetMetatile(probe - edge) - 0xb0;
            if ((uint)first < 4 && (uint)second < 4 && ((second + 2) & 3) * 8 == angle)
            {
                _coasting = false;
                _horizontal = _vertical = 0;
                _speed = ObjectSpeed.Speed100;
                _speedZ = -0x1c0;
                _bounces = 2;
            }
            if (axis.X == 0) _vertical = 0;
            else _horizontal = 0;
            return;
        }
        _collisionEnabled = true;
        NativeObjectMovement.ApplySpeed(_session.Memory, ref _precise, speed, angle);
        _precise = _precise.Clamp(new Vector2(8, 8), new Vector2(232, 168));
        Position = _precise.Floor();
    }

    private bool Blocked(Vector2 point) => _session.Room.IsSolid(point) &&
        _session.Room.GetTerrainInfo(point).Type is not (TerrainType.Hole or TerrainType.Water or TerrainType.Lava);
}
