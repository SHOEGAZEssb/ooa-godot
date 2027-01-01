
namespace Oracles;

// bushOrRock.s: ENEMY $58 is an uncounted, independently dispatched child.
// Its carried lifetime survives detachment and the original parent's death.
internal sealed partial class SpinyBeetleCoverCharacter : EnemyCharacter, ISwitchHookEnemy
{
    internal CoveredEnemyCharacter Parent { get; }
    private readonly OracleRandom _random;
    private readonly Texture2D _texture, _damageTexture;
    private OracleRoomData _room;
    private readonly BraceletDatabaseRecord _bracelet;
    private readonly BombRecord _throwing;
    private readonly System.Action<Rect2,int,int,int> _applyThrownHit;
    private CarriedObjectMotion _motion;
    private bool _detached, _held, _thrown;
    private bool _initialized;
    private bool _burnCollisionDisabled;
    private int _stunCounter, _speedZ;
    internal int ZFixed { get; set; }
    private int _hookSubstate, _hookZ, _hookSpeedZ;
    internal override bool InitializationPending => !_initialized;
    internal EnemyCoverSettings Settings { get; }
    internal int RawDamage { get; }
    internal bool RockCollision { get; }
    internal bool Grabbable => Settings.AllowsGrab && _initialized && !_detached && !_held && !IsDead;
    internal bool Held => _held;
    internal bool NativeAttached => _initialized && !_detached && !_held && !_thrown && !SwitchHookHeld;
    // objectMimicBgTile uses OBJ6, not the ITEM_BRACELET copy's OBJ7.
    internal int NativeCoverOamFlags => DrawsDamagePalette ? 0x0d : 0x0e;
    internal bool Thrown => _thrown;
    internal Vector2I ThrowDirection => _motion.Direction;
    internal void EnterRoom(OracleRoomData room) => _room = room;
    internal int ZHigh => SwitchHookHeld ? _hookZ >> 8 : _held || _thrown ? _motion.ZFixed >> 8 : ZFixed >> 8;
    internal override bool CollisionEnabled => _initialized && !IsDead && Health > 0 &&
        !_detached && !_burnCollisionDisabled && !SwitchHookHeld && !NativeHitPending;

    internal SpinyBeetleCoverCharacter(CoveredEnemyCharacter parent, EnemyCoverSettings settings, OracleRandom random,
        OracleRoomData room, BraceletDatabaseRecord bracelet, BombRecord throwing,
        System.Action<Rect2,int,int,int> applyThrownHit)
    {
        AssetRoot = room.AssetRoot;
        Settings = settings;
        var covers = EnemyCoverData.For(AssetRoot);
        RockCollision = settings.Mode == covers.RockMode;
        RawDamage = covers.Stats.RawDamage;
        Parent = parent; _random = random;
        _texture = parent.CoverTexture;
        _damageTexture = room.BuildMimickedMetatileTexture(settings.Tile, spritePalette: 5);
        _room = room; _bracelet = bracelet; _throwing = throwing;
        _applyThrownHit = applyThrownHit; _motion = new(parent.Position.Floor());
        InitializeEnemy(parent.Position.Floor(), EnemyCharacterConfiguration.FromImported(
            covers.Stats with { SubId = settings.SubId }));
        Visible = false;
    }

    internal void InitializeState(Player? player)
    {
        if (_initialized) return;
        _random.Next();
        _initialized = true;
        Visible = true;
        FollowParent(player);
    }

    private void FollowParent(Player? player)
    {
        Position = Parent.Position.Floor();
        ZFixed = (Parent.CoverZ << 8) | (ZFixed & 255);
        if (player is not null)
            ZIndex = ObjectDrawPriority.RelativeToLink(Position.Y, player, ZHigh);
        QueueRedraw();
    }

