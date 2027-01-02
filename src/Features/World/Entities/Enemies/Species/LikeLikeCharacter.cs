
namespace Oracles;

internal partial class LikeLikeCharacter : SwitchHookEnemyCharacter, ITerrainShadowSource
{
    internal override bool InitializationPending => State == 0;

    int? ITerrainShadowSource.TerrainShadowZHigh => ZFixed >> 8;
    internal LikeLikeBehaviorProfile Behavior { get; private set; } = null!;
    private OracleRandom _random = null!;
    private OracleRoomData _room = null!;
    private EnemyTerrainMovement _movement = null!;
    private bool _enabled;
    private bool _hitPending;
    private bool _capturePending;
    private bool _propertiesLoaded;
    private int _stun;
    private int _speedZ;
    private RoomEntityManager? _world;
    private Func<int,Vector2,LikeLikeCharacter,IRoomEntity?>? _spawnChild;
    private LikeLikeCharacter? _spawner;
    private int _children;
    private IReadOnlyList<Vector2>? _spawnPositions;
    private int StateOffset => Record.SubId is 2 or 3 ? 1 : 0;
    internal int SpawnedChildren => _children;
    internal bool IsSpawner => Record.SubId==1;
    internal void BindSpawner(RoomEntityManager world,Func<int,Vector2,LikeLikeCharacter,IRoomEntity?> spawn)
    { _world=world;_spawnChild=spawn;if(IsSpawner)_spawnPositions=LikeLikeSpawnPositions.For(AssetRoot); }
    internal void BindParent(LikeLikeCharacter parent) => _spawner=parent;
    internal void NotifyDeletion()
    {
        if(_spawner==null)return;
        _spawner._children=(_spawner._children-1)&255;
        _spawner=null;
    }
    internal ImportedEnemyDefinition Record { get; private set; }
    internal int State { get; private set; }
    internal int Counter1 { get; private set; }
    internal int Counter2 { get; private set; }
    internal int Angle { get; private set; }
    internal int ZFixed { get; set; }
    internal int StunCounter => _stun;
    internal override void ApplyBoomerangStun(int updates) => _stun = updates;
    internal bool PendingHit => _hitPending || _capturePending;
    internal override bool CollisionEnabled => base.CollisionEnabled && _enabled && State != 3;
    protected override Vector2 AnimationDrawOffset => base.AnimationDrawOffset + Vector2.Down * (ZFixed >> 8);

    internal void Initialize(ImportedEnemyDefinition record, OracleRoomData room, Vector2 position, OracleRandom random)
    {
        AssetRoot = record.AssetRoot;
        if (record.Id != EnemyId.LikeLike || record.SubId is < 0 or > 3)
            throw new NotSupportedException($"likelike.s: handler requires $24:$00..03, got ${record.Id:x2}:${record.SubId:x2}.");
        Behavior = LikeLikeBehaviorProfile.For(AssetRoot);
        Record = record; _room = room; _random = random;
        InitializeEnemy(position, EnemyCharacterConfiguration.FromImported(record), positionedOam: true, deferNativeInitialization: true);
        _movement = new(this, room);
        ConfigureSwordKnockback(room, EnemyKnockbackMotion.Terrain, checksHazards: true,
            nativeSpeed: () => Behavior.SpeedRaw);
        ConfigureHazards(room, zPosition: () => ZFixed);
        Visible = false;
    }

    internal void InitializeState()
    {
        if (State != 0) return;
        InitializeCommonProperties();
        State = 8;
        Visible = (Record.SubId&1)==0;
        ZIndex = ObjectDrawPriority.BehindLinkZIndex;
    }

    private void InitializeCommonProperties()
    {
        if (_propertiesLoaded) return;
        ConsumeNativeStandardInit(_random); // properties and var3d before enemyCode24, including hazards.
        _propertiesLoaded = true;
    }

    internal void MarkCapture() => _capturePending = true;
    internal void ClearSeedStun() => _stun = 0;

