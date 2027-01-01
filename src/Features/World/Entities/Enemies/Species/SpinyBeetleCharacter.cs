
namespace Oracles;

/// <summary>
/// ENEMY_SPINY_BEETLE $1b waits under a bush or rock and charges when Link lines up.
/// </summary>
internal partial class SpinyBeetleCharacter : CoveredEnemyCharacter
{
    internal override bool InitializationPending => _state == SpinyBeetleState.Uninitialized;
    private static SpinyBeetleBehaviorProfile Behavior => CommonEnemyMotion.Shared.SpinyBeetle;
    private OracleRandom _random = null!;
    private OracleRoomData _room = null!;
    private EnemyTerrainMovement _movement = null!;
    private SpinyBeetleState _state;
    private int _counter1;
    private int _counter2;
    private int _angle;
    private bool _parentVisible;
    private bool _parentTerrainEffects;
    internal override void ClearNativeScrollVisibility()
    {
        // the scroll cull tests the parent's native bit 7, independent of the cover.
        if (!_parentVisible) return;
        _parentVisible = _parentTerrainEffects = false;
        base.ClearNativeScrollVisibility();
    }
    internal int NativeParentVisibleFlags => !Visible ? 0 : (_parentVisible ? 0x80 : 0) |
        (_parentTerrainEffects ? 0x40 : 0) | ObjectDrawPriority.ToVisibleBucket(ZIndex);
    private bool _coverProtects;
    private bool _linkContactPending;
    private Func<SpinyBeetleCharacter, bool> _createCover = null!;
    internal override int CoverZ => _state == SpinyBeetleState.CoveredCharging ? Behavior.ChargeCoverZ : 0;

    internal SpinyBeetleState State => _state;
    internal int Counter1 => _counter1;
    internal int Angle => _angle;
    internal bool ParentVisible => _parentVisible;
    internal bool CoverProtects => _coverProtects;
    private bool InCoveredState => _state is SpinyBeetleState.CoveredWaiting or SpinyBeetleState.CoveredCharging;
    // $58 can detach after this slot ran. Only $1b's @checkBushOrRockGone
    // restores the normal collision mask and radii on the next eligible visit.
    internal bool ProtectedByRock => Record.SubId >= 2 && InCoveredState;

    internal void Initialize(
        ImportedEnemyDefinition record,
        OracleRoomData room,
        Vector2 position,
        OracleRandom random,
        Func<SpinyBeetleCharacter, bool> createCover)
    {
        var covers = EnemyCoverData.For(record.AssetRoot);
        var cover = covers[record.SubId];
        InitializeCovered(record, room, position,
            new(record.SubId, cover.Tile, cover.Mode, cover.Debris, covers.BeetleAllowsGrab), positionedOam: false, deferNativeInitialization: true);
        Visible = false;
        _room = room;
        _random = random;
        _movement = new EnemyTerrainMovement(this, room);
        _createCover = createCover;
        _coverProtects = true;
        _parentVisible = false;
        _parentTerrainEffects = false;
        ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex; // cleared native draw bucket before first charge
        SetCollisionRadii(
            Behavior.CoveredCollisionRadius,
            Behavior.CoveredCollisionRadius);
        ConfigureSwordKnockback(
            room,
            EnemyKnockbackMotion.Terrain,
            checksHazards: true);
        QueueRedraw();
    }

    internal void InitializeState()
    {
        if (!InitializationPending) return;
        // enemyStandardUpdate repeats while state 0 retries its child allocation.
        ConsumeNativeStandardInit(_random);
        if (!_createCover(this)) return;
        Visible = true;
        _state = SpinyBeetleState.CoveredWaiting;
    }

