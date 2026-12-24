namespace Oracles;

// ENEMY $73. The controller owns the shadow and shared health across formations.
internal sealed partial class AgunimaCharacter : EnemyCharacter
{
    private enum Phase { Spawn, Allocate, Entry, Speech, First, Second, Third, Hold, Casting, Hidden, Reappear }
    private const int WaitFrames = 60, FirstWindup = 20, Windup = 8, CastingFrames = 152;
    private readonly SeasonsGameplaySession _session;
    private readonly RoomEntityManager _world;
    private readonly DancingDragonData _data;
    private readonly Func<LightableTorchState> _torches;
    private readonly AgunimaCharacter? _parent;
    private readonly List<AgunimaCharacter> _copies = [];
    private Phase _phase;
    private int _wait, _z, _bob, _angle, _turn, _cast, _generation;
    private int _real = -1;
    private Vector2 _target;
    private bool _moving, _present, _enabled, _dying, _fired;
    private bool _initialFormation, _appearancePending, _castingAdmissionPending, _hitRetreat, _deathOwner;
    internal bool Controller => _parent == null;
    internal bool DeathOwner => _deathOwner;
    internal bool OwnsRoomCount => Controller && Real?.DeathOwner != true || DeathOwner;
    internal bool Vulnerable => _parent != null && _parent.Real == this && _torches().LitCount == 2;
    private AgunimaCharacter? Real => _real >= 0 && _real < _copies.Count ? _copies[_real] : null;
    internal int ZHigh => _z;
    internal override bool InitializationPending => _phase == Phase.Spawn;
    internal override bool CollisionEnabled => _enabled && Health > 0 && base.CollisionEnabled;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + Vector2.Down * _z;

    internal AgunimaCharacter(SeasonsGameplaySession session, RoomEntityManager world, DancingDragonData data,
        Func<LightableTorchState> torches, AgunimaCharacter? parent = null)
    {
        _session = session;
        _world = world;
        _data = data;
        _torches = torches;
        _parent = parent;
        var record = EnemyDefinitionDatabase.For(world.AssetRoot).Get(SeasonsEnemyId.Agunima);
        InitializeEnemy(Vector2.Zero, EnemyCharacterConfiguration.FromImported(record), positionedOam: true);
        Visible = false;
        ZIndex = ObjectDrawPriority.FromVisible(0x81);
    }

    internal override bool TakeSwordHit(Vector2 origin, int damage) => Vulnerable && TakeDeferredNoKnockbackHit(origin, damage);
    internal override bool TakeBurnHit(int damage) => TakeSwordHit(Position, damage);
    protected override void CompleteKnockbackDeath() { }

    internal static MultipartBossSpawner Spawner(SeasonsGameplaySession session, RoomEntityManager world,
        DancingDragonData data, Func<LightableTorchState> torches, EnemyCombatSourceDescriptor source) =>
        new(world, source, 4, () =>
        {
            var controller = new AgunimaCharacter(session, world, data, torches);
            world.TryAllocateEnemy(_ => new AgunimaRoomEntity(controller, source with { SubId = 1 }, world));
            for (int i = 0; i < 3; i++)
            {
                var copy = new AgunimaCharacter(session, world, data, torches, controller);
                controller._copies.Add(copy);
                world.TryAllocateEnemy(_ => new AgunimaRoomEntity(copy,
                    source with { SubId = 2, ObjectFlags = EnemyCombatSourceDescriptor.Uncounted }, world));
            }
        });

