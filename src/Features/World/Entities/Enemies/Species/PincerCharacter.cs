
namespace Oracles;

/// <summary>ENEMY_PINCER $45: spawner, head, and three independently dispatched body slots.</summary>
internal sealed partial class PincerCharacter : EnemyCharacter,ITerrainShadowSource
{
    internal const int Spawner = 0, Head = 1, FirstBody = 2;
    // pincer.s dispatches the head and body through separate tables from state $08.
    private const int AwaitSlots = 0x01, InitializePart = 0x08, WaitForLink = 0x09, FollowHead = 0x09;
    private const int Warn = 0x0a, Extend = 0x0b, Hold = 0x0c, Retract = 0x0d, Cooldown = 0x0e;
    private const int EyesAnimation = 0, AttackSignal = 1, FirstHeadAnimation = 1;
    private const int AnglesPerPose = 4, PoseAngleMask = 0x1c;
    private PincerBehaviorProfile _profile = null!;
    private OracleRandom _random=null!;
    private Func<bool> _spawn=null!;
    private Action<Vector2,ICollection<RoomEntitySpawn>> _dig=null!;
    private Func<PincerCharacter?>? _parent;
    private Vector2 _origin;
    private bool _collision;
    private int _stun,_speedZ;
    internal ImportedEnemyDefinition Record {get;private set;}
    internal int State {get;private set;}
    internal int Counter1 {get;set;}
    internal int Angle {get;private set;}
    internal int Extended {get;private set;}
    internal int ZFixed {get;set;}
    internal int Speed {get;private set;}
    internal int CollisionMode {get;private set;}
    internal bool Spawned {get;private set;}
    internal bool BodyDeleted {get;private set;}
    internal int NativeSlot {get;set;}=-1;
    internal int StunCounter=>_stun;
    internal override bool InitializationPending=>State==0;
    internal override bool CollisionEnabled=>_collision && base.CollisionEnabled;
    internal override void ApplyBoomerangStun(int updates)=>_stun=updates;
    int? ITerrainShadowSource.TerrainShadowZHigh=>ZFixed>>8;
    protected override Vector2 AnimationDrawOffset=>base.AnimationDrawOffset+Vector2.Down*(ZFixed>>8);

    internal void Initialize(ImportedEnemyDefinition record,PincerBehaviorProfile profile,Vector2 position,OracleRandom random,
        Func<bool> spawn,Action<Vector2,ICollection<RoomEntitySpawn>> dig,Func<PincerCharacter?>? parent=null)
    {
        AssetRoot = record.AssetRoot;
        _profile = profile;
        Record=record;_random=random;_spawn=spawn;_dig=dig;_parent=parent;
        InitializeEnemy(position,EnemyCharacterConfiguration.FromImported(record), deferNativeInitialization: true);Visible=false;
    }
    internal bool Hit(Vector2 origin,int damage)
    {
        if(!TakeDeferredNoKnockbackHit(origin,damage))return false;
        DeferNativeHitStatus();return true;
    }
    internal void BeginEmberHit(int damage)
    {
        const int burnStunUpdates = 90; // collisionEffects.s ENEMYDMG_2c
        Health = Math.Max(0, Health - damage);
        if (Health == 0) _collision = false;
        InvincibilityCounter = -burnStunUpdates;
        _stun = burnStunUpdates;
        DeferNativeHitStatus();
    }

    internal void ReleaseBurn()
    {
        // flame.s restores HP and leaves one last stun update before the head resumes.
        InvincibilityCounter = 0;
        _stun = 1;
    }

    internal void BeginPegasusHit()
    {
        const int stunUpdates = 240, invincibilityUpdates = 16; // ENEMYDMG_38
        _stun = stunUpdates;
        InvincibilityCounter = -invincibilityUpdates;
    }

