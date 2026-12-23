namespace Oracles;

internal sealed partial class DodongoCharacter : CarryableBossCharacter
{
    private const int DropGravity = 0x20;
    private readonly DodongoData _data;
    private readonly RoomEntityManager _world;
    private readonly OracleRoomData _room;
    private bool _collision, _dying;
    private int _slimming, _lastLinkDirection, _attackIndex, _speed, _speedZ;
    internal override bool Grabbable => State == 13;
    internal override int Weight => 2;
    internal int Angle { get; private set; }
    internal int Direction { get; private set; }
    internal int Counter { get; private set; }
    internal int Counter2 { get; private set; }
    internal int Lives { get; private set; }

    internal override bool InitializationPending => State == 0;
    internal override bool CollisionEnabled => _collision && Health > 0 && base.CollisionEnabled;

    internal DodongoCharacter(ImportedEnemyDefinition record, Vector2 position, RoomEntityManager world,
        OracleRoomData room, DodongoData data)
    {
        _world = world;
        _room = room;
        _data = data;
        AssetRoot = record.AssetRoot;
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record), paletteOverrides: data.Palette, positionedOam: true, deferNativeInitialization: true);
        Visible = false;
        Name = "Dodongo";
    }

    internal override bool TakeSwordHit(Vector2 origin, int damage) => false;
    internal override bool TakeBurnHit(int damage) => false;

    internal override void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns, Action publish, Action drop)
    {
        if (IsDead) return;
        // enemyCode79 ignores JUST_HIT and KNOCKBACK statuses; the native
        // reserved ITEM $16 can hit its related Dodongo on every flight update.
        // updateEnemies decrements invincibility after the handler, including
        // the first spike contact and the last frozen state-$0c visit.
        try
        {
            if (!BeginFrame(advanceInvincibility: false, continueDuringHitAndKnockback: true))
                AdvanceState(frame, spawns, publish, drop);
        }
        finally { AdvanceInvincibilityCounter(); }
    }

    private void AdvanceState(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns, Action publish, Action drop)
    {
        if (State == 0) ConsumeNativeStandardInit(_world.Random);
        if (Health == 0)
        {
            Counter = AdvanceBossDeath(_world, SeasonsEnemyId.Dodongo, ref _dying, Counter, spawns);
            return;
        }
        Vector2 link = frame.Player.EnemyContactPosition;
        Vector2 target = frame.EnemyTarget ?? link;
        switch (State)
        {
            case 0:
                if (!TrySpawnNativePart(new BossShadowSpawn(() => Position, () => ZFixed >> 8, () => !IsDead, 2, 8), spawns)) return;
                _world.RuntimeState.SetField("wEnemyIDToLoadExtraGfx", SeasonsEnemyId.Dodongo);
                _world.InitializeBossRoom();
                Lives = 4;
                RestartAnimation(4);
                State = 8;
                _collision = Visible = true;
                ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex;
                return;
            case 2:
                UpdateGrabbed(frame, drop);
                return;
            case 8:
                if (_world.RuntimeState.ReadField("wcc93") != 0) return;
                State = 9;
                _world.SetNativeActiveMusic(SoundId.MusBoss);
                _world.OnSoundRequested(SoundId.MusBoss);
                goto case 9;
            case 9:
                Angle = (OracleObjectMovement.Shared.RelativeAngle(Position, target) + 4) & 0x18;
                if (!CanWalk())
                {
                    Angle = _world.Random.NextCardinalAngle();
                    if (!CanWalk()) return;
                }
                State = 10;
                _speed = ObjectSpeed.Speed40;
                Counter = _data.WalkWaits[_world.Random.Next().Value & 7];
                Direction = Angle >> 1;
                RestartAnimation(Direction);
                int radius = (Angle & 8) >> 2;
                SetCollisionRadii(_data.Radii[radius + 1], _data.Radii[radius]);
                return;
            case 10:
                int range = Stomp(frame.Counter);
                if (--Counter == 0)
                {
                    Vector2 delta = link.Floor() - Position.Floor();
                    // objectCheckCenteredWithLink uses B, left by the preceding stomp routine.
                    bool linedUp = (byte)((int)delta.X + range) <= 2 * range || (byte)((int)delta.Y + range) <= 2 * range;
                    if (linedUp && (byte)(Angle - OracleObjectMovement.Shared.RelativeAngle(Position, target) + 4) < 9)
                        BeginAttack();
                    else ResetMovement();
                    return;
                }
                if (Counter2 > 0 && --Counter2 > 0) { DoubleAnimate(); return; }
                if (!CanWalk()) { ResetMovement(); return; }
                Move();
                if (_speed != ObjectSpeed.Speed40) AdvanceAnimation();
                AdvanceAnimation();
                return;
            case 11:
                if (AnimationParameter == 1)
                {
                    Vector2 mouth = Position.Floor() + _data.Mouth[Angle >> 3];
                    foreach (var slot in _world.EntityAdapters<BombRoomEntity>().Where(b => !b.Finished).OrderBy(_world.DynamicItemSlotOf).Take(2))
                    {
                        if (!slot.Bomb.TryEatThrownBomb(mouth)) continue;
                        _slimming = 0;
                        State = 13;
                        _collision = false;
                        Counter2 = 120;
                        RestartAnimation(Direction + 2);
                        _world.OnSoundRequested(SoundId.SndDodongoEat);
                        return;
                    }
                }
                if (AnimationParameter == 0xff) { ResetMovement(); return; }
                if (AnimationParameter == 2)
                {
                    Animation.ConsumeParameter();
                    TrySpawnNativePart(new DodongoFireballSpawn(Position.Floor(), Angle), spawns);
                    _world.OnSoundRequested(SoundId.SndBeam2);
                }
                AdvanceAnimation();
                return;
            case 12:
                if (InvincibilityCounter != 0 || Counter2 > 0 && --Counter2 > 0) return;
                if (Counter == 30)
                {
                    _speed = ObjectSpeed.Speed140;
                    Angle ^= 16;
                    Direction = Angle >> 1;
                    RestartAnimation(Direction);
                }
                Stomp(frame.Counter);
                if (--Counter == 0)
                {
                    if (!InSpikes()) { ResetMovement(); return; }
                    Counter = 10;
                }
                Move();
                DoubleAnimate();
                return;
            case 13:
                publish();
                if (Player.EnemyCollisionOverlaps(link, CollisionBounds))
                    frame.Player.AdvanceInteractionVelocity(ObjectSpeed.Speed100, OracleObjectMovement.Shared.RelativeAngle(Position, link));
                if (--Counter2 != 0) return;
                if (SlimmedDown()) ResetMovement();
                else RestartAnimation(Direction + 2 + (_slimming & 1));
                return;
            default: throw new InvalidOperationException($"dodongo.s: ENEMY $79 state ${State:x2}.");
        }
    }

    private bool CanWalk() => _room.GetMetatile((Position.Floor() + _data.WalkProbes[Angle >> 3]).PosMod(256)) is 0xa4 or >= 2 and <= 4;
    private bool InSpikes() => ZFixed >= 0 && _room.GetMetatile((Position.Floor() + Vector2.Down * 5).PosMod(256)) == 0x60;
    private void Move() => Position = ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position), _speed, Angle).PrecisePosition;
    private void DoubleAnimate() { AdvanceAnimation(); AdvanceAnimation(); }
    private int Stomp(int frame)
    {
        int mask = _speed == ObjectSpeed.Speed40 ? 31 : 15;
        if ((frame & mask) == 0) _world.OnSoundRequested(SoundId.SndScentSeed);
        return mask;
    }
    private void ResetMovement()
    {
        State = 9;
        _collision = true;
        Counter = Counter2 = 0;
        RestartAnimation(Direction);
    }
    private void BeginAttack()
    {
        _attackIndex = (_attackIndex + 1) & 15;
        if ((_data.Attacks[_attackIndex >> 3] & (1 << (_attackIndex & 7))) == 0)
        {
            _speed = ObjectSpeed.Speed140;
            Counter2 = 45;
            Counter = 128;
            return;
        }
        State = 11;
        RestartAnimation(Direction + 1);
        _world.OnSoundRequested(SoundId.SndDodongoOpenMouth);
    }
    private bool SlimmedDown()
    {
        _slimming = (_slimming + 1) & 255;
        if (_slimming == 17) return true;
        Counter2 = _slimming < 7 ? _data.Slimming[_slimming] : 8;
        return false;
    }
    internal override void Release(int angle) { Angle = angle; base.Release(angle); }
    private void UpdateGrabbed(RoomEntityFrame frame, Action drop)
    {
        int facing = CarriedObjectMotion.DirectionIndex(frame.Player.FacingVector) * 4;
        switch (Substate)
        {
            case 0:
                Substate = 1;
                _world.RuntimeState.SetField("wLinkGrabState2", 0x20);
                _lastLinkDirection = facing;
                _collision = false;
                Counter2 = 1;
                _slimming = 255;
                ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex;
                return;
            case 1:
                if (--Counter2 == 0 && SlimmedDown())
                {
                    drop();
                    Land();
                    Counter = 60;
                    _collision = true;
                    RestartAnimation(Direction);
                    return;
                }
                Direction = (Direction + facing - _lastLinkDirection) & 12;
                _lastLinkDirection = facing;
                RestartAnimation(Direction + 2 + (_slimming & 1));
                if ((frame.Counter & 3) != 0)
                    _world.RuntimeState.SetField("wLinkImmobilized", (byte)(_world.RuntimeState.ReadField("wLinkImmobilized") | 0x20));
                return;
            case 2:
                if (!_collision) { _collision = true; RestartAnimation(Direction + 2); }
                if (!InSpikes()) return;
                break;
            case 3:
                if (!UpdateHeight(ref _speedZ, DropGravity)) return;
                if (!InSpikes()) { ResetMovement(); return; }
                break;
            default: throw new InvalidOperationException($"dodongo.s: grab substate ${Substate:x2}.");
        }
        InvincibilityCounter = 0x30;
        _world.OnSoundRequested(SoundId.SndBossDamage);
        if (--Lives == 0) { Health = 0; _collision = false; }
        State = 12;
        Counter2 = 4;
        Counter = 30;
        if ((Angle & 0x80) != 0) Angle = (Direction * 2) ^ 16;
        ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex;
    }
}
