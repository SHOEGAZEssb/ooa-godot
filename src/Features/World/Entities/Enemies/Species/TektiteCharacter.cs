
namespace Oracles;

/// <summary>ENEMY_TEKTITE $30: tektite.s states $08-$0b, including the
/// separate crouch, ready and launch updates and signed 8.8 jump integration.</summary>
internal partial class TektiteCharacter : EnemyCharacter, ITerrainShadowSource, ISwitchHookEnemy
{
    internal override bool InitializationPending => State == TektiteState.Uninitialized;

    // ecom_setSpeedAndState8AndVisible and @gotoState8 use c2;
    // @stateA uses c1. The actual terrain-effects and draw owners
    // determine the native visibility byte, including retained low bits.
    private bool _terrainEffectsEnabled;
    int? ITerrainShadowSource.TerrainShadowZHigh => _terrainEffectsEnabled ? ZHigh : null;
    internal int NativeVisibleFlags => !_terrainEffectsEnabled ? 0 :
        (Visible ? 0x80 : 0) | 0x40 | ObjectDrawPriority.ToVisibleBucket(ZIndex);
    internal override void ClearNativeScrollVisibility()
    {
        _terrainEffectsEnabled = false;
        base.ClearNativeScrollVisibility();
    }
    private void ShowWithTerrainEffects(int priority)
    {
        _terrainEffectsEnabled = true;
        ZIndex = priority;
        Visible = true;
    }
    private TektiteBehaviorProfile? _behaviorSourceCache;
    private TektiteBehaviorProfile _behavior => _behaviorSourceCache ??= TektiteBehaviorProfile.For(AssetRoot);
    private OracleRandom _random = null!;
    private OracleRoomData _room = null!;
    private EnemyTerrainMovement _movement = null!;
    private Action<int> _soundRequested = null!;
    private int _minimumWait;
    private int _zFixed;
    private int _speedZ;
    private int _stunCounter;
    internal int StunCounter => _stunCounter;
    internal override void ApplyBoomerangStun(int updates) => _stunCounter = updates;

    internal ImportedEnemyDefinition Record { get; private set; }
    internal TektiteState State { get; private set; }
    internal int Counter1 { get; private set; }
    internal int Counter2 { get; private set; }
    internal int Angle { get; private set; }
    internal int NativeSpeed => InitializationPending ? 0 : _behavior.SpeedRaw;
    internal int Gravity { get; private set; }
    internal int NativeMinimumWait => InitializationPending ? 0 : _minimumWait;
    internal int ZFixed => _zFixed;
    internal int ZHigh => _zFixed >> 8;
    internal int SpeedZ => _speedZ;
    internal int SwitchHookSubstate { get; private set; }
    internal override bool NativeCollisionEnabled => base.NativeCollisionEnabled && State != TektiteState.SwitchHook;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + new Vector2(0, ZHigh);

