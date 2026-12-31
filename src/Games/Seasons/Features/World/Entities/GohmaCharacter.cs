namespace Oracles;

// ENEMY $7b. Eye, body and claw have independent hit tests and slot order.
internal sealed partial class GohmaCharacter : EnemyCharacter
{
    internal const int Eye = 1, Body = 2, Claw = 3;
    private const int CheckFrames = 30, DropRange = 40, LandingWait = 60, InitialBlink = 45,
        Closed = 2, Open = 6, Lunge = 9, Slam = 10, SpawnGel = 11, ClawIdle = 13, ClawBlock = 14,
        ClawLunge = 15, ClawGrab = 16, ClawDeath = 17, MaxGels = 5, SecondHealth = 10;
    private enum Phase { Spawn, Shadow, Track, Fall, Land, Wait, Walk, Rush, Recover, Throw, SpawnGels }
    private readonly RoomEntityManager _world;
    private readonly OracleRoomData _room;
    private readonly DancingDragonData _data;
    private readonly GohmaCharacter? _parent;
    private GohmaCharacter? _claw;
    private Phase _phase;
    private bool _collision, _dying, _deathReady, _lostClaw, _grabbing;
    private int _wait, _cooldown, _angle, _z, _speedZ, _blink, _eye = Closed, _block;
    internal int Children { get; set; }
    internal DancingDragonData Data => _data;
    internal bool ClawDiedWithPuff { get; private set; }
    internal int Counter => _wait;
    internal int SubId { get; }
    internal int ZHigh => _z >> 8;
    internal int ZFixed => _z;
    internal int? EyeNativeState => SubId != Eye || _deathReady ? null : _phase switch
    {
        Phase.Spawn => 0, Phase.Shadow => 8, Phase.Track => 9, Phase.Fall => 10, Phase.Land => 11,
        _ => _lostClaw ? 13 : 12
    };
    internal int EyeNativeSubstate => _phase switch
    {
        Phase.Walk => 1, Phase.Rush or Phase.SpawnGels => 2,
        Phase.Recover => 3, Phase.Throw => 4, _ => 0
    };
    internal int EyeNativeAngle => _angle;
    internal int Mode { get; private set; }
    internal override bool InitializationPending => _phase == Phase.Spawn;
    internal override bool CollisionEnabled => _collision && Health > 0 &&
        (SubId == Body ? !IsDead : base.CollisionEnabled);
    protected override bool DrawsAnimation => SubId != Body && base.DrawsAnimation;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + Vector2.Down * ZHigh;

