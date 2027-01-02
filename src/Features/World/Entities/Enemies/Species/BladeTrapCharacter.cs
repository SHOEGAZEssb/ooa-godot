
namespace Oracles;

/// <summary>ENEMY_BLADE_TRAP $0e:$00-$05: red, center-limited blue/gold, opposing circular and unlimited green.</summary>
internal partial class BladeTrapCharacter : EnemyCharacter, ITerrainShadowSource
{
    int? ITerrainShadowSource.TerrainShadowZHigh => !InitializationPending ? 0 : null;
    internal override bool InitializationPending => State == BladeTrapState.Uninitialized;
    private System.Collections.Generic.IReadOnlyList<EnemyBehaviorValue>? _behaviorSourceCache;
    private System.Collections.Generic.IReadOnlyList<EnemyBehaviorValue> _behavior => _behaviorSourceCache ??= BladeTrapDatabase.For(AssetRoot).Blue;
    private OracleRoomData _room = null!;
    private OracleRandom _random = null!;
    private EnemyTerrainMovement _movement = null!;
    private Action<int> _sound = null!;
    internal ImportedEnemyDefinition Record { get; private set; }
    internal BladeTrapState State { get; private set; }
    internal int Angle { get; private set; }
    internal int SpeedRaw { get; private set; }
    internal int Counter { get; private set; }

