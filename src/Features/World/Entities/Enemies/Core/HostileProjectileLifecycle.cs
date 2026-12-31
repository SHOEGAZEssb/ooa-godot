
namespace Oracles;

/// <summary>
/// Shared PART projectile flight, Link contact, terrain response, and bounce
/// lifetime. A profile retains the source-specific ordering around movement
/// and collision; visuals remain owned by the projectile node.
/// </summary>
internal sealed class HostileProjectileLifecycle
{
    private ProjectileBounceBehaviorProfile _bounce =>
        CommonEnemyBehavior.Shared.ProjectileBounce;
    private readonly TransitionOffsetNode2D _entity;
    private readonly OracleRoomData _room;
    private readonly HostileProjectileProfile _profile;
    private Vector2 _collisionRadii;
    private int _speedZ;
    private bool _bounceContactPending;
    private bool _bodyContactPending;
    private bool _collisionEnabled;
    private readonly OracleRuntimeState _movementMemory;
    // partCommon_standardUpdate writes Part.var3e=$08 on the actual
    // initialization visit. applyDamageToLink consumes it at body contact.
    internal const int StandardPartReactionMask = 8;
    private int _reactionMask;
    internal int? NativeActiveReactionMask => _collisionEnabled ? _reactionMask : null;

    public HostileProjectileLifecycle(
        TransitionOffsetNode2D entity,
        OracleRoomData room,
        OracleRuntimeState movementMemory,
        HostileProjectileProfile profile,
        int angle)
    {
        if (profile.SpeedRaw <= 0 ||
            profile.CollisionRadii.X < 0 ||
            profile.CollisionRadii.Y < 0)
        {
            throw new InvalidOperationException(
                $"{profile.Source} has an invalid hostile-projectile profile.");
        }

        _entity = entity;
        _room = room;
        _movementMemory = movementMemory;
        _profile = profile;
        Angle = angle & ObjectAngle.CardinalMask;
    }

    public HostileProjectileState State { get; private set; }
    public bool Finished { get; private set; }
    public int Angle { get; private set; }
    public int Counter { get; private set; }
    public int ZFixed { get; private set; }
    public int ElapsedFrames { get; private set; }
    internal bool NativeHitPending => _bounceContactPending || _bodyContactPending;
    internal int NativeSpeedRaw => State switch
    {
        HostileProjectileState.Initializing => 0,
        HostileProjectileState.Bouncing => _bounce.SpeedRaw,
        _ => _profile.SpeedRaw
    };
    internal int NativeSpeedZ => _speedZ;
    internal int NativeCollisionTypeByte(int partId) =>
        State == HostileProjectileState.Initializing ? 0 : partId | (_collisionEnabled ? 0x80 : 0);
    public Rect2 CollisionBounds => new(
        _entity.Position - _collisionRadii,
        _collisionRadii * 2.0f);
    // The active projectile collision consumes this imported damage
    // and geometry. Bounce disables collisions; the retained raw bytes
    // then have no gameplay purpose.
    internal int? NativeActiveDamage => _collisionEnabled
        ? unchecked((byte)(-2 * _profile.DamageQuarters)) : null;
    internal (int Y, int X)? NativeActiveCollisionRadii => _collisionEnabled
        ? ((int)_collisionRadii.Y, (int)_collisionRadii.X) : null;

    public void UpdateFrame(Player player)
    {
        if (Finished)
            return;
        ElapsedFrames++;

        // PART $18/$1a consume var2a=$80 on their next eligible dispatch.
        if (_bodyContactPending)
        {
            Finish();
            return;
        }

        // ENEMYDMG_$34 publishes var2a in the post-object scan. The
        // following eligible PART handler consumes it, even after release.
        if (_bounceContactPending)
        {
            _bounceContactPending = false;
            BeginBounce();
            return;
        }

        switch (State)
        {
            case HostileProjectileState.Initializing:
                InitializeFlight();
                return;
            case HostileProjectileState.CollisionPending:
                BeginBounce();
                return;
            case HostileProjectileState.Bouncing:
                UpdateBounce();
                return;
            case HostileProjectileState.Launching:
                if (Counter != 0) Counter--;
                if (Counter != 0)
                {
                    // PART$1a:$01 checks only the forward boundary while it
                    // exits the wall. Ordinary wall collisions remain live
                    // for Link/items, but cannot bounce this launch yet.
                    if (LaunchOutsideBoundary()) { Finish(); return; }
                    Move(NativeSpeedRaw);
                    _entity.QueueRedraw();
                    return;
                }
                State = HostileProjectileState.Flying;
                break; // counter zero falls through to the terrain check.
        }

        if (!_profile.NativePartBoundary && !WithinVisibleBoundary())
        {
            Finish();
            return;
        }

        switch (_profile.TileProbe)
        {
            case HostileProjectileTileProbe.CurrentPosition:
                if (!WithinRoom(_entity.Position))
                {
                    Finish();
                    return;
                }
                if (_room.IsSolid(_entity.Position))
                {
                    BeginBounce();
                    return;
                }
                Move(NativeSpeedRaw);
                break;
            case HostileProjectileTileProbe.CurrentWithPendingBounce:
                if (!WithinRoom(_entity.Position))
                {
                    Finish();
                    return;
                }
                if (_room.IsSolidForEnemyMovement(_entity.Position, holesAreWalls: false))
                    State = HostileProjectileState.CollisionPending;
                // partCode18 still moves after scheduling state $02.
                Move(NativeSpeedRaw);
                break;
            default:
                throw new InvalidOperationException(
                    $"{_profile.Source} has unsupported tile-probe policy " +
                    $"{_profile.TileProbe}.");
        }
        _entity.QueueRedraw();
    }