    internal GohmaCharacter(Vector2 position, RoomEntityManager world, OracleRoomData room, DancingDragonData data,
        int subId = Eye, GohmaCharacter? parent = null)
    {
        _world = world;
        _room = room;
        _data = data;
        SubId = subId;
        _parent = parent;
        Mode = subId == Eye ? EnemyCollisionMode.GohmaEye :
            subId == Body ? EnemyCollisionMode.GohmaBody : EnemyCollisionMode.GohmaClaw;
        var definition = EnemyDefinitionDatabase.For(world.AssetRoot).Get(SeasonsEnemyId.Gohma, subId);
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(definition), positionedOam: true, deferNativeInitialization: true);
        ZIndex = ObjectDrawPriority.FromVisible(0x81);
        Visible = false;
    }

    protected override void CompleteKnockbackDeath() => _deathReady = true;
    internal override bool TakeSwordHit(Vector2 origin, int damage)
    {
        if (SubId == Body || !TakeDeferredNoKnockbackHit(origin, damage)) return false;
        if (_claw is { IsDead: false }) _claw.InvincibilityCounter = InvincibilityCounter;
        return true;
    }
    internal override bool TakeBurnHit(int damage) => false;

    internal static MultipartBossSpawner Spawner(Vector2 position, RoomEntityManager world, OracleRoomData room,
        DancingDragonData data, EnemyCombatSourceDescriptor source) => new(world, source, 3, unusedParentEnabled =>
    {
        var eye = new GohmaCharacter(position, world, room, data);
        world.TryAllocateEnemy(_ => new GohmaRoomEntity(eye, source with { SubId = Eye }, world));
        for (int sub = Body; sub <= Claw; sub++)
        {
            // gohma_state_spawner copies position only to the eye.
            var child = new GohmaCharacter(Vector2.Zero, world, room, data, sub, eye);
            if (sub == Claw) eye._claw = child;
            world.TryAllocateEnemy(_ => new GohmaRoomEntity(child, source with { SubId = sub,
                ObjectFlags = EnemyCombatSourceDescriptor.Uncounted }, world));
        }
    }, allocateOnInitialize: true);

    internal void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (IsDead || BeginFrame(continueDuringHitAndKnockback: true) && !_deathReady) return;
        if (_phase == Phase.Spawn)
        {
            ConsumeNativeStandardInit(_world.Random);
            _phase = Phase.Shadow;
            return;
        }
        if (_parent != null)
        {
            if (_parent.Health == 0 || _parent.IsDead) { Release(frame.Player); Finish(); return; }
            if (SubId == Body)
            {
                _collision = true;
                CopyParentPosition(_parent, Vector2.Up);
            }
            else UpdateClaw(frame, _parent, spawns);
            return;
        }
        if (_deathReady)
        {
            if (!_dying)
                foreach (var gel in _world.Entities<GohmaGelCharacter>())
                    if (gel.IsOwnedBy(this)) gel.KillForBossDeath();
            _wait = AdvanceBossDeath(_world, SeasonsEnemyId.Gohma, ref _dying, _wait, spawns);
            return;
        }
        var link = frame.Player.Position;
        switch (_phase)
        {
            case Phase.Shadow:
                if (!TrySpawnNativePart(new BossShadowSpawn(this, () => ZHigh, () => !IsDead, 2, 8), spawns)) return;
                _phase = Phase.Track;
                _wait = CheckFrames;
                AboveScreen();
                return;
            case Phase.Track:
                if (--_wait == 0)
                {
                    _wait = CheckFrames;
                    var distance = (link.Floor() - Position.Floor()).Abs();
                    if (distance.X + distance.Y < DropRange)
                    {
                        _phase = Phase.Fall;
                        Visible = true;
                        AboveScreen();
                    }
                }
                _angle = (OracleObjectMovement.Shared.RelativeAngle(Position, link) + 4) & 0x18;
                Move(Speed);
                Position = new(Math.Clamp(Position.X, 0x20, 0xd0), Position.Y);
                return;
            case Phase.Fall:
                if (!OracleObjectMath.UpdateSpeedZ(ref _z, ref _speedZ, 16))
                {
                    if (ZHigh >= -7) RestartAnimation(Closed);
                    QueueRedraw();
                    return;
                }
                _phase = Phase.Land;
                _wait = LandingWait;
                ZIndex = ObjectDrawPriority.FromVisible(0x83);
                _world.SetNativeActiveMusic(SoundId.MusBoss);
                _world.OnSoundRequested(SoundId.MusBoss);
                _world.OnSoundRequested(SoundId.SndStrongPound);
                _world.BeginScreenShake(40);
                return;
            case Phase.Land:
                if (--_wait != 0) return;
                _phase = Phase.Wait;
                _blink = InitialBlink;
                _wait = 1;
                return;
        }
        UpdateEye(link);
        switch (_phase)
        {
            case Phase.Wait:
                if (!_lostClaw && --_wait != 0) return;
                if (_lostClaw && (_world.Random.Next().Value & 3) == 0 && Children < MaxGels)
                {
                    _phase = Phase.SpawnGels;
                    _wait = 1;
                    RestartAnimation(SpawnGel);
                    return;
                }
                StartWalk(link);
                break;
            case Phase.Walk:
                AdvanceAnimation();
                if (_cooldown != 0) _cooldown--;
                var delta = link.Floor() - Position.Floor();
                if (!_lostClaw && _cooldown == 0 && delta.Y is >= 0 and < 40 && delta.X is >= -24 and <= 12)
                {
                    _phase = Phase.Rush;
                    _wait = 31;
                    RestartAnimation(Lunge);
                    return;
                }
                int index = _angle >> 2;
                if (_room.GetTerrainInfo(Position.Floor() + Offset(_data.Offsets, index)).Collision != 0)
                    _angle ^= ObjectAngle.HalfTurn;
                Step(frame, Speed);
                if (--_wait != 0) return;
                _phase = Phase.Wait;
                _wait = _data.Pauses[_world.Random.Next().Value & 7];
                break;
            case Phase.Rush:
                AdvanceAnimation();
                if (AnimationParameter == 0xff)
                {
                    _phase = Phase.Recover;
                    _wait = 20;
                }
                else if ((AnimationParameter & 0x7f) != 0 && _wait > 0 && --_wait > 0)
                {
                    if (_wait == 30)
                    {
                        float dx = link.X - _claw!.Position.X;
                        _angle = ObjectAngle.Down + (dx > 6 ? -2 : dx < -6 ? 2 : 0);
                        _world.OnSoundRequested(SoundId.SndBeam2);
                    }
                    if (_wait == 15) _angle ^= ObjectAngle.HalfTurn;
                    Step(frame, ObjectSpeed.Speed300);
                }
                break;
            case Phase.Recover:
                if (_claw!._grabbing) { _phase = Phase.Throw; RestartAnimation(Slam); }
                else if (--_wait == 0) { _phase = Phase.Wait; _wait = 1; _cooldown = 40; _eye = Closed; }
                break;
            case Phase.Throw:
                AdvanceAnimation();
                if ((AnimationParameter & 0x80) != 0) { _phase = Phase.Wait; _wait = 60; _eye = Closed; }
                break;
            case Phase.SpawnGels:
                // state $0d: INC precedes RES 7 and DEC. $80 skips the timer, $01 advances it.
                byte next = unchecked((byte)(AnimationParameter + 1));
                if (next == 0) { StartWalk(link); return; }
                if ((next & 0x7f) != 1 && --_wait == 0)
                {
                    _wait = 7;
                    if (Children < MaxGels)
                    {
                        int variant = _world.Random.Next().Value & 3;
                        if (_world.TryAllocateEnemy(_ => new GohmaGelRoomEntity(
                            new(this, _world, _room, variant), variant, _world)) != null)
                        {
                            Children++;
                            _world.OnSoundRequested(SoundId.SndGohmaSpawnGel);
                        }
                    }
                }
                AdvanceAnimation();
                break;
        }
    }

    // objectTakePositionWithOffset writes YH/XH/ZH and retains this object's
    // low bytes, not the parent's subpixel motion.
    private void CopyParentPosition(GohmaCharacter parent, Vector2 offset)
    {
        Position = new Vector2(OracleObjectPosition.HighByte(parent.Position.X + offset.X),
            OracleObjectPosition.HighByte(parent.Position.Y + offset.Y)) + Position - Position.Floor();
        _z = unchecked((short)((parent._z & 0xff00) | (_z & 0xff)));
    }

    private void AboveScreen() => _z = ZAboveScreen(-Mathf.FloorToInt(_world.ToScreen(Vector2.Zero).Y), 8);
    private int Speed => (_angle & 8) == 0 ? ObjectSpeed.Speed80 : ObjectSpeed.Speed180;
    private int WalkAnimation => _eye + ((_angle & 8) == 0 ? 0 : 2);
    private static Vector2 Offset(int[] pairs, int index) => new((sbyte)pairs[index + 1], (sbyte)pairs[index]);
    private void Move(int speed) => Position = ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position), speed, _angle).PrecisePosition;

    private void Step(RoomEntityFrame frame, int speed)
    {
        if (_angle is < 9 or >= 24 || Position.Y < 0x98) Move(speed);
        if ((frame.Counter & ((_angle & 8) == 0 ? 15 : 7)) == 0) _world.OnSoundRequested(SoundId.SndLand);
    }

    private bool FacesLink(Vector2 link) => ((OracleObjectMovement.Shared.RelativeAngle(Position, link) + 6) & 31) >= 13;

    internal void OnClawDestroyed()
    {
        _lostClaw = true;
        Health = SecondHealth;
        _phase = Phase.Wait;
    }

    private void UpdateEye(Vector2 link)
    {
        if (_phase == Phase.Walk && --_blink == 0)
        {
            _blink = (_world.Random.Next().Value & 0x30) + (_eye == Closed ? 0xa0 : 0x80);
            _wait += 24;
            _eye ^= 4;
            RestartAnimation(WalkAnimation - 1);
        }
        _collision = (AnimationParameter & 0x80) != 0 && FacesLink(link);
    }

    private void StartWalk(Vector2 link)
    {
        _phase = Phase.Walk;
        if (!_lostClaw && Position.Y >= 0x60) _angle = ObjectAngle.Up;
        else if (_lostClaw || (_world.Random.Next().Value & 7) == 0) _angle = _world.Random.Next().Value & 0x18;
        else _angle = (link.Y - Position.Y) switch
        {
            >= 32 => ObjectAngle.Down, < -32 => ObjectAngle.Up,
            _ => link.X < Position.X ? ObjectAngle.Left : ObjectAngle.Right
        };
        _wait = _data.Durations[_world.Random.Next().Value & 3] - ((_angle & 8) == 0 ? 0 : 32);
        SetAnimation(WalkAnimation);
    }

    internal bool Catch(Player player)
    {
        if (Mode != EnemyCollisionMode.GohmaLunge) return false;
        if (!_grabbing && CollisionEnabled && player.NativeObjectVulnerable &&
            player.OverlapsEnemyCollision(CollisionBounds, ZHigh))
        {
            _grabbing = true;
            player.BeginCutsceneControl(owner: this);
            RestartAnimation(ClawGrab);
            Animation.SetParameter(8);
        }
        return true;
    }

    private void Release(Player player)
    {
        if (!_grabbing) return;
        _grabbing = false;
        player.EndCutsceneControl(this);
    }

    private void UpdateClaw(RoomEntityFrame frame, GohmaCharacter parent, ICollection<RoomEntitySpawn> spawns)
    {
        if (_deathReady)
        {
            Release(frame.Player);
            if (AnimationIndex != ClawDeath)
            {
                RestartAnimation(ClawDeath);
                _speedZ = -0xe0;
                _angle = ObjectAngle.Left;
            }
            else if (AnimationParameter == 0x80)
            {
                parent.OnClawDestroyed();
                ClawDiedWithPuff = true;
                spawns.Add(new EnemyDeathPuffSpawn(Position, EnemyId: SeasonsEnemyId.Gohma, ZHigh: ZHigh));
                Finish();
                return;
            }
            OracleObjectMath.UpdateSpeedZ(ref _z, ref _speedZ, 10);
            Move(ObjectSpeed.Speedc0);
            AdvanceAnimation();
            return;
        }
        if (_phase == Phase.Shadow)
        {
            _phase = Phase.Track;
            SetAnimation(12);
            return;
        }
        if (parent._phase < Phase.Fall) return;
        Visible = true;
        if (_phase == Phase.Track)
        {
            if (parent._phase == Phase.Fall)
            {
                bool nearGround = parent.ZHigh >= -7;
                if (nearGround) SetAnimation(ClawIdle);
                CopyParentPosition(parent, nearGround ? new(-6, 8) : new(6, -8));
                return;
            }
            // gohma_subid3 state9: the landing visit changes only state,
            // collision mode, Z high and visibility, not animation/XY.
            _phase = Phase.Walk;
            ZIndex = ObjectDrawPriority.FromVisible(0x82);
            _z &= 0xff;
            return;
        }
        ZIndex = ObjectDrawPriority.FromVisible(0x82);
        if (_grabbing)
        {
            if (parent._phase == Phase.Throw)
            {
                if (_phase != Phase.Throw) { _phase = Phase.Throw; Animation.SetParameter(0); }
                AdvanceAnimation();
                int parameter = AnimationParameter;
                CopyParentPosition(parent, Offset(_data.Slam, (parameter & 3) * 2));
                if ((parameter & 0x10) != 0)
                {
                    Animation.SetParameter(parameter & ~0x10);
                    if ((parameter & 4) != 0) Release(frame.Player);
                    else
                    {
                        _world.OnSoundRequested(SoundId.SndExplosion);
                        _world.BeginScreenShake(20);
                        frame.Player.ApplyEnemyContactDamage(Position, 6, RingDamageSource.Generic);
                    }
                }
                if ((parameter & 0x80) != 0) Release(frame.Player);
            }
            else if (parent._phase != Phase.Rush && parent._phase != Phase.Recover) Release(frame.Player);
            else CopyParentPosition(parent, Offset(_data.Claw, 8));
            if (_grabbing) frame.Player.SetScriptedPosition(Position + Vector2.Right * 2);
            return;
        }
        if (parent._phase == Phase.Rush && _phase != Phase.Rush)
        {
            _phase = Phase.Rush;
            _block = 0;
            RestartAnimation(ClawLunge);
            _world.OnSoundRequested(SoundId.SndSwordSlash);
            // state $0c publishes the new pose and position, but its first
            // enemyAnimate call belongs to the following state $0d visit.
            CopyParentPosition(parent, Offset(_data.Claw, AnimationParameter & 0x0e));
            return;
        }
        if (_phase == Phase.Rush && AnimationIndex == ClawLunge)
        {
            AdvanceAnimation();
            if ((AnimationParameter & 0x80) == 0)
            {
                if ((AnimationParameter & 1) != 0) Mode = EnemyCollisionMode.GohmaLunge;
                CopyParentPosition(parent, Offset(_data.Claw, AnimationParameter & 0x0e));
                _collision = true;
                return;
            }
        }
        if (parent._phase != Phase.Rush) _phase = Phase.Walk;
        Mode = EnemyCollisionMode.GohmaClaw;
        if (_block == 0 && frame.Player.IsUsingSlingshot && frame.Player.Position.Y - parent.Position.Y >= 44 &&
            _world.HasActiveShooterSeed) _block = 60;
        if (_block > 0) _block--;
        CopyParentPosition(parent, _block > 0 ? new Vector2(-1, 7) : Offset(_data.Claw, 0));
        SetAnimation(_block > 0 ? ClawBlock : ClawIdle);
        _collision = parent._phase >= Phase.Land && FacesLink(frame.Player.Position);
        AdvanceAnimation();
    }
}

internal sealed class GohmaRoomEntity(GohmaCharacter actor, EnemyCombatSourceDescriptor source, RoomEntityManager world)
    : DungeonBossRoomEntity<GohmaCharacter>(actor, source, world, () => actor.ZHigh, actor.SubId == GohmaCharacter.Eye)
{
    public override int DimitriCollisionMode => Entity.Mode;
    public override bool TryTakeEnemyOutcome(out RoomEnemyOutcome outcome)
    {
        if (!base.TryTakeEnemyOutcome(out outcome)) return false;
        if (Entity.ClawDiedWithPuff) outcome = RoomEnemyOutcome.EnemyDie(0);
        return true;
    }
    public override void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Entity.UpdateFrame(frame, spawns);
    public override void HandleLinkContact(Player player)
    {
        if (!Entity.Catch(player)) base.HandleLinkContact(player);
    }
}
