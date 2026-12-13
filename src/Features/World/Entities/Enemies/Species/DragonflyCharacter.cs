namespace Oracles;

// object_code/common/enemies/dragonfly.s: enemyCode53 ignores combat status.
internal sealed partial class DragonflyCharacter : EnemyCharacter, ITerrainShadowSource
{
    private const int FlightZ = -8;
    private const int BurstUpdates = 3, BrakingUpdates = 12;
    private const int GlideBaseUpdates = 0x18, GlideMask = 0x07;
    private const int RestBaseUpdates = 0x20, RestMask = 0x7f;
    private const int AngleVariationMask = 0x06;
    private const int LowerHalf = 1, RightHalf = 2;
    private const int FaceLeft = 0, FaceRight = 1;
    private const int ScreenBoundary = 0xff;
    private readonly OracleRoomData _room;
    private readonly OracleRandom _random;

    internal DragonflyState State { get; private set; }
    internal int Counter { get; set; }
    internal int Angle { get; private set; }
    internal int Speed { get; private set; }
    internal override bool InitializationPending => !IsDead && State == DragonflyState.Uninitialized;
    internal override bool CollisionEnabled => false;
    int? ITerrainShadowSource.TerrainShadowZHigh => FlightZ;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + new Vector2(0, FlightZ);

    internal DragonflyCharacter(ImportedEnemyDefinition record, OracleRoomData room, Vector2 position, OracleRandom random)
    {
        _room = room;
        _random = random;
        // State zero replaces both OAM flag bytes with the subid.
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record) with { Palette = record.SubId },
            positionedOam: true);
        Visible = false;
    }

    internal void InitializeState(bool active)
    {
        if (!InitializationPending) return;
        _random.Next(); // enemyStandardUpdate writes var3d before the seasonal check.
        if (!active) { Finish(); return; }
        State = DragonflyState.Choosing;
        ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex;
        Visible = true;
    }

    internal void UpdateFlight()
    {
        switch (State)
        {
            case DragonflyState.Choosing:
                int quadrant = (Position.Y >= OracleRoomData.ViewportHeight / 2 ? LowerHalf : 0) |
                    (Position.X >= OracleRoomData.ViewportWidth / 2 ? RightHalf : 0);
                int variation = _random.Next().Value & AngleVariationMask;
                Angle = (CommonEnemyBehavior.Shared.DragonflyAngles[quadrant].Value + variation) & ObjectAngle.Mask;
                Speed = ObjectSpeed.Speed200;
                Counter = BurstUpdates;
                State = DragonflyState.Burst;
                if (Angle is not (ObjectAngle.Up or ObjectAngle.Down))
                    RestartAnimation(Angle < ObjectAngle.Down ? FaceRight : FaceLeft);
                return;
            case DragonflyState.Burst:
                if (!TryMove() || --Counter == 0)
                {
                    State = DragonflyState.Braking;
                    Counter = BrakingUpdates;
                }
                break;
            case DragonflyState.Braking:
                if (!TryMove() || --Counter == 0)
                {
                    State = DragonflyState.Gliding;
                    Counter = GlideBaseUpdates + (_random.Next().Value & GlideMask);
                }
                else if ((Counter & 1) != 0)
                    Speed -= ObjectSpeed.Speed20;
                break;
            case DragonflyState.Gliding:
                if (!TryMove() || --Counter == 0)
                {
                    State = DragonflyState.Resting;
                    Counter = RestBaseUpdates + (_random.Next().Value & RestMask);
                }
                break;
            case DragonflyState.Resting:
                if (--Counter == 0) State = DragonflyState.Choosing;
                break;
            default:
                throw new InvalidOperationException($"dragonfly.s: ENEMY $53 unexpected flight state ${(int)State:x2}.");
        }
        AdvanceAnimation();
    }

    private bool TryMove()
    {
        // dragonfly_applySpeed probes before moving. Any boundary ends this phase.
        if (EnemyAdjacentWallResolver.Shared.Probe(Position, Angle, AtBoundary).Bitset != 0) return false;
        Position = ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position), Speed, Angle).PrecisePosition;
        return true;
    }

    private bool AtBoundary(Vector2I point) => _room.GetTerrainInfo(point).Collision == ScreenBoundary;
}

internal enum DragonflyState { Uninitialized, Choosing, Burst, Braking, Gliding, Resting }
