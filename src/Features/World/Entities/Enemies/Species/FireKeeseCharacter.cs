
namespace Oracles;

internal partial class FireKeeseCharacter : EnemyCharacter, ITerrainShadowSource
{
    internal override bool InitializationPending => State == 0;

    private bool _terrainEffectsEnabled;
    int? ITerrainShadowSource.TerrainShadowZHigh => _terrainEffectsEnabled && Record.SubId == 0 ? ZFixed >> 8 : null;
    internal int NativeVisibleFlags => !_terrainEffectsEnabled ? 0 :
        (Visible ? 0x80 : 0) | (Record.SubId == 0 ? 0x40 : 0) | ObjectDrawPriority.ToVisibleBucket(ZIndex);
    internal override void ClearNativeScrollVisibility()
    {
        _terrainEffectsEnabled = false;
        base.ClearNativeScrollVisibility();
    }
    private FireKeeseBehaviorProfile? _behaviorSourceCache;
    private FireKeeseBehaviorProfile _behavior => _behaviorSourceCache ??= FireKeeseBehaviorProfile.For(AssetRoot);
    private OracleRoomData _room = null!;
    private OracleRandom _random = null!;
    private bool _linkHitPending;
    private int _rotation;
    private int _scanPosition;
    private int _stunCounter;
    internal int StunCounter => _stunCounter;
    internal bool HasPendingHit => NativeHitPending;
    internal void ClearSeedStun() => _stunCounter = 0;
    private int _speedZ;
    internal ImportedEnemyDefinition Record { get; private set; }
    internal int State { get; private set; }
    internal int Counter { get; private set; }
    internal int Angle { get; private set; }
    internal int Speed { get; private set; }
    internal int ZFixed { get; private set; }
    internal bool Lit { get; private set; } = true;
    internal int ScanPosition => _scanPosition;
    internal int NativeTurnDirection => _rotation;
    internal Vector2 TorchPosition { get; private set; }
    internal int DamageQuarters => Lit ? _behavior.LitDamage : _behavior.UnlitDamage;
    // enemyCode39 changes the persistent palette on shedding/relighting.
    // updateEnemies flashes palette 5 unless that retained palette is 5,
    // in which case it flashes 2. Unlit Keese must not use the lit damage palette.
    internal int NativePaletteBackup => Lit ? Record.Palette : 1;
    internal int NativeFlameOamFlags => Lit
        ? (DrawsDamagePalette ? Animation.DamagePalette : Animation.BasePalette)
        : DrawsDamagePalette ? Record.Palette : NativePaletteBackup;
    internal override Texture2D CurrentDrawTexture => Lit
        ? base.CurrentDrawTexture
        : Animation.CurrentTextureForPalette(DrawsDamagePalette ? Record.Palette : NativePaletteBackup);
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + new Vector2(0, ZFixed >> 8);

