
namespace Oracles;

/// <summary>ENEMY_IRON_MASK $1c, including the detached mask and unmasked child.</summary>
internal sealed partial class IronMaskCharacter : EnemyCharacter, ISwitchHookEnemy, ITerrainShadowSource
{
    private EnemyWeaponTables? _dataSourceCache;
    private EnemyWeaponTables _data => _dataSourceCache ??= EnemyWeaponTables.For(AssetRoot);
    private OracleRandom _random = null!;
    private EnemyTerrainMovement _movement = null!;
    private Func<IronMaskCharacter,bool> _createChild = null!;
    private Action<int> _sound = null!;
    private bool _collision = true;
    private bool _terrainEffectsEnabled;
    private int _speedZ;
    private int _stun;
    private const int PullUpdates = 60;
    internal const int DetachedMode = 0x05;
    private int _pullCounter;
    private bool _magnetic;
    internal int StunCounter=>_stun;
    internal override void ApplyBoomerangStun(int updates)=>_stun=updates;
    internal void ApplyBump(Vector2 origin,EnemyKnockbackStrength strength)
    { ApplyCollisionBump(origin,strength); DeferNativeHitStatus(); }
    internal override bool TakeSwordHit(Vector2 origin,int damage)
    {
        if(!base.TakeSwordHit(origin,damage))return false;
        DeferNativeHitStatus();return true;
    }
    internal ImportedEnemyDefinition Record { get; private set; }
    internal int State { get; private set; }
    internal int Substate { get; private set; }
    internal int Counter1 { get; set; }
    internal int Angle { get; private set; }
    // ironMask_chooseRandomAngleAndCounter1 caches animation in direction in Ages, var31 in Seasons.
    private int _animationDirection;
    internal int Direction => Record.AssetRoot == SeasonsGameContent.AssetRoot ? 0 : _animationDirection;
    internal int AnimationDirection => _animationDirection;
    internal int Speed => _data.IronMaskState[0].Value;
    internal int CollisionMode { get; private set; }
    internal int ZFixed { get; set; }
    internal bool MaskDetached { get; private set; }
    internal bool MaskExpired { get; private set; }
    internal void BeginEmberHit()
    {
        Health=Math.Max(0,Health-2); if(Health==0)_collision=false;
        InvincibilityCounter=-90;_stun=90;DeferNativeHitStatus();
    }
    internal void ClearSeedStun()=>_stun=0;
    internal override bool InitializationPending => State == 0;
    internal override bool CollisionEnabled => _collision && State != 3 && base.CollisionEnabled;
    int? ITerrainShadowSource.TerrainShadowZHigh => _terrainEffectsEnabled ? ZFixed >> 8 : null;
    // The source state-zero handler sets $c2. The actual draw bucket,
    // terrain effect enable and flicker are independent presentation state.
    internal int NativeVisibleFlags => !_terrainEffectsEnabled ? 0 :
        (Visible ? 0x80 : 0) | 0x40 | ObjectDrawPriority.ToVisibleBucket(ZIndex);
    internal override void ClearNativeScrollVisibility()
    {
        _terrainEffectsEnabled = false;
        base.ClearNativeScrollVisibility();
    }
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + Vector2.Down * (ZFixed >> 8);

    internal void Initialize(ImportedEnemyDefinition record,OracleRoomData room,Vector2 position,
        OracleRandom random,Action<int> sound,Func<IronMaskCharacter,bool> createChild,int knockbackAngle=0)
    {
        AssetRoot = record.AssetRoot;
        _magnetic = OracleAssetPack.GameFor(AssetRoot) == OracleGame.Seasons;
        Record=record; _random=random; _sound=sound; _createChild=createChild;
        InitializeEnemy(position,EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true,
            animationNativeCursors: EnemyDefinitionDatabase.For(AssetRoot).AnimationCursors(record.Id, record.SubId));
        KnockbackAngle=knockbackAngle;
        _movement=new(this,room);
        ConfigureHazards(room,zPosition:()=>ZFixed);
        ConfigureSwordKnockback(room,EnemyKnockbackMotion.Terrain,checksHazards:true,nativeSpeed:()=>Speed);
        _terrainEffectsEnabled = false;
        Visible=false;
    }