    internal void UpdateFrame(Player player)
    {
        if (IsDead || BeginFrame())
            return;
        if (CheckHazards())
            return;

        if (InitializationPending)
        {
            InitializeState();
            return;
        }
        if (!_coverProtects && InCoveredState)
        {
            BeginExposedWait();
            return;
        }

        switch (_state)
        {
            case SpinyBeetleState.CoveredWaiting:
                if (_linkContactPending)
                {
                    _linkContactPending = false;
                    _angle = CardinalAngleToward(player.Position);
                    BeginCharge();
                    return;
                }
                if (_counter2 != 0 && --_counter2 != 0)
                    return;
                if (!IsCenteredWithLink(player.Position))
                    return;

                _angle = CardinalAngleToward(player.Position);
                // the proximity path uniquely refuses to charge upward.
                if (_angle == ObjectAngle.Up || HasTopDownWallOrHole(_angle))
                    return;
                BeginCharge();
                return;

            case SpinyBeetleState.CoveredCharging:
                if (--_counter1 == 0 ||
                    !_movement.MoveUsingAdjacentWalls(
                        _angle,
                        Behavior.SpeedRaw,
                        allowHoles: false,
                        topDown: true))
                {
                    EndCharge();
                    return;
                }
                AdvanceAnimation();
                return;

            case SpinyBeetleState.ExposedWaiting:
                if (--_counter1 == 0)
                {
                    // stateA increments the zero counter before entering B.
                    _counter1 = 1;
                    _state = SpinyBeetleState.ExposedWandering;
                }
                AdvanceAnimation();
                return;

            case SpinyBeetleState.ExposedWandering:
                if (--_counter1 == 0)
                {
                    _counter1 = Behavior.WanderCounter;
                    _angle = _random.Next().Value & 0x1c;
                }
                else
                {
                    _movement.MoveUsingAdjacentWalls(
                        _angle,
                        Behavior.SpeedRaw,
                        allowHoles: false,
                        topDown: false);
                }
                AdvanceAnimation();
                return;
        }
    }

    internal void RegisterLinkContact(Vector2 linkPosition)
    {
        if (_state == SpinyBeetleState.CoveredWaiting &&
            _coverProtects &&
            OverlapsLink(linkPosition))
        {
            _linkContactPending = true;
        }
    }

    internal override bool TakeSwordHit(Vector2 sourcePosition, int damage) =>
        !ProtectedByRock && base.TakeSwordHit(sourcePosition, damage);

    internal override bool TakeBurnHit(int damage) =>
        !ProtectedByRock && base.TakeBurnHit(damage);

    public override void _Draw()
    {
        if (!IsDead && Visible && _parentVisible)
            DrawCurrentAnimation();
    }

    private void BeginCharge()
    {
        _state = SpinyBeetleState.CoveredCharging;
        _counter1 = Behavior.ChargeFrames;
        _parentVisible = true;
        _parentTerrainEffects = true;
        ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex; // objectSetVisiblec3
        QueueRedraw();
    }

    private void EndCharge()
    {
        _state = SpinyBeetleState.CoveredWaiting;
        _counter2 = Behavior.RestFrames;
        _parentVisible = false;
        QueueRedraw();
    }

    private void BeginExposedWait()
    {
        _state = SpinyBeetleState.ExposedWaiting;
        _counter1 = Behavior.RevealFrames;
        _parentVisible = true;
        _parentTerrainEffects = true;
        ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex; // objectSetVisiblec3
        SetCollisionRadii(
            Behavior.ExposedCollisionRadius,
            Behavior.ExposedCollisionRadius);
        QueueRedraw();
    }

    internal override void DetachCover()
    {
        _coverProtects = false;
        _parentVisible = true;
        QueueRedraw();
    }

    private bool IsCenteredWithLink(Vector2 linkPosition)
    {
        Vector2 beetle = OracleObjectMath.ToPixelPosition(Position);
        Vector2 link = OracleObjectMath.ToPixelPosition(linkPosition);
        return Mathf.Abs(link.X - beetle.X) <=
                Behavior.ApproachAxisRadius ||
            Mathf.Abs(link.Y - beetle.Y) <=
                Behavior.ApproachAxisRadius;
    }

    private int CardinalAngleToward(Vector2 target) =>
        (OracleObjectMovement.Shared.RelativeAngle(
            OracleObjectMath.ToPixelPosition(Position),
            OracleObjectMath.ToPixelPosition(target)) + 4) & ObjectAngle.CardinalMask;

    private bool HasTopDownWallOrHole(int angle) =>
        EnemyAdjacentWallResolver.Shared.ProbeTopDown(
            Position,
            angle,
            point =>
                point.X < 0 || point.X >= _room.Width ||
                point.Y < 0 || point.Y >= _room.Height ||
                _room.IsSolid(point) ||
                _room.GetTerrainInfo(point).Hazard == HazardType.Hole)
            .Bitset != 0;

}

internal enum SpinyBeetleState
{
    Uninitialized = 0,
    CoveredWaiting = 8,
    CoveredCharging = 9,
    ExposedWaiting = 10,
    ExposedWandering = 11
}