    internal void UpdateFrame(Player player, bool buttonPressed, int frameCounter, Action shieldLost)
    {
        if (IsDead) return;
        try
        {
            if (State == 0) InitializeCommonProperties();
            bool stunned = State != 0 && !PendingHit && !HasActiveKnockback && Health > 0 && _stun != 0;
            if (stunned)
            {
                int z = ZFixed;
                Position = EnemyStunMotion.Update(Position, State, frameCounter, ref _stun, ref z, ref _speedZ);
                ZFixed = z;
            }
            // the original deliberately checks GLOBAL Link state, not an
            // owner pointer. This precedes common hazard/status dispatch.
            if (player.EnemyGrabActive && (ZFixed >> 8) >= 0 &&
                _room.GetTerrainInfo(OracleObjectMath.ToPixelPosition(Position) + new Vector2(0,5)).Hazard != HazardType.None)
                ReleaseLink(player);
            if (ContinueHazard() || CheckHazards()) return;
            if (State == 0) { InitializeState(); return; }
            if (IsSpawner)
            {
                AdvanceSpawner(player);
                return;
            }
            if (_capturePending)
            {
                _capturePending = false;
                if (LinkWallProbe.Shared.SurroundedByWalls(Position, (_room.TilesetFlags & (int)TilesetFlags.Sidescroll) != 0, _room.IsSolid))
                { ReleaseLink(player); return; }
                State = 11+StateOffset; Counter1 = 0; Counter2 = Behavior.HoldFrames;
                _enabled = false;
                player.CopyLikeLikePosition(Position,ZFixed>>8);
                RestartAnimation(1);
                ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex;
                return;
            }
            if (_hitPending) { _hitPending = false; return; }
            if (HasActiveKnockback) { BeginFrame(advanceInvincibility: false); return; }
            if (Health == 0) { Finish(); return; }
            if (stunned) return;
            if(Record.SubId is 2 or 3 && State is 8 or 9)
            {
                AdvanceEnteringChild();
                return;
            }
            if(Record.SubId==3&&State==12)
            {
                int z=ZFixed;
                OracleObjectMath.UpdateSpeedZ(ref z,ref _speedZ,8);
                ZFixed=z;
                player.CopyLikeLikeHeight(ZFixed>>8);
            }
            switch (State==3?State:State-StateOffset)
            {
                case 3:
                    if (AdvanceHookLanding(ref _speedZ)) State = 9+StateOffset;
                    return;
                case 8:
                    _enabled = true;
                    State = 9;
                    goto case 9;
                case 9:
                    var roll = _random.Next();
                    Angle = roll.High & Behavior.AngleMask;
                    Counter1 = Behavior.DurationBase + (roll.Low & Behavior.DurationMask);
                    State = 10+StateOffset;
                    break;
                case 10:
                    Counter1 = (Counter1 - 1) & 0xff;
                    if (Counter1 == 0 || !_movement.MoveAtAngle(Angle, Behavior.SpeedRaw, allowHoles: false)) State = 9+StateOffset;
                    break;
                case 11:
                    if (--Counter2 != 0)
                    {
                        if (buttonPressed) Counter1 = (Counter1 + 1) & 0xff;
                        break;
                    }
                    Counter2 = Behavior.CooldownFrames; State = 12+StateOffset;
                    if (Counter1 < Behavior.ShieldEscapePresses && player.Inventory.HasTreasure(TreasureId.Shield))
                    {
                        player.Inventory.LoseTreasure(TreasureId.Shield);
                        shieldLost();
                    }
                    Angle = _random.Next().Value & Behavior.AngleMask;
                    ZIndex = ObjectDrawPriority.BehindLinkZIndex;
                    ReleaseLink(player);
                    return;
                case 12:
                    if (--Counter2 == 0) { State = 9+StateOffset; _enabled = true; }
                    else if (!_movement.MoveAtAngle(Angle, Behavior.SpeedRaw, allowHoles: false))
                        Angle = _random.Next().Value & Behavior.AngleMask;
                    break;
                default: throw new NotSupportedException($"likelike.s:$24:$00 state ${State:x2} is not represented.");
            }
            AdvanceAnimation();
        }
        finally { AdvanceInvincibilityCounter(); QueueRedraw(); }
    }