    internal void Initialize(ImportedEnemyDefinition record, OracleRoomData room,
        Vector2 position, OracleRandom random, Action<int> soundRequested)
    {
        AssetRoot = record.AssetRoot;
        Record = record;
        _room = room;
        _random = random;
        _soundRequested = soundRequested;
        _movement = new EnemyTerrainMovement(this, room);
        _minimumWait = (record.SubId & 1) == 0 ? _behavior.EvenSubIdWait : _behavior.OddSubIdWait;
        State = TektiteState.Uninitialized;
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true,
            animationNativeCursors: EnemyDefinitionDatabase.For(record.AssetRoot).AnimationCursors(record.Id, record.SubId));
        ConfigureSwordKnockback(room, EnemyKnockbackMotion.Terrain, checksHazards: true,
            nativeSpeed: () => _behavior.SpeedRaw);
        ConfigureHazards(room, zPosition: () => ZHigh);
        Visible = false;
    }

    internal void UpdateFrame(Vector2 target, int frameCounter = 0)
    {
        if (IsDead || CheckHazards()) return;
        bool stunned = !InitializationPending && !NativeHitPending && !HasActiveKnockback && Health > 0 && _stunCounter != 0;
        if (stunned)
            Position = EnemyStunMotion.Update(Position, (int)State, frameCounter,
                ref _stunCounter, ref _zFixed, ref _speedZ);
        if (BeginFrame()) return;
        if (stunned) { QueueRedraw(); return; }
        switch (State)
        {
            case TektiteState.SwitchHook:
                if (SwitchHookSubstate == 0) SwitchHookSubstate = 1;
                else if (SwitchHookSubstate == 3 &&
                    OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, 0x20))
                    EnterWaitingAfterLanding();
                QueueRedraw();
                return;
            case TektiteState.Uninitialized:
                InitializeState();
                return;
            case TektiteState.Waiting:
                Counter1 = (Counter1 - 1) & 0xff;
                if (Counter1 != 0) { AdvanceAnimation(); return; }
                // this random counter1 write is overwritten on landing, but
                // its global RNG call must still occur before the crouch.
                Counter1 = (_random.Next().Value & _behavior.WaitMask) + _minimumWait;
                Counter2 = _behavior.CrouchFrames;
                State = TektiteState.Crouching;
                RestartAnimation(1);
                return;
            case TektiteState.Crouching:
                if (--Counter2 != 0) return;
                State = TektiteState.Ready;
                RestartAnimation(2);
                return;
            case TektiteState.Ready:
                bool big = (_random.Next().Value & _behavior.BigLeapMask) == 0;
                _speedZ = big ? _behavior.BigLeapSpeedZ : _behavior.SmallLeapSpeedZ;
                Gravity = big ? _behavior.BigLeapGravity : _behavior.SmallLeapGravity;
                Angle = OracleObjectMovement.Shared.RelativeAngle(Position, target);
                State = TektiteState.Leaping;
                ShowWithTerrainEffects(ObjectDrawPriority.InFrontOfLinkZIndex);
                _soundRequested(_behavior.JumpSound);
                return;
            case TektiteState.Leaping:
                Angle = EnemyAdjacentWallResolver.Shared.BounceAngle(Position, Angle,
                    point => point.X < 0 || point.X >= _room.Width || point.Y < 0 || point.Y >= _room.Height);
                if (!OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, Gravity))
                {
                    _movement.MoveAtAngle(Angle, _behavior.SpeedRaw, allowHoles: true);
                    QueueRedraw();
                    return;
                }
                EnterWaitingAfterLanding();
                QueueRedraw();
                return;
        }
    }

    // tektite.s:@gotoState8 is shared by ordinary jump landing and release
    // from the Switch Hook. Both consume the same wait RNG on that visit.
    private void EnterWaitingAfterLanding()
    {
        Counter1 = (_random.Next().Value & _behavior.WaitMask) + _minimumWait;
        State = TektiteState.Waiting;
        RestartAnimation(0);
        ShowWithTerrainEffects(ObjectDrawPriority.BehindLinkZIndex);
    }

    public bool SwitchHookHeld => GodotObject.IsInstanceValid(this) && !IsDead &&
        !DiedInHazard && State == TektiteState.SwitchHook && SwitchHookSubstate < 3;
    public Vector2 SwitchHookPosition => Position;
    public void BeginSwitchHook(Vector2 linkPosition)
    {
        KnockbackCounter = 0;
        KnockbackAngle = OracleObjectMovement.Shared.RelativeAngle(Position.Floor(), linkPosition.Floor()) ^ ObjectAngle.HalfTurn;
        State = TektiteState.SwitchHook;
        SwitchHookSubstate = 0;
    }
    public void CopySwitchHookPosition(Vector2 position, int zHigh)
    {
        Position = position.Floor() + Position - Position.Floor();
        _zFixed = (zHigh << 8) | (_zFixed & 0xff);
        QueueRedraw();
    }
    public void SwapSwitchHook() => SwitchHookSubstate = 2;
    public void ReleaseSwitchHook() { if (SwitchHookHeld) SwitchHookSubstate = 3; }

    internal ScreenTransitionPresentation PrepareForScreenTransition()
    {
        if (State == TektiteState.Uninitialized) InitializeState();
        return ScreenTransitionPresentation.Visible;
    }

    private void InitializeState()
    {
        // bank0.s:enemyStandardUpdate initializes var3d before enemyCode30.
        ConsumeNativeStandardInit(_random);
        Counter1 = (_random.Next().Value & _behavior.WaitMask) + 1;
        State = TektiteState.Waiting;
        ShowWithTerrainEffects(ObjectDrawPriority.BehindLinkZIndex);
    }

    internal override bool TakeBurnHit(int damage) => base.TakeBurnHit(Health);
}

internal enum TektiteState
{
    Uninitialized, SwitchHook = 3, Waiting = 8, Crouching, Ready, Leaping
}
