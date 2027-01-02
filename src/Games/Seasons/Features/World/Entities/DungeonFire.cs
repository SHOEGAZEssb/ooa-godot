namespace Oracles;

// ENEMY $5c alternates two banks of ceiling emitters by eight updates.
internal sealed class WallFlameShooter(RoomEntityManager owner, Vector2 position, int subId)
    : IRoomEntity, IFixedRoomEntity, IScreenTransitionPreloadRoomEntity, INativeGroundObstacleTarget
{
    private int _counter = -1;
    public NativeObjectPool NativePool => NativeObjectPool.Enemy;
    public Node2D? PresentationNode => null;
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (_counter < 0) Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    private void Initialize()
    {
        owner.Random.Next();
        _counter = (subId & 1) * 8;
    }

    public void SetTransitionDrawOffset(Vector2 offset) { }
    public void PreventPassingGroundObject(Vector2 obstacle,int radiusY,int radiusX)
    {
        if(LinkObjectBlocking.ResolveOverlap(position,0,0,obstacle,radiusY,radiusX) is not { } hit)return;
        if(hit.Horizontal)position.X=hit.Coordinate;else position.Y=hit.Coordinate;
    }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (_counter < 0) { Initialize(); return; }
        if (_counter != 0 && --_counter != 0) return;
        _counter = 16;
        if (owner.PartSlotAvailable)
            owner.AddEntity(new DungeonFire(owner, position + Vector2.Down * 6, DungeonFire.WallFlame, 0));
    }
}

internal sealed partial class DungeonFire : DungeonInteractionVisualEntity, IRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IPostObjectLinkContactRoomEntity, INativePartHealthRoomEntity,
    IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    internal const int DragonHead = 0x24, WallFlame = 0x26;
    private const int DragonShot = 2;
    private readonly RoomEntityManager _owner;
    private readonly int _id, _subId;
    private readonly int _angle;
    private int _speed, _radius;
    private bool IsEmitter => _id == DragonHead && _subId != DragonShot;
    internal int State { get; private set; }
    internal int Counter { get; private set; }
    public bool UpdatesDuringDialogue => State == 0;
    public bool UpdatesDuringRoomEntityFreeze => State == 0;
    private Vector2 _precise;
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public Node2D Node => this;
    public bool Finished { get; private set; }

    internal DungeonFire(RoomEntityManager owner, Vector2 position, int id, int subId, int angle = ObjectAngle.Down)
    {
        _owner = owner;
        _id = id;
        _subId = subId;
        _angle = angle;
        _precise = position;
        InitializeVisual(owner.FireParts.Definition(id).Visual, position, positionedOam: true);
        ZIndex = ObjectDrawPriority.BehindLinkZIndex;
        Visible = false;
    }

    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
    public void ClearHealthAndCollision() => Finished = true;

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (State == 0) Initialize();
        return Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    private void Initialize()
    {
        // partCode24 subids $00/$01 arm the hidden emitter. Only $02 draws a shot.
        State = 1;
        if (IsEmitter)
        {
            Counter = 1;
            return;
        }
        if (BlockedByMagnetBall()) return;
        bool flame = _id == WallFlame;
        Counter = flame ? 22 : 16;
        _speed = flame ? ObjectSpeed.Speed1c0 : ObjectSpeed.Speed180;
        _radius = _owner.FireParts.Definition(_id).RadiusX;
        if (flame) _owner.OnSoundRequested(SoundId.SndKillEnemy);
        Visible = true;
    }

    private bool BlockedByMagnetBall()
    {
        if (_id != WallFlame || !_owner.Entities<MagnetBall>().Any(ball => ball.Visible &&
            Math.Abs(ball.Position.X - Position.X) <= 9 + _radius && Math.Abs(ball.Position.Y - Position.Y) <= 9 + _radius))
            return false;
        _owner.TryCreatePuzzlePuff(Position);
        Finished = true;
        return true;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (State == 0) { Initialize(); return; }
        if (IsEmitter)
        {
            if (Counter != 0 && --Counter != 0) return;
            Vector2 delta = (frame.LinkTarget ?? frame.Player.EnemyContactPosition) - Position;
            if ((delta.X < 0) != (_subId == 1) || Math.Abs(delta.Y) > 16) return;
            Counter = 30;
            if (_owner.Random.Next().Value < 0x50 && _owner.PartSlotAvailable)
                _owner.AddEntity(new DungeonFire(_owner, Position, DragonHead, DragonShot,
                    _subId == 0 ? ObjectAngle.Right : ObjectAngle.Left));
            return;
        }
        if (BlockedByMagnetBall()) return;
        bool flame = _id == WallFlame;
        if (State == 1 && --Counter == 0)
        {
            State = 2;
            // partCode26 falls through to the first deceleration on this visit.
            if (flame) Counter = 16;
        }
        if (flame)
        {
            if (State == 2 && --Counter == 0) { Finished = true; return; }
            if ((Counter & 1) != 0) _speed = State == 1 ? Math.Min(ObjectSpeed.Speed300, _speed + 5) : _speed - 10;
            AdvanceAnimation();
            _radius = _owner.FireParts.Table("flame-radii")[AnimationParameter];
        }
        else if (State == 2 && (_owner.ActiveRoom.IsSolid(Position) ||
            !NativePartBoundary.IsInside(_owner.ActiveRoom, Position, _angle, CommonEnemyBehavior.Shared.ProjectileBoundaryOffsets)))
        {
            Finished = true;
            return;
        }
        Position = NativeObjectMovement.ApplySpeed(_owner.RuntimeState, ref _precise, _speed, _angle);
        QueueRedraw();
    }

    public void HandleLinkContact(Player player)
    {
        if (Finished || !Visible || !player.EnemyContactHeightOverlaps(0)) return;
        var bounds = new Rect2(Position - Vector2.One * _radius, Vector2.One * (_radius * 2));
        if (player.IsUsingShield && player.CanAcceptShieldCollision && _owner.FireParts.Active(_id, player.Inventory.ShieldLevel) &&
            RoomEntityManager.ObjectCollisionXYOverlaps(bounds, player.ShieldCollisionBounds))
        {
            if (_id == DragonHead) Finished = true;
            else player.ApplyShieldCollisionRecoil(Position, 15, 19);
        }
        else if (player.NativeObjectVulnerable && player.OverlapsEnemyCollision(bounds, 0))
            player.ApplyEnemyContactDamage(Position, _owner.FireParts.Definition(_id).Damage, RingDamageSource.Generic, 42, 21);
    }
}
