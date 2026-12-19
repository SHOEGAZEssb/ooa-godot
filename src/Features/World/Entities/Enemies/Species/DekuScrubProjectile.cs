namespace Oracles;

internal sealed record DekuScrubShotSpawn(DekuScrubEnemy Parent, int Angle) : RoomEntitySpawn(UpdateThisFrame: true);

// partCode1e tests its parent before terrain and still moves on the hit update.
internal sealed partial class DekuScrubProjectile : TransitionOffsetNode2D, IRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, ILinkContactEntity, IPostObjectLinkContactRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private readonly DekuScrubEnemy _parent;
    private readonly OracleRoomData _room;
    private readonly RoomEntityManager _owner;
    private readonly Vector2 _radii;
    private readonly DekuScrubEnemyData _data;
    private bool _reflectPending;
    private int _z, _speedZ;
    private static ProjectileBounceBehaviorProfile Bounce => CommonEnemyBehavior.Shared.ProjectileBounce;
    internal ScrubShotState State { get; private set; }
    internal int Counter { get; private set; }
    internal int Angle { get; private set; }
    private Rect2 Bounds => new(Position.Floor() - _radii, _radii * 2);
    public Node2D Node => this;
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => State == ScrubShotState.Initializing;
    public bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;

    internal DekuScrubProjectile(DekuScrubShotSpawn shot, OracleRoomData room, RoomEntityManager owner)
    {
        _parent = shot.Parent;
        _room = room;
        _owner = owner;
        _data = _parent.Data;
        AssetRoot = room.AssetRoot;
        Name = $"DekuScrubProjectile_{PartId.DekuScrubProjectile:x2}";
        Angle = shot.Angle;
        Position = _parent.Position.Floor();
        _radii = new(_data.RadiusX, _data.RadiusY);
        ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex;
        Visible = false;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (State == ScrubShotState.Initializing)
        {
            State = ScrubShotState.Launching;
            Counter = _data.LaunchFrames;
            _owner.OnSoundRequested(_data.StrikeSound);
            Visible = true;
            return;
        }
        if (_reflectPending)
        {
            _reflectPending = false;
            State = ScrubShotState.Reflected;
            Angle = _data.Reflect(Angle, frame.Player.FacingVector);
        }
        if (State == ScrubShotState.Bouncing)
        {
            if (Counter == 0 || --Counter == 0) { Finish(); return; }
            OracleObjectMath.UpdateSpeedZ(ref _z, ref _speedZ, Bounce.Gravity);
            Move(Bounce.SpeedRaw);
            return;
        }
        if (State == ScrubShotState.Launching && --Counter == 0) State = ScrubShotState.Flying;
        if (State != ScrubShotState.Launching)
        {
            if (State == ScrubShotState.Reflected && GodotObject.IsInstanceValid(_parent) &&
                _parent.CollisionEnabled && RoomEntityManager.ObjectCollisionXYOverlaps(Bounds, _parent.CollisionBounds))
            {
                _parent.HitByProjectile();
                State = ScrubShotState.Bouncing;
            }
            if (_room.GetTerrainInfo(Position.Floor()).Collision == 0xff) { Finish(); return; }
            if (_room.IsSolidForEnemyMovement(Position.Floor(), holesAreWalls: false))
            {
                // partCommon_bounceWhenCollisionsEnabled returns immediately after reflection.
                if (State == ScrubShotState.Flying)
                {
                    Counter = Bounce.Frames;
                    _speedZ = Bounce.InitialSpeedZ;
                    Angle ^= ObjectAngle.HalfTurn;
                }
                State = ScrubShotState.Bouncing;
                return;
            }
        }
        if (!OracleObjectMath.IsInsideOriginalScreenBoundary(_owner.ToScreen(Position.Floor()))) { Finish(); return; }
        Move(_data.Speed);
    }

    private void Move(int speed)
    {
        Position = NativeObjectMovement.ApplySpeed(_owner.RuntimeState, OracleObjectPosition.FromPixels(Position),
            speed, Angle).PrecisePosition;
        QueueRedraw();
    }

    public void HandleLinkContact(Player player)
    {
        if (Finished || _reflectPending || State is not (ScrubShotState.Launching or ScrubShotState.Flying) ||
            !player.EnemyContactHeightOverlaps(0)) return;
        if (player.CanAcceptShieldCollision && player.TryBlockWithShield(Bounds))
            _reflectPending = true;
        else if (player.NativeObjectVulnerable && player.OverlapsEnemyCollision(Bounds, 0))
            player.ApplyEnemyContactDamage(Position.Floor(), _data.Damage, RingDamageSource.Generic);
    }

    private void Finish() { Finished = true; Visible = false; }

    public override void _Draw()
    {
        if (!Finished) DrawTexture(_data.Projectile, new Vector2(-16, -16 + (_z >> 8)) + SourceOamDrawOffset);
    }
}

internal enum ScrubShotState { Initializing, Launching, Flying, Reflected, Bouncing }