    internal void InitializeFlight()
    {
        if (State != HostileProjectileState.Initializing) return;
        // partLoadGraphicsAndProperties writes the collision type/radii on
        // the first admitted visit, not when getFreePartSlot allocates a page.
        // Before dispatch both the physical bounds and contact flag are clear.
        _collisionRadii = _profile.CollisionRadii;
        _reactionMask = StandardPartReactionMask;
        _collisionEnabled = true;
        Counter = _profile.LaunchDelay;
        State = Counter == 0 ? HostileProjectileState.Flying : HostileProjectileState.Launching;
    }

    private bool LaunchOutsideBoundary()
    {
        var offsets = _profile.LaunchBoundaryOffsets ?? throw new InvalidOperationException(
            $"{_profile.Source}: delayed launch lacks partCommon_anglePositionOffsets.");
        var offset = offsets[(Angle & ObjectAngle.CardinalMask) >> 2];
        int x = unchecked((byte)(OracleObjectPosition.HighByte(_entity.Position.X) + offset.Second));
        int y = unchecked((byte)(OracleObjectPosition.HighByte(_entity.Position.Y) + offset.First));
        return !WithinRoom(new(x, y)) || _room.GetTerrainInfo(new(x, y)).Collision == 0xff;
    }

    internal void HandleLinkContact(Player player)
    {
        if (Finished || !_collisionEnabled || _bounceContactPending || _bodyContactPending) return;
        var contact = ResolveLinkContact(player, CollisionBounds, _entity.Position, ZFixed >> 8,
            _profile.DamageQuarters, _profile.DamageSource, _reactionMask);
        _bounceContactPending = contact == HostileProjectileContact.Shield;
        _bodyContactPending = contact == HostileProjectileContact.Body;
    }

    // Shared body/shield collision policy for native projectile modes $06/$07.
    // The PART's own status handler decides whether this contact deletes,
    // bounces, returns, or continues its ordinary state on the next visit.
    internal static HostileProjectileContact ResolveLinkContact(Player player, Rect2 bounds,
        Vector2 origin, int z, int damage, RingDamageSource source, int nativeReactionMask)
    {
        if (!player.NativeObjectVulnerable ||
            !RoomEntityManager.ObjectCollisionZOverlaps(player.EnemyContactZ, z, 7))
            return HostileProjectileContact.None;
        if (player.TryBlockWithShield(bounds)) return HostileProjectileContact.Shield;
        if (player.OverlapsEnemyCollision(bounds, z) &&
            (RingEffects.PreventsDamage(player.Inventory, source) ||
             player.ApplyEnemyContactDamage(origin, damage, source, nativeContactMask: nativeReactionMask)))
            return HostileProjectileContact.Body;
        return HostileProjectileContact.None;
    }

    public bool DeflectWithSword()
    {
        if (Finished || !_collisionEnabled || NativeHitPending)
            return false;
        if (_profile.SwordWindow == HostileProjectileSwordWindow.BeforeBounce &&
            State is not (
                HostileProjectileState.Initializing or
                HostileProjectileState.Flying))
        {
            return false;
        }

        // Native item collisions publish var2a in the post-object pass.
        // Both shield and sword reactions enter the bounce on the next PART visit.
        _bounceContactPending = true;
        return true;
    }

    private void BeginBounce()
    {
        State = HostileProjectileState.Bouncing;
        _collisionEnabled = false; // partCommon_bounceWhenCollisionsEnabled.
        if (_profile.ResetZOnBounce)
            ZFixed = 0;
        Counter = _bounce.Frames;
        _speedZ = _bounce.InitialSpeedZ;
        Angle ^= 0x10;
        _entity.QueueRedraw();
    }

    private void UpdateBounce()
    {
        Counter--;
        if (Counter == 0)
        {
            Finish();
            return;
        }

        int zFixed = ZFixed;
        OracleObjectMath.UpdateSpeedZ(
            ref zFixed, ref _speedZ, _bounce.Gravity);
        ZFixed = zFixed;
        Move(NativeSpeedRaw);
        _entity.QueueRedraw();
    }

    private void Move(int speed) => _entity.Position = NativeObjectMovement.ApplySpeed(
        _movementMemory, OracleObjectPosition.FromPixels(_entity.Position), speed, Angle).PrecisePosition;

    private bool WithinVisibleBoundary() =>
        OracleObjectMath.IsInsideOriginalScreenBoundary(_entity.SourceScreenPosition);

    private bool WithinRoom(Vector2 position) =>
        position.X >= 0 &&
        position.X < _room.Width &&
        position.Y >= 0 &&
        position.Y < _room.Height;

    private void Finish()
    {
        Finished = true;
        _entity.Visible = false;
    }
}

internal readonly record struct HostileProjectileProfile(
    string Source,
    int DamageQuarters,
    int SpeedRaw,
    RingDamageSource DamageSource,
    Vector2 CollisionRadii,
    HostileProjectileTileProbe TileProbe,
    HostileProjectileSwordWindow SwordWindow,
    bool ResetZOnBounce,
    int LaunchDelay = 0,
    bool NativePartBoundary = false,
    System.Collections.Generic.IReadOnlyList<EnemyBehaviorPair>? LaunchBoundaryOffsets = null);

internal enum HostileProjectileState
{
    Initializing,
    Flying,
    CollisionPending,
    Bouncing,
    Launching
}

internal enum HostileProjectileTileProbe
{
    CurrentPosition,
    CurrentWithPendingBounce
}

internal enum HostileProjectileSwordWindow
{
    AnyActiveState,
    BeforeBounce
}

internal enum HostileProjectileContact { None, Shield, Body }