    internal void Initialize(ImportedEnemyDefinition record, OracleRoomData room, Vector2 position, OracleRandom random)
    {
        AssetRoot = record.AssetRoot;
        if (record.SubId is < 0 or > 1 || room.Layout.Length != _behavior.LayoutSize)
            throw new InvalidOperationException($"ENEMY_FIRE_KEESE ${record.Id:x2}:${record.SubId:x2} requires the source subid00/01 and 176-byte room layout.");
        Record = record;
        _linkHitPending = false;
        _room = room;
        _random = random;
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record), paletteVariants: [1], deferNativeInitialization: true,
            animationNativeCursors: EnemyDefinitionDatabase.For(AssetRoot).AnimationCursors(record.Id, record.SubId));
        ConfigureSwordKnockback(room, EnemyKnockbackMotion.ScreenBoundary);
        _terrainEffectsEnabled = false;
        Visible = false;
    }

    internal bool UpdateFrame(Vector2 target, int frameCounter = 0)
    {
        if (IsDead) return false;
        // enemyStandardUpdate consumes one var2a signal. Preserve its Link
        // classification for enemyCode39's fire-shedding branch; other hits
        // return through the same shared JUST_HIT update.
        bool hitLink = NativeHitPending && _linkHitPending;
        if (BeginFrame())
        {
            _linkHitPending = false;
            if (!hitLink || !Lit) return false;
            Lit = false;
            State = 8;
            Speed = _behavior.SeekSpeed;
            RestartAnimation(3);
            return true;
        }
        if (_stunCounter > 0)
        {
            int z = ZFixed;
            Position = EnemyStunMotion.Update(Position, State, frameCounter, ref _stunCounter, ref z, ref _speedZ);
            ZFixed = z;
            QueueRedraw();
            return false;
        }
        if (State >= 11 && CheckNewTorch()) return false;
        if (State >= 11 && Record.SubId == 1) return UpdateGroundFlight(frameCounter);
        switch (State)
        {
            case 0:
                ConsumeNativeStandardInit(_random);
                _terrainEffectsEnabled = true;
                Visible = true;
                if (Record.SubId == 1)
                {
                    State = 11; Counter = _behavior.OrbitFrames;
                    ZIndex = ObjectDrawPriority.FromVisible(0x82);
                    return false;
                }
                var roll = _random.Next();
                Angle = roll.High & _behavior.AngleMask;
                _rotation = (roll.Low & 1) == 0 ? -1 : 1;
                Counter = _behavior.OrbitFrames;
                Speed = _behavior.OrbitSpeed;
                ZFixed = _behavior.InitialZ;
                State = 11;
                ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex; // subid0 initialization: visiblec1.
                RestartAnimation(1);
                return false;
            case 8:
                FindTorch();
                return false;
            case 9:
                bool atTorch = OracleObjectMath.ToPixelPosition(Position) == TorchPosition;
                bool descending = MoveToGround();
                if (!atTorch)
                {
                    Angle = OracleObjectMovement.Shared.RelativeAngle(Position, TorchPosition);
                    Move(Speed, Angle);
                    AdvanceAnimation();
                }
                else if (!descending)
                {
                    State = 10;
                    Counter = _behavior.RelightFrames;
                    RestartAnimation(2);
                }
                return false;
            case 10:
                if (--Counter == 0)
                {
                    Angle = (Angle + 16) & _behavior.AngleMask;
                    State = Record.SubId == 1 ? 12 : 13;
                    if (Record.SubId == 1) Counter = 120;
                    RestartAnimation(1);
                }
                else if (Counter == _behavior.RelightMidpoint)
                {
                    Lit = true;
                    RestartAnimation(0);
                }
                return false;
            case 11:
                int dy = (OracleObjectPosition.HighByte(target.Y) - OracleObjectPosition.HighByte(Position.Y) + _behavior.CloseRange) & 255;
                int dx = (OracleObjectPosition.HighByte(target.X) - OracleObjectPosition.HighByte(Position.X) + _behavior.CloseRange) & 255;
                if (dy <= _behavior.CloseRange * 2 && dx <= _behavior.CloseRange * 2)
                {
                    State = 12;
                    Counter = _behavior.DiveFrames;
                    Speed = _behavior.DiveSpeed;
                }
                if (--Counter == 0)
                {
                    Counter = _behavior.OrbitFrames;
                    Angle = (Angle + _rotation) & _behavior.AngleMask;
                }
                Move(Speed, Angle);
                if (OracleObjectPosition.HighByte(Position.X) >= _behavior.RoomWidth ||
                    OracleObjectPosition.HighByte(Position.Y) >= _behavior.LayoutSize)
                    Move(_behavior.CorrectionSpeed, OracleObjectMovement.Shared.RelativeAngle(Position,
                        new Vector2(_behavior.CenterX, _behavior.CenterY)));
                break;
            case 12:
                if (--Counter == 0) { State = 13; break; }
                ZFixed = unchecked((short)(ZFixed + _behavior.ZOffsets[Counter >> 4]));
                int toward = OracleObjectMovement.Shared.RelativeAngle(Position, target);
                if ((Counter & 3) == 0 && Angle != toward)
                    Angle = (Angle + (((Angle - toward) & ObjectAngle.Mask) < 16 ? -1 : 1)) & ObjectAngle.Mask;
                BounceAndMove();
                break;
            case 13:
                ZFixed = unchecked((short)(ZFixed - _behavior.RiseStep));
                if (ZFixed >= _behavior.InitialZ) BounceAndMove();
                else
                {
                    State = 11;
                    Speed = _behavior.OrbitSpeed;
                    Counter = _behavior.OrbitFrames;
                }
                break;
        }
        AdvanceAnimation();
        QueueRedraw();
        return false;
    }

    private bool UpdateGroundFlight(int frameCounter)
    {
        switch (State)
        {
            case 11:
                if (--Counter != 0) return false;
                State = 12;
                Speed = _behavior.SeekSpeed;
                var roll = _random.Next();
                Angle = roll.High & _behavior.AngleMask;
                Counter = 0xc0 + (roll.Low & 0x3f);
                RestartAnimation(Lit ? 1 : 3);
                AdvanceAnimation();
                return Lit;
            case 12:
                BounceAndMove();
                AdvanceAnimation();
                if ((frameCounter & 1) != 0) return false;
                if (--Counter == 0) { State = 13; return false; }
                var direction = _random.Next();
                if ((direction.High & 0x0f) == 0) Angle = direction.Low & _behavior.AngleMask;
                return false;
            case 13:
                if (Counter < 0x68) BounceAndMove();
                int index = Counter >> 4;
                if ((Counter & 0x0f) == 0) Speed = _behavior.GroundFlightSpeeds[index];
                if ((frameCounter & _behavior.GroundFlightFrequencies[index]) == 0) AdvanceAnimation();
                if (++Counter == 0x7f)
                {
                    State = 11;
                    RestartAnimation(Lit ? 0 : 2);
                    Counter = 0x20 + (_random.Next().Value & 0x7f);
                }
                return false;
            default: throw new InvalidOperationException($"Unexpected ground Fire Keese state {State}.");
        }
    }

    private void Move(int speed, int angle)
    {
        var velocity = MovementVelocity(speed, angle);
        Position = OracleObjectPosition.FromPixels(Position).Add(velocity.YFixed, velocity.XFixed).PrecisePosition;
    }
    private void BounceAndMove()
    {
        Angle = EnemyAdjacentWallResolver.Shared.BounceAngle(Position, Angle,
            point => point.X < 0 || point.Y < 0 || point.X >= _room.Width || point.Y >= _room.Height);
        Move(Speed, Angle);
    }
    private bool MoveToGround()
    {
        if ((ZFixed >> 8) >= _behavior.GroundHigh) return false;
        ZFixed += _behavior.GroundStep;
        return true;
    }
    private void FindTorch()
    {
        int current = (OracleObjectPosition.HighByte(Position.Y) & 0xf0) | (OracleObjectPosition.HighByte(Position.X) >> 4);
        int distance = 255;
        int closest = -1;
        for (int tile = 0; tile < _behavior.LayoutSize; tile++)
        {
            if (_room.Layout[tile] != _behavior.TorchTile) continue;
            int candidate = Math.Abs((tile >> 4) - (current >> 4)) + Math.Abs((tile & 15) - (current & 15));
            if (candidate > distance) continue; // equal distance selects the later source tile.
            distance = candidate;
            closest = tile;
        }
        if (closest < 0) { State = Record.SubId == 1 ? 12 : 13; if (Record.SubId == 1) Counter = 120; return; }
        TorchPosition = new Vector2((closest & 15) * 16 + 8, (closest >> 4) * 16 + 8);
        State = 9;
        Speed = _behavior.SeekSpeed;
        RestartAnimation(3);
    }
    private bool CheckNewTorch()
    {
        if (Lit) return false;
        for (int i = 0; i < _behavior.ScanTiles; i++)
        {
            if (_room.Layout[_scanPosition++] != _behavior.TorchTile) continue;
            _scanPosition = 0;
            State = 8;
            Speed = _behavior.SeekSpeed;
            return true;
        }
        if (_scanPosition == _behavior.LayoutSize) _scanPosition = 0;
        return false;
    }
    internal void NotifyLinkCollision() { _linkHitPending = true; DeferNativeHitStatus(); }
    internal void NotifyOtherCollision() { _linkHitPending = false; DeferNativeHitStatus(); }
    internal bool BeginPegasusHit()
    {
        if (!CollisionEnabled || InvincibilityCounter != 0) return false;
        _stunCounter = 240;
        InvincibilityCounter = -16;
        return true;
    }
    internal override bool TakeSwordHit(Vector2 origin, int damage)
    {
        if (!base.TakeSwordHit(origin, damage)) return false;
        NotifyOtherCollision();
        return true;
    }
}