    internal void InitializeState()
    {
        if (State != 0) return;
        ConsumeNativeStandardInit(_random); State=8; Counter1=(Counter1+_data.IronMaskState[1].Value)&255;
        _terrainEffectsEnabled=true; ZIndex=ObjectDrawPriority.BehindLinkZIndex; Visible=true;
        CollisionMode=_data.IronMaskState[2].Value;
        if (Record.SubId == 0) return;
        if (_magnetic)
        {
            MaskDetached = true;
            Visible = false;
            Counter1 = 0;
            return;
        }
        CollisionMode=_data.IronMaskState[3].Value;
        KnockbackCounter=_data.IronMaskState[6].Value;
        InvincibilityCounter=unchecked((sbyte)_data.IronMaskState[7].Value);
        SetAnimation(4);
    }

    private bool PullMask(Vector2 target, Player player)
    {
        Vector2 delta = Position - target;
        int direction = ((OracleObjectMovement.Shared.RelativeAngle(target, Position) + 4) & ObjectAngle.CardinalMask) >> 3;
        Vector2I facing = direction switch { 0 => Vector2I.Up, 1 => Vector2I.Right, 2 => Vector2I.Down, _ => Vector2I.Left };
        if (player.Inventory.RuntimeState.ReadField("wMagnetGloveState") == 0 ||
            Math.Abs(delta.X) >= 64 || Math.Abs(delta.Y) >= 64 || player.FacingVector != facing)
        {
            _pullCounter = PullUpdates;
            return false;
        }
        _pullCounter = (_pullCounter - 1) & 255;
        if (_pullCounter != 0)
        {
            int jitter = Math.Abs((_pullCounter & 3) - 1) - 1;
            Position += (direction % 2 == 0 ? Vector2.Down : Vector2.Right) * jitter;
            return true;
        }
        State = 10;
        CollisionMode = _data.IronMaskState[3].Value;
        SetAnimation(4);
        _createChild(this);
        return true;
    }

    private void UpdateDetachedMask(Vector2 target, Player player)
    {
        var memory = player.Inventory.RuntimeState;
        if (State == 8)
        {
            State++;
            CollisionMode = DetachedMode;
            SetAnimation(5);
            Visible = true;
            // ironMask_subid01 falls through to movement on the first visible visit.
        }
        if (State == 9)
        {
            if (memory.ReadField("wMagnetGloveState") != 0)
            {
                Angle = OracleObjectMovement.Shared.RelativeAngle(Position, target);
                Position = NativeObjectMovement.ApplySpeed(memory, OracleObjectPosition.FromPixels(Position),
                    ObjectSpeed.Speed200, Angle).PrecisePosition;
                return;
            }
            State++;
            Counter1 = 30;
        }
        if (DecrementCounter()) ExpireMask();
        else Visible = !Visible;
    }

    private void ExpireMask() { MaskExpired = true; Finish(); }