    internal void UpdateFrame(Player player, int frame, ICollection<RoomEntitySpawn> spawns, Action clearScrollRetention)
    {
        if (!_initialized) { InitializeState(player); return; }
        if (!_detached && Parent.IsDead) { Finish(); return; }
        bool justHit = NativeHitPending;
        bool stunned = !justHit && Health > 0 && _stunCounter != 0;
        if (stunned)
        {
            int z = ZFixed;
            Position = EnemyStunMotion.Update(Position,8,frame,ref _stunCounter,ref z,ref _speedZ);
            ZFixed = z;
        }
        BeginFrame();
        // enemyCode58 continues state8 on JUST_HIT even at zero health;
        // its destruction branch runs on the following normal status visit.
        if (Health == 0 && !justHit) { Destroy(spawns); return; }
        if (stunned) return;
        if (SwitchHookHeld)
        {
            if (_hookSubstate == 0) { Detach(); _hookSubstate = 1; }
            else if (_hookSubstate == 3 && OracleObjectMath.UpdateSpeedZ(ref _hookZ, ref _hookSpeedZ, 0x20)) Destroy(spawns);
            QueueRedraw(); return;
        }
        if (_held)
        {
            // state_grabbed substate 0 clears the reference on the child's slot visit.
            // a parent in an earlier slot has already taken its covered update.
            if (!_detached) Detach();
            UpdateHeldPosition(player);
        }
        else if (_thrown)
        {
            clearScrollRetention(); // bushOrRock.s: state_grabbed substate 2 clears enabled bit 1.
            if (Position.X < 0 || Position.X >= _room.Width || Position.Y < 0 || Position.Y >= _room.Height)
            { Finish(); return; }
            if (_motion.AdvanceHorizontal(_throwing,_room,ApplyMovementSpeed,breakOnCollision:true) || _motion.AdvanceVertical(_bracelet))
            {
                Position = _motion.GroundPosition.Floor();
                var hazard = _room.GetTerrainInfo(Position).Hazard;
                if (hazard is HazardType.Water or HazardType.Lava) { spawns.Add(new EnemySplashSpawn(Position,hazard)); Finish(); }
                else if (hazard == HazardType.Hole) { spawns.Add(new FallingDownHoleSpawn(Position)); Finish(); }
                else Destroy(spawns);
                return;
            }
            Position = _motion.GroundPosition;
            _applyThrownHit(CarriedObjectMotion.CollisionBounds(Position.Floor(),_bracelet),ZHigh,_bracelet.CollisionZRadius,_bracelet.Damage);
        }
        else { FollowParent(player); return; }
        ZIndex = _held ? ObjectDrawPriority.InFrontOfLinkZIndex : ObjectDrawPriority.RelativeToLink(Position.Y,player,ZHigh);
        QueueRedraw();
    }

    internal bool BreakCover(Vector2 sourcePosition, int damage)
    {
        if (!CollisionEnabled || RockCollision || InvincibilityCounter != 0) return false;
        Health = System.Math.Max(0, Health - damage);
        ApplySwordNoKnockback(sourcePosition, EnemyKnockbackStrength.Normal);
        DeferNativeHitStatus(); return true;
    }
    internal void BeginBurn(int damage)
    {
        _stunCounter = ApplySeedDamageStatus(ember: true, damage);
        _burnCollisionDisabled = Health == 0;
    }
    internal void ReleaseBurn() { InvincibilityCounter = 0; _stunCounter = 1; }
    private void Destroy(ICollection<RoomEntitySpawn> spawns)
    {
        if (!_detached && GodotObject.IsInstanceValid(Parent) && !Parent.IsDead) Detach();
        spawns.Add(Settings.Debris switch
        {
            InteractionId.GrassDebris => new GrassDebrisSpawn(Position),
            InteractionId.RockDebris => new RockDebrisSpawn(Position),
            _ => throw new NotSupportedException($"ENEMY $58:${Settings.SubId:x2} debris ${Settings.Debris:x2}.")
        });
        Finish();
    }
    private void Detach()
    {
        if (_detached) return;
        _detached = true;
        Parent.DetachCover();
    }
    internal void UpdateHeldPosition(Player player)
    {
        if (!_held) return;
        _motion.Hold(player); Position = _motion.GroundPosition; QueueRedraw();
    }
    internal bool UseBracelet(Player player, Vector2I direction)
    {
        if (_held)
        {
            _held = false; _thrown = true; _motion.Release(player,direction,_bracelet); return true;
        }
        if (!Grabbable || player.IsCarryingObject || player.CutsceneControlled) return false;
        Vector2 delta = Position - (player.Position + (Vector2)player.FacingVector * 6);
        if (Mathf.Abs(delta.X) >= 13 || Mathf.Abs(delta.Y) >= 13) return false;
        _held = true;
        player.BeginCarriedObjectPose();
        return true;
    }
    public override void _Draw()
    {
        if (!Visible || IsDead) return;
        DrawTexture(DrawsDamagePalette ? _damageTexture : _texture, new Vector2(-8,-8 + ZHigh) + TransitionDrawOffset);
    }
    public bool SwitchHookHeld { get; private set; }
    public Vector2 SwitchHookPosition => Position;
    public void BeginSwitchHook(Vector2 linkPosition) { SwitchHookHeld = true; _hookSubstate = 0; }
    public void CopySwitchHookPosition(Vector2 position, int zHigh)
    { Position = OracleObjectMath.CopyPositionHighRetainingFraction(position, Position); _hookZ = (zHigh << 8) | (_hookZ & 255); }
    public void SwapSwitchHook() => _hookSubstate = 2;
    public void ReleaseSwitchHook() { if (SwitchHookHeld) _hookSubstate = 3; }
}