    internal void UpdateFrame(Vector2 link,int frame,ICollection<RoomEntitySpawn> spawns, Vector2? aimTarget = null)
    {
        if(IsDead)return;
        try
        {
            bool hit=NativeHitPending;
            bool stunned=State!=0 && !hit && !HasActiveKnockback && Health>0 && _stun!=0;
            if(stunned)
            {int z=ZFixed;Position=EnemyStunMotion.Update(Position,State,frame,ref _stun,ref z,ref _speedZ);ZFixed=z;}
            if(BeginFrame(advanceInvincibility:false,continueDuringHitAndKnockback:true) || stunned)return;
            if (InitializationPending)
            {
                ConsumeNativeStandardInit(_random);
                CollisionMode = ObjectCollisionDatabase.For(AssetRoot).EnemyMode(Record.Id);
                if (Record.SubId != Spawner)
                {
                    State = InitializePart;
                    Speed = Record.SubId;
                    return;
                }
                State = AwaitSlots;
            }
            if (Record.SubId == Spawner)
            {
                if (!_spawn()) return;
                Spawned = true;
                Finish();
                return;
            }
            if (Record.SubId >= FirstBody) UpdateBody();
            else UpdateHead(link, aimTarget ?? link, spawns);
        }
        finally {AdvanceInvincibilityCounter();}
    }

    private void UpdateBody()
    {
        var parent = _parent?.Invoke();
        if (State == InitializePart)
        {
            if (parent is null) throw new InvalidOperationException("pincer.s: initializing body lost relatedObj1 ENEMY$45.");
            _origin = parent.Position.Floor();
            State = FollowHead;
            SetAnimation(_profile.BodyAnimation);
            return;
        }
        if (parent is null || parent.IsDead)
        {
            BodyDeleted = true;
            Finish();
            return;
        }
        Angle = parent.Angle;
        InvincibilityCounter = parent.InvincibilityCounter;
        if (parent.State >= Extend) Visible = parent.Visible;
        // pincer_body_updateExtendedAmount truncates to quarters before scaling.
        int quarters = _profile.Slots - Record.SubId + 1;
        Extended = parent.Extended / _profile.Slots * quarters;
        UpdatePosition();
    }

    private void UpdateHead(Vector2 link, Vector2 aimTarget, ICollection<RoomEntitySpawn> spawns)
    {
        switch (State)
        {
            case InitializePart:
                _origin = Position.Floor();
                State = WaitForLink;
                return;
            case WaitForLink:
                int distance = Math.Abs((int)link.Y - (int)Position.Y) + Math.Abs((int)link.X - (int)Position.X);
                if (distance >= _profile.ApproachDistance) return;
                State = Warn;
                Visible = true;
                return;
            case Warn:
                if (AnimationParameter != AttackSignal)
                {
                    AdvanceAnimation();
                    return;
                }
                State = Extend;
                _collision = true;
                Extended = 0;
                _dig(Position.Floor(), spawns);
                Angle = OracleObjectMovement.Shared.RelativeAngle(Position, aimTarget);
                int pose = ((Angle + AnglesPerPose / 2) & PoseAngleMask) / AnglesPerPose;
                SetAnimation(FirstHeadAnimation + pose);
                return;
            case Extend:
                UpdatePosition();
                // the limit is exclusive. The hold keeps the last position below it.
                if (Extended + _profile.ExtendStep < _profile.ExtendLimit)
                {
                    Extended += _profile.ExtendStep;
                    return;
                }
                State = Hold;
                Counter1 = _profile.HoldUpdates;
                return;
            case Hold:
                if (DecrementCounter()) State = Retract;
                return;
            case Retract:
                UpdatePosition();
                if (--Extended != 0) return;
                State = Cooldown;
                Counter1 = _profile.CooldownUpdates;
                _collision = false;
                Visible = false;
                return;
            case Cooldown:
                if (!DecrementCounter()) return;
                State = WaitForLink;
                Position = _origin + Position - Position.Floor();
                SetAnimation(EyesAnimation);
                return;
            default:
                throw new InvalidOperationException($"pincer.s $45:${Record.SubId:x2}: unsupported state ${State:x2}.");
        }
    }

    private bool DecrementCounter() {Counter1=(Counter1-1)&255;return Counter1==0;}
    private void UpdatePosition()
    {
        Vector2I offset=MovementCircleArcOffset(Extended,Angle);
        Position=new Vector2(((int)_origin.X+offset.X)&255,((int)_origin.Y+offset.Y)&255)+Position-Position.Floor();
    }
}