    internal void Initialize(ImportedEnemyDefinition record, OracleRoomData room,
        Vector2 position, OracleRandom random, Action<int> sound)
    {
        if (record is not { Id: EnemyId.BladeTrap or EnemyId.FlameTrap, SubId: 0 or 1 or 2 or 3 or 4 or 5 })
            throw new ArgumentException("Trap requires imported $0e or $2b, subtype $00-$05.", nameof(record));
        Record = record;
        _room = room;
        _random = random;
        _sound = sound;
        _movement = new EnemyTerrainMovement(this, room);
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true);
        ZIndex = ObjectDrawPriority.BehindLinkZIndex; // ecom_setSpeedAndState8AndVisible.
        Visible = false;
    }

    private Vector2 _center;
    private int _radius;
    internal void UpdateFrame(Vector2 target, int frameCounter = 0)
    {
        // enemyCode0e handles status $04 (JUST_HIT) through its ordinary AI.
        if (BeginFrame(continueDuringJustHit: true)) return;
        if (InitializationPending) ConsumeNativeStandardInit(_random);
        // enemyCode0e animates before its dispatch, including the waiting and
        // cooldown states. It never calls the common hazard handler.
        AdvanceAnimation();
        if (Record.SubId == 0) { UpdateRed(target); return; }
        if (Record.SubId is 3 or 4)
        {
            // bladeTrap_initCircular packs the center into Y and radius into X.
            if (State == BladeTrapState.Uninitialized)
            {
                Angle = _random.Next().Value & 0x1f;
                int packed = (int)Position.Y;
                _center = new((packed & 15) * 16 + 8, (packed & 0xf0) + 8);
                _radius = (int)Position.X;
                State = BladeTrapState.Circular;
                Visible = true;
            }
            else if ((frameCounter & 1) == 0) Angle = (Angle + (Record.SubId == 3 ? 1 : -1)) & 0x1f;
            var point = _center + MovementCircleArcOffset(_radius, Angle);
            Position = new Vector2(unchecked((byte)(int)point.X),unchecked((byte)(int)point.Y)) + (Position - Position.Floor());
            return;
        }
        switch (State)
        {
            case BladeTrapState.Uninitialized:
                SpeedRaw = _behavior[0].Value;
                State = BladeTrapState.Initializing;
                Visible = true;
                return;
            case BladeTrapState.Initializing:
                State = BladeTrapState.Waiting;
                goto case BladeTrapState.Waiting;
            case BladeTrapState.Waiting:
                if (!CheckAligned(target, Record.SubId == 5 ? BladeTrapDatabase.For(AssetRoot).Green[0].Value : null) || !HasUnobstructedTarget(target)) return;
                var walls = EnemyAdjacentWallResolver.Shared.ProbeTopDown(Position, Angle,
                    point => _room.IsSolidForEnemyMovement(point, holesAreWalls: true));
                if (walls.Bitset != 0) return;
                SpeedRaw = Record.SubId == 5 ? BladeTrapDatabase.For(AssetRoot).Green[1].Value :
                    Record.SubId == 2 ? BladeTrapDatabase.For(AssetRoot).GoldSpeed : _behavior[2].Value;
                State = BladeTrapState.Charging;
                _sound(SoundId.SndUnknown5);
                return;
            case BladeTrapState.Charging:
                bool moved = Move();
                int coordinate = Mathf.FloorToInt((Angle & 8) == 0 ? Position.Y : Position.X);
                int center = _behavior[(Angle & 8) == 0 ? 5 : 4].Value;
                int radius = _behavior[6].Value;
                if (moved && (Record.SubId == 5 || ((coordinate - center + radius) & 0xff) >= radius * 2 + 1)) return;
                Angle ^= 0x10;
                SpeedRaw = Record.SubId == 5 ? BladeTrapDatabase.For(AssetRoot).Green[2].Value : _behavior[3].Value;
                State = BladeTrapState.Retracting;
                _sound(SoundId.SndClink);
                return;
            case BladeTrapState.Retracting:
                if (Move()) return;
                State = BladeTrapState.Cooldown;
                Counter = Record.SubId == 5 ? BladeTrapDatabase.For(AssetRoot).Green[3].Value : _behavior[7].Value;
                return;
            case BladeTrapState.Cooldown:
                if (--Counter == 0) State = BladeTrapState.Waiting;
                return;
        }
    }

    private void UpdateRed(Vector2 target)
    {
        var red = BladeTrapDatabase.For(AssetRoot).Red;
        switch (State)
        {
            case BladeTrapState.Uninitialized:
                RestartAnimation(1); SpeedRaw=1; State=BladeTrapState.Initializing; Visible=true; return;
            case BladeTrapState.Initializing:
                State=BladeTrapState.Waiting; SpeedRaw=red[0].Value; RestartAnimation(1); return;
            case BladeTrapState.Waiting:
                if (!CheckAligned(target,red[1].Value) || !HasUnobstructedTarget(target)) return;
                State=BladeTrapState.Charging; Counter=red[2].Value;
                _sound(SoundId.SndMoveBlock); RestartAnimation(2); return;
            case BladeTrapState.Charging:
                if ((Counter&1) != 0) Move();
                if (--Counter == 0) State=BladeTrapState.Retracting;
                AdvanceAnimation(); return;
            case BladeTrapState.Retracting:
                if (!Move()) { State=BladeTrapState.Waiting; RestartAnimation(1); return; }
                AdvanceAnimation(); return;
            default: throw new InvalidOperationException($"ENEMY$0e:$00: invalid state${(int)State:x2}.");
        }
    }

    internal void PrepareForScreenTransition()
    {
        // bank0._updateEnemiesIfStateIsZero runs enemyStandardUpdate and
        // enemyCode0e's animation/state0 once even while scrolling or text
        // freezes state8+. This includes the ordered var3d RNG draw.
        if (State == BladeTrapState.Uninitialized)
            UpdateFrame(Vector2.Zero);
    }

    private bool Move() => _movement.MoveUsingAdjacentWalls(Angle, SpeedRaw,
        allowHoles: false, topDown: true);

    private bool CheckAligned(Vector2 target,int? alignmentRadius=null)
    {
        int x = Mathf.FloorToInt(Position.X), y = Mathf.FloorToInt(Position.Y);
        int tx = Mathf.FloorToInt(target.X), ty = Mathf.FloorToInt(target.Y);
        int radius = alignmentRadius ?? _behavior[1].Value;
        // bladeTrap_checkLinkAligned prefers a vertical attack when both
        // axes qualify, and compares high bytes with unsigned wrapping.
        if (((tx - x + radius) & 0xff) < radius * 2 + 1)
            Angle = (ty & 0xff) < (y & 0xff) ? ObjectAngle.Up : ObjectAngle.Down;
        else if (((ty - y + radius) & 0xff) < radius * 2 + 1)
            Angle = (tx & 0xff) < (x & 0xff) ? ObjectAngle.Left : ObjectAngle.Right;
        else return false;
        return true;
    }

    private bool HasUnobstructedTarget(Vector2 target)
    {
        Vector2I position = new(Mathf.FloorToInt(Position.X), Mathf.FloorToInt(Position.Y));
        int dx = Mathf.FloorToInt(target.X) - position.X;
        int dy = Mathf.FloorToInt(target.Y) - position.Y;
        if (((dx + 4) & 0xff) < 9 && ((dy + 4) & 0xff) < 9) return false;
        int distance = (Angle & 8) == 0 ? dy : dx;
        int count = Math.Max(1, (Math.Abs(distance) >> 4) & 0x0f);
        Vector2I offset = (Vector2I)OracleObjectMath.CardinalVector(Angle) * 16;
        for (int i = 0; i < count; i++)
        {
            position += offset;
            position = new(position.X & 0xff, position.Y & 0xff);
            // the source reads wRoomCollisions directly, not the quadrant
            // under Link or the trap. Even a partly solid tile blocks sight.
            if (_room.GetTerrainInfo(position).Collision != 0) return false;
        }
        return true;
    }

    internal override bool TakeSwordHit(Vector2 _, int __) => Record.Id != EnemyId.FlameTrap && AcceptArmoredSwordHit(28);
    internal bool TakeSwitchHookHit() => Record.Id != EnemyId.FlameTrap && AcceptArmoredSwordHit(20);
    internal override bool TakeBurnHit(int _) => false;
}

internal enum BladeTrapState
{
    Uninitialized = 0,
    Initializing = 8,
    Circular = 8,
    Waiting = 9,
    Charging = 10,
    Retracting = 11,
    Cooldown = 12
}