    internal void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (_phase == Phase.Spawn)
        {
            _world.Random.Next();
            _phase = Controller ? Phase.Entry : Phase.Allocate;
            return;
        }
        if (_deathOwner)
        {
            AdvanceInvincibilityCounter();
            if ((frame.Counter & 15) == 0) RestartAnimation((AnimationIndex - 4) & 12);
            _wait = AdvanceBossDeath(_world, SeasonsEnemyId.Agunima, ref _dying, _wait, spawns, zHigh: _z);
            return;
        }
        if (_parent != null)
        {
            UpdateCopy(frame, spawns);
            return;
        }
        // enemyCode73 dead status deletes unselected copies and the controller;
        // the actual real copy retains its physical enemy slot until explosion.
        if (Health == 0) { Finish(); return; }
        switch (_phase)
        {
            case Phase.Entry:
                if (_world.BossEntrySignal != 0 || !TrySpawnNativePart(new BossShadowSpawn(
                        () => Position, () => _z, () => !IsDead, 1, 12), spawns)) return;
                _session.ShowText(0x2f02, _data.Introduction);
                _phase = Phase.Speech;
                break;
            case Phase.Speech:
                if (_session.Dialogue.IsOpen) return;
                _world.SetNativeActiveMusic(SoundId.MusMiniboss);
                _world.OnSoundRequested(SoundId.MusMiniboss);
                _copies[0].Appear(0, 0);
                _wait = WaitFrames;
                _phase = Phase.First;
                break;
            case Phase.First:
                if (--_wait != 0) return;
                _copies[1].Appear(0, 1);
                _phase = Phase.Second;
                break;
            case Phase.Second:
                if (_copies[1]._moving) return;
                _copies[2].Appear(1, 2);
                _phase = Phase.Third;
                break;
            case Phase.Third:
                if (_copies[2]._moving) return;
                SelectReal(Phase.Hold);
                break;
            case Phase.Hold:
            case Phase.Reappear:
                if (--_wait != 0) return;
                foreach (var copy in _copies)
                {
                    copy._enabled = true;
                    copy._fired = false;
                    copy._cast = _phase == Phase.Hold ? FirstWindup : Windup;
                    copy._castingAdmissionPending = true;
                }
                _phase = Phase.Casting;
                break;
            case Phase.Casting:
                if (_copies.Any(c => c._present)) return;
                _phase = Phase.Hidden;
                _wait = WaitFrames;
                break;
            case Phase.Hidden:
                if (--_wait != 0) return;
                int start = (_world.Random.Next().Value & 3) * 3;
                for (int i = 0; i < _copies.Count; i++) _copies[i].Appear(start + i, start + i, initialFormation: false);
                SelectReal(Phase.Reappear);
                break;
        }
    }

    private void SelectReal(Phase phase)
    {
        do _real = _world.Random.Next().Value & 3; while (_real == 3);
        // func_502a selects the real copy only after the formation is ready.
        // The controller/shadow receives its high-byte position at that point.
        var real = _copies[_real];
        Position = real.Position.Floor() + Vector2.Right * (sbyte)_data.Shadow[real._angle >> 3];
        _phase = phase;
        _wait = WaitFrames;
    }

    private void Appear(int from, int to, bool initialFormation = true)
    {
        Vector2 At(int i) => new(_data.Copies[i * 2 + 1], _data.Copies[i * 2]);
        // func_5007 and setShortPosition_paramC write coordinate high bytes.
        Position = At(from) + (Position - Position.Floor());
        _target = At(to);
        _initialFormation = initialFormation;
        _appearancePending = true;
        _moving = initialFormation || from != to;
        _present = true;
    }

    private void UpdateCopy(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (_parent!.IsDead || _parent.Health == 0) { Finish(); return; }
        if (_phase == Phase.Allocate)
        {
            var random = _world.Random.Next();
            _bob = random.Value;
            _turn = random.High;
            _z = -4;
            _phase = Phase.Entry;
            return;
        }
        if (NativeHitPending && _parent.Real == this && Health != _parent.Health)
        {
            // enemyCode73 @justHit: publish health and state $0e in slot order.
            // Earlier copies wait until their next visit; later copies hide now.
            BeginFrame(advanceInvincibility: Health == 0);
            _parent.Health = Health;
            _generation++;
            foreach (var copy in _parent._copies)
            {
                copy.Health = Health;
                copy._enabled = false;
                copy._hitRetreat = true;
            }
            if (Health == 0)
            {
                _deathOwner = true; // lethal JUST_HIT retains this copy's Z and animation
                return;
            }
            InvincibilityCounter = KnockbackCounter = 0x4b;
            AdvanceInvincibilityCounter(); // common status ages the newly written invincibility byte
            return;
        }
        if (_hitRetreat && KnockbackCounter != 0)
        {
            AdvanceInvincibilityCounter();
            KnockbackCounter--;
            return; // the status handler does not run Agunima's normal movement/bob
        }
        BeginFrame(continueDuringHitAndKnockback: true);
        if ((--_bob & 15) == 0) _z = (sbyte)_data.Heights[(_bob >> 4) & 7];
        if (_hitRetreat)
        {
            _hitRetreat = false;
            _present = false;
            Visible = false;
            if (_parent.Real == this)
            {
                _parent._z = 0;
                _parent._real = -1;
            }
            return;
        }
        if (!_present) return;
        var target = frame.EnemyTarget ?? frame.Player.Position;
        if (_appearancePending)
        {
            _appearancePending = false;
            if (_initialFormation)
            {
                // state9/substate0 installs the animation without moving/flickering.
                int animation = Position.Floor() == _target ? 8 :
                    ((OracleObjectMovement.Shared.RelativeAngle(Position, _target) + 4) & 0x18) >> 1;
                SetAnimation(animation);
            }
            else
            {
                // stateA enters stateB and faces the target before flickering.
                _angle = (OracleObjectMovement.Shared.RelativeAngle(Position, target) + 4) & 0x18;
                bool poseChanged = SetFacingPose(_angle >> 1);
                UpdateControllerShadow(updateHeight: false, poseChanged: poseChanged);
            }
            return;
        }
        if (_castingAdmissionPending)
        {
            _castingAdmissionPending = false;
            _initialFormation = false;
            Visible = true;
            UpdateControllerShadow();
            return; // state9/substate2 or stateB installs the complete windup counter.
        }
        if (_initialFormation && !_enabled)
        {
            Visible = !Visible; // ecom_flickerVisibility, before state dispatch
            // state9/substate1 moves only after the first handler visit. The
            // original compares the coordinate high bytes, retaining fractions.
            if (_moving)
            {
                if (Position.Floor() != _target)
                {
                    _angle = OracleObjectMovement.Shared.RelativeAngle(Position, _target);
                    Position = ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position), ObjectSpeed.Speed80,
                        _angle).PrecisePosition;
                    return;
                }
                _moving = false;
            }
            // state9/substate2 follows the current shared enemy target.
            _angle = (OracleObjectMovement.Shared.RelativeAngle(Position, target) + 4) & 0x18;
            bool poseChanged = SetFacingPose(_angle >> 1);
            UpdateControllerShadow(poseChanged: poseChanged);
            return;
        }
        _initialFormation = false;
        Visible = _enabled || !Visible;
        // states B/C use the shared frame byte; state D uses the private
        // counter seeded with hRng2 in state 8.
        bool aim = _parent._phase == Phase.Reappear || _enabled && !_fired
            ? (frame.Counter & 7) == 0
            : !_enabled || (--_turn & 7) == 0;
        if (aim) _angle = (OracleObjectMovement.Shared.RelativeAngle(Position, target) + 4) & 0x18;
        int pose = 0;
        if (_enabled && !_fired && --_cast == 0)
        {
            _fired = TrySpawnNativePart(new AgunimaProjectileSpawn(this, _generation, Position), spawns);
            _cast = _fired ? CastingFrames : 1;
        }
        else if (_enabled && _fired)
        {
            pose = --_cast switch { >= 142 => 0, >= 132 => 1, >= 122 => 2, _ => 3 };
            if (_cast == 0) { _enabled = false; _cast = WaitFrames; }
        }
        else if (!_enabled && _parent._phase == Phase.Casting && --_cast == 0)
            _present = Visible = false;
        bool changed = SetFacingPose((_angle >> 1) + pose);
        UpdateControllerShadow(poseChanged: changed);
    }

    private bool SetFacingPose(int animation)
    {
        bool changed = AnimationIndex != animation;
        SetAnimation(animation);
        SetCollisionRadii((_angle & 8) == 0 ? 8 : 5, 9);
        return changed;
    }

    private void UpdateControllerShadow(bool updateHeight = true, bool poseChanged = false)
    {
        if (_parent!.Real != this) return;
        // func_5131 runs before func_5071. A changed pose calls func_507e,
        // whose objectCopyPositionWithOffset copies high Y/X AND Z.
        if (updateHeight) _parent._z = Vulnerable && _present ? -4 : 0;
        if (poseChanged)
        {
            _parent.Position = Position.Floor() + Vector2.Right * (sbyte)_data.Shadow[_angle >> 3];
            _parent._z = _z;
        }
    }

    internal bool Cancelled(int generation) => IsDead || generation != _generation || Health <= 0;
}

internal sealed class AgunimaRoomEntity(AgunimaCharacter actor, EnemyCombatSourceDescriptor source, RoomEntityManager world)
    : DungeonBossRoomEntity<AgunimaCharacter>(actor, source, world, () => actor.ZHigh, actor.Controller, definitionSubId: 0)
{
    public override int DimitriCollisionMode => Entity.Vulnerable ? EnemyCollisionMode.Agunima : EnemyCollisionMode.AgunimaCopy;
    public override bool CountsAsEnemy => !Finished && Entity.OwnsRoomCount;
    public override bool TryTakeEnemyOutcome(out RoomEnemyOutcome outcome)
    {
        if (!base.TryTakeEnemyOutcome(out outcome)) return false;
        outcome = Entity.DeathOwner ? RoomEnemyOutcome.BossTeardown(CombatDescriptor.Source?.KillableEnemyIndex ?? 0) :
            RoomEnemyOutcome.SilentDeletion(false);
        return true;
    }
    public override void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Entity.UpdateFrame(frame, spawns);
}
