namespace Oracles;

// object_code/common/enemies/butterfly.s: enemyCode37 never enters combat.
internal sealed partial class ButterflyCharacter : EnemyCharacter
{
    private const int Spring = 0x00;
    private const int ScreenBoundary = 0xff;
    private readonly OracleRoomData _room;
    private readonly OracleRandom _random;
    private bool _flying;

    internal int Angle { get; private set; }
    internal override bool InitializationPending => !_flying && !IsDead;
    internal override bool CollisionEnabled => false;

    internal ButterflyCharacter(ImportedEnemyDefinition record, OracleRoomData room, Vector2 position, OracleRandom random)
    {
        _room = room;
        _random = random;
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record), positionedOam: true, deferNativeInitialization: true);
        Visible = false;
    }

    internal void InitializeState(OracleRuntimeState memory)
    {
        ConsumeNativeStandardInit(_random); // shared native properties and var3d before the spring check.
        if (memory.Game == OracleGame.Seasons && memory.ReadField("wRoomStateModifier") != Spring)
        {
            Finish();
            return;
        }
        Angle = _random.Next().Value & ObjectAngle.Mask;
        _flying = true;
        ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex;
        Visible = true;
    }

    internal void UpdateFlight()
    {
        // ecom_randomBitwiseAndBCE uses H for the turn check and L for the new angle.
        var roll = _random.Next();
        if ((roll.High & ObjectAngle.Mask) == 0)
            Angle = roll.Low & ObjectAngle.Mask;
        Position = ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position), ObjectSpeed.Speed40, Angle).PrecisePosition;
        Angle = EnemyAdjacentWallResolver.Shared.BounceAngle(Position, Angle, AtBoundary);
        AdvanceAnimation();
    }

    private bool AtBoundary(Vector2I point) => _room.GetTerrainInfo(point).Collision == ScreenBoundary;
}