    private void AdvanceSpawner(Player player)
    {
        var world=_world??throw new InvalidOperationException("Like-like spawner requires its room owner.");
        if(State==8)
        {
            State=9;Counter1=1;_children=0;
            foreach(var child in world.Entities<LikeLikeCharacter>().Where(x=>x.Record.SubId==0&&!x.IsDead))
            {child.BindParent(this);_children++;}
            return;
        }
        if(State==9)
        {
            Vector2 link=player.EnemyContactPosition;
            if(((int)link.Y-16&255)>=0x60||((int)link.X-16&255)>=0x80)return;
            State=10;
        }
        if(--Counter1!=0)return;
        Counter1=1;
        if(_children>=6)return;
        int choice=_random.Next().Value&2;
        if(_room.Id is not(0x40 or 0x50 or 0x51))return;
        if(_room.Id==0x51)choice|=4;
        bool fromTop=_room.Id==0x50;
        Vector2 position=fromTop?Vector2.Zero:_spawnPositions![choice/2];
        if(_spawnChild!(fromTop?3:2,position,this)!=null){_children++;Counter1=120;}
    }

    private void AdvanceEnteringChild()
    {
        if(State==8)
        {
            if(Record.SubId==2)
            {
                State=9;Angle=Position.Y==136?0:8;Counter1=45;return;
            }
            int packed=(_random.Next().Value&0x77)+1;
            Vector2 center=OracleRoomData.MetatileCenter(packed);
            if(_room.GetTerrainInfo(center).Collision!=0)return;
            Position=center;ZFixed=ZAboveScreen(-(int)(_world?.ToScreen(Vector2.Zero).Y??0),8,ZFixed);
            _speedZ=0x200;State=9;_enabled=true;Visible=true;ZIndex=ObjectDrawPriority.InFrontOfLinkZIndex;
            return;
        }
        if(Record.SubId==2)
        {
            if(--Counter1==0){State=10;_enabled=true;}
            else Position=ApplyMovementSpeed(OracleObjectPosition.FromPixels(Position),Behavior.SpeedRaw,Angle).PrecisePosition;
        }
        else
        {
            int z=ZFixed;
            if(OracleObjectMath.UpdateSpeedZ(ref z,ref _speedZ,8))
            {State=10;ZIndex=ObjectDrawPriority.BehindLinkZIndex;}
            ZFixed=z;
        }
        AdvanceAnimation();
    }

    private void ReleaseLink(Player player)
    { player.ReleaseLikeLikeGrab(); RestartAnimation(0); }

    internal override bool TakeSwordHit(Vector2 sourcePosition, int damage)
    {
        if (!CollisionEnabled || InvincibilityCounter != 0 || PendingHit) return false;
        Health = Math.Max(0, Health - Math.Max(1, damage));
        if (Health == 0) _enabled = false;
        InvincibilityCounter = SwordInvincibilityFrames;
        _hitPending = true;
        return true;
    }

    internal void BeginEmberHit()
    {
        Health = Math.Max(0, Health - 2);
        if (Health == 0) _enabled = false;
        _hitPending = true;
        InvincibilityCounter = -90;
        _stun = 90;
    }
    internal void BeginPegasusHit()
    {
        // ENEMYDMG_38=$29 has no bit6: it does not publish JUST_HIT.
        InvincibilityCounter = -16; _stun = 240;
    }

    private protected override bool HookStateActive => State == 3;
    private protected override int HookZFixed { get => ZFixed; set => ZFixed = value; }
    private protected override void EnterSwitchHookState() => State = 3;
    private protected override void ClearSwitchHookStun() => _stun = 0;
}
