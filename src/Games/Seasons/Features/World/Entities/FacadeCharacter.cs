namespace Oracles;

// ENEMY $71:$00. The attack and substate correspond to var03 and Enemy.substate.
internal sealed partial class FacadeCharacter : EnemyCharacter
{
    private readonly RoomEntityManager _world;
    private readonly FacadeData _data;
    private readonly int _subId;
    internal bool IsMiniboss => _subId==0;
    private bool _collision;
    private bool _dying;
    private bool _deathDispatchReady;
    internal int State { get; private set; }
    internal int Substate { get; private set; }
    internal int Attack { get; private set; }
    internal int Counter { get; private set; }
    internal int BeetleCount { get; private set; }
    internal override bool InitializationPending => State == 0;
    internal override bool CollisionEnabled => _collision && Health > 0 && base.CollisionEnabled;

    internal FacadeCharacter(ImportedEnemyDefinition record, Vector2 position, RoomEntityManager world, FacadeData data)
    {
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record), positionedOam: true,
            deferNativeInitialization: true);
        _subId=record.SubId;
        _world = world;
        _data = data;
        Name = "Facade";
        ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex;
        Visible = false;
    }

    protected override void CompleteKnockbackDeath() => _deathDispatchReady = true;
    internal void OnBeetleDeath() => BeetleCount--;
    internal override bool TakeSwordHit(Vector2 origin, int damage) => false;
    internal override bool TakeBurnHit(int damage) => false;

    internal void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (IsDead || BeginFrame() && !_deathDispatchReady) return;
        if (InitializationPending) ConsumeNativeStandardInit(_world.Random);
        if (Health == 0)
        {
            if (!_dying)
            {
                _collision = false;
                foreach (var beetle in _world.Entities<BeetleCharacter>()) beetle.KillFromParent();
            }
            if(!IsMiniboss){Finish();return;}
            Counter = AdvanceBossDeath(_world, SeasonsEnemyId.Facade, ref _dying, Counter, spawns);
            return;
        }
        Vector2 target = frame.EnemyTarget ?? frame.Player.EnemyContactPosition;
        switch (State)
        {
            case 0:
                Position = new Vector2(120, 88) + (Position - Position.Floor());
                if(IsMiniboss){State = 8;_world.InitializeBossRoom();}
                else {State=9;Counter=60;}
                return;
            case 8:
                if (OracleObjectPosition.HighByte(target.Y) < 0x58) return;
                State = 9;
                Counter = 1;
                _world.SetNativeActiveMusic(SoundId.MusMiniboss);
                _world.OnSoundRequested(SoundId.MusMiniboss);
                return;
            case 9:
                if (--Counter != 0) return;
                State = 10;
                Counter = 120;
                _world.BeginScreenShake(Counter);
                Attack = _data.Attacks[_world.Random.Next().Value & 3];
                _world.OnSoundRequested(SoundId.SndRumble2);
                RestartAnimation(0);
                _collision = Visible = true;
                return;
            case 10:
                if (--Counter == 0) { State = 11; Substate = 0; }
                else if ((Counter & 31) == 0) _world.OnSoundRequested(SoundId.SndRumble2);
                AdvanceAnimation();
                return;
            case 11:
                AdvanceAnimation();
                UpdateAttack(target, spawns);
                return;
            case 12:
                if ((AnimationParameter & 0x80) == 0) { AdvanceAnimation(); return; }
                State = 9;
                Counter = 120;
                Visible = _collision = false;
                return;
            default: throw new InvalidOperationException($"facade.s: ENEMY $71 state ${State:x2}.");
        }
    }

    private void UpdateAttack(Vector2 target, ICollection<RoomEntitySpawn> spawns)
    {
        switch (Attack)
        {
            case 0:
                if (Substate == 0) { Substate = 1; Counter = 20; return; }
                if (--Counter == 0)
                {
                    if (Substate == 1) { Substate = 2; Counter = 70; }
                    else FadeOut();
                    return;
                }
                if (Substate == 2 && (Counter & 15) == 0 && BeetleCount < 5 &&
                    TrySpawnNativeEnemy(new FacadeBeetleSpawn(this), spawns)) BeetleCount++;
                return;
            case 1:
                if (Substate == 0) { Substate = 1; RestartAnimation(2); return; }
                if (Substate == 1)
                {
                    if ((AnimationParameter & 0x80) == 0) { AdvanceAnimation(); return; }
                    Substate = 2;
                    Counter = 180;
                    Visible = _collision = false;
                    return;
                }
                if (--Counter == 0) FadeOut();
                else if ((Counter & 31) == 0) TrySpawnNativePart(new FacadeHoleSpawn(target), spawns);
                return;
            case 2:
                if (Substate == 0) { Substate = 1; Counter = 240; RestartAnimation(1); return; }
                if (--Counter == 0) { FadeOut(); return; }
                if ((Counter & 15) == 0 && AnimationParameter == 1)
                {
                    _world.OnSoundRequested(SoundId.SndThrow);
                    TrySpawnNativePart(new VolcanoRockSpawn(Position.Floor()), spawns);
                }
                return;
            default: throw new InvalidOperationException($"facade.s: ENEMY $71 attack ${Attack:x2}.");
        }
    }

    private void FadeOut() { State = 12; RestartAnimation(2); }
}

internal sealed record FacadeBeetleSpawn(FacadeCharacter Parent) : EnemySlotSpawn;
