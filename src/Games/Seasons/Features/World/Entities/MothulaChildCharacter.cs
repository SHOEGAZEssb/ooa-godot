namespace Oracles;

internal sealed partial class MothulaChildCharacter : EnemyCharacter
{
    private readonly MothulaChildSpawn _birth;
    private readonly RoomEntityManager _world;
    private readonly PoisonMothData _data;
    private int _angle, _turnWait, _seek, _state;
    private const int SeekFrames = 60, TurnInterval = 4;
    internal override bool InitializationPending => _state == 0;
    internal int NativeSubid => _birth.Angle < 0 ? 0x80 | (_birth.LowHealth ? 1 : 0) : 0;
    internal override bool CollisionEnabled => _state == 9 && base.CollisionEnabled;

    internal MothulaChildCharacter(MothulaChildSpawn birth, RoomEntityManager world, PoisonMothData data, OracleRoomData room)
    {
        _birth = birth;
        _world = world;
        _data = data;
        var record = EnemyDefinitionDatabase.For(world.AssetRoot).Get(SeasonsEnemyId.MothulaChild);
        InitializeEnemy(birth.Position, EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization:true);
        ConfigureSwordKnockback(room, EnemyKnockbackMotion.ScreenBoundary, nativeSpeed: () => ObjectSpeed.Speed1c0);
        Visible = false;
        _angle = birth.Angle;
    }

    internal void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (IsDead || BeginFrame()) return;
        if (_state == 0)
        {
            ConsumeNativeStandardInit(_world.Random);
            _state = 1;
            if (_angle >= 0)
            {
                _state = 8;
                Visible = true;
                ZIndex = ObjectDrawPriority.FromVisible(0xc2);
                return;
            }
        }
        if (_state == 1)
        {
            int count = _birth.LowHealth ? 6 : 4;
            if (!_world.CanAllocateEnemies(count)) return;
            int first = _birth.LowHealth ? 4 : 0;
            Vector2 origin = Position.Floor() + Vector2.Down * _birth.ZHigh;
            for (int i = 0; i < count; i++)
                TrySpawnNativeEnemy(new MothulaChildSpawn(origin, 0, false, _data.Children[first+i]), spawns);
            Finish();
            return;
        }
        if (_state == 8)
        {
            _state = 9;
            _turnWait = TurnInterval;
            _seek = SeekFrames;
            SetAnimation(((_angle + 2) & 31) >> 2);
            ZIndex = ObjectDrawPriority.FromVisible(0x82);
            return;
        }
        if (_seek > 0 && --_seek != 0 && --_turnWait == 0)
        {
            _turnWait = TurnInterval;
            var target = frame.LinkTarget ?? frame.Player.EnemyContactPosition;
            _angle = OracleObjectMath.NudgeAngleTowards(_angle, OracleObjectMovement.Shared.RelativeAngle(Position, target));
            SetAnimation(((_angle + 2) & 31) >> 2);
        }
        Position = ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position), ObjectSpeed.Speed1c0, _angle).PrecisePosition;
        if (Position.Y >= 0xb8 || Position.X >= 0xf8) { Finish(); return; }
        AdvanceAnimation();
    }
}

internal sealed record MothulaChildSpawn(Vector2 Position, int ZHigh, bool LowHealth, int Angle = -1) : EnemySlotSpawn;