    internal void UpdateFrame(Vector2 target,int frame, Player? player = null)
    {
        try
        {
        bool stunned=State!=0 && !NativeHitPending && !HasActiveKnockback && Health>0 && _stun!=0;
        if(stunned)
        {
            int z=ZFixed;Position=EnemyStunMotion.Update(Position,State,frame,ref _stun,ref z,ref _speedZ);ZFixed=z;
        }
        if (CheckHazards()) return;
        // $05 accepts only Link. enemyCode1c deletes the mask on the next JUST_HIT visit.
        if (CollisionMode == DetachedMode && ConsumeNativeHitStatus())
        {
            ExpireMask();
            return;
        }
        if (BeginFrame(advanceInvincibility:false,continueDuringHitAndKnockback: !_magnetic && NativeHitPending) || stunned) return;
        if (State == 0) { InitializeState(); return; }
        if (State == 3)
        {
            if (Substate == 0)
            {
                bool detached=Record.SubId == 0 && CollisionMode == _data.IronMaskState[2].Value && _createChild(this);
                if (detached) { MaskDetached=true; SetAnimation(5); _sound(SoundId.SndBombLand); }
                Counter1=_data.IronMaskState[detached ? 4 : 5].Value; Substate=1;
            }
            else if (Substate == 3)
            {
                ZFixed=(short)(ZFixed+_speedZ);
                if (ZFixed < 0) _speedZ=(short)(_speedZ+_data.IronMaskState[8].Value);
                else
                {
                    ZFixed=0;
                    State=Record.SubId == 0 && CollisionMode == _data.IronMaskState[2].Value ? 10 : 8;
                    if (State == 10) _collision=false;
                }
            }
            return;
        }
        if (_magnetic && player != null)
        {
            if (MaskDetached) { UpdateDetachedMask(target, player); return; }
            if (State is 8 or 9 && PullMask(target, player)) return;
        }
        if (Record.SubId != 0 || _magnetic && State == 10)
        {
            if (DecrementCounter()) ChooseWalk(target);
            _movement.MoveAtAngle(Angle,Speed,false); AdvanceAnimation(); return;
        }
        switch (State)
        {
            case 8:
                if (!DecrementCounter()) { UpdateCollisionMode(target); return; }
                State=9; ChooseWalk(target);
                goto case 9;
            case 9:
                if (DecrementCounter()) { State=8; Counter1=_data.IronMaskStandCounters[_random.Next().Value&3].Value; }
                _movement.MoveAtAngle(Angle,Speed,false); UpdateCollisionMode(target); AdvanceAnimation(); return;
            case 10:
                if (DecrementCounter()) { MaskExpired=true; Finish(); }
                else Visible=!Visible;
                return;
            default: throw new InvalidOperationException($"ironMask.s $1c:${Record.SubId:x2}: state${State:x2} unsupported.");
        }
        }
        finally {AdvanceInvincibilityCounter();}
    }

    private bool DecrementCounter() { Counter1=(Counter1-1)&255; return Counter1==0; }
    private void ChooseWalk(Vector2 target)
    {
        var roll=_random.Next(); Counter1=_data.IronMaskWalkCounters[roll.High&7].Value;
        Angle=Record.SubId == 0 && State != 10 && (roll.Low&3)==0
            ? (OracleObjectMovement.Shared.RelativeAngle(Position,target)+4)&ObjectAngle.CardinalMask
            : _random.NextCardinalAngle();
        if (Record.SubId != 0 || State == 10 || _animationDirection == Angle>>3) return;
        _animationDirection=Angle>>3; SetAnimation(_animationDirection);
    }
    private void UpdateCollisionMode(Vector2 target)
    {
        int delta=(OracleObjectMovement.Shared.RelativeAngle(Position,target)-Angle)&31;
        CollisionMode=_data.IronMaskState[((delta-12)&255)<9 ? 3 : 2].Value;
    }
    public bool SwitchHookHeld => GodotObject.IsInstanceValid(this) && !IsDead && !DiedInHazard && State==3 && Substate<3;
    public Vector2 SwitchHookPosition => Position;
    public void BeginSwitchHook(Vector2 linkPosition)
    {
        _stun=KnockbackCounter=0; KnockbackAngle=OracleObjectMovement.Shared.RelativeAngle(Position.Floor(),linkPosition.Floor())^16;
        State=3; Substate=0;
    }
    public void CopySwitchHookPosition(Vector2 position,int zHigh)
    { Position=OracleObjectMath.CopyPositionHighRetainingFraction(position, Position); ZFixed=(zHigh<<8)|(ZFixed&255); QueueRedraw(); }
    public void SwapSwitchHook() => Substate=2;
    public void ReleaseSwitchHook() { if (SwitchHookHeld) Substate=3; }
}
