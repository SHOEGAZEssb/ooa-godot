namespace Oracles;

internal sealed partial class DodongoFireballRoomEntity : TransitionOffsetNode2D, IRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IPostObjectLinkContactRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    INativePartHealthRoomEntity, IObjectCollisionHeightRoomEntity
{
    private readonly RoomEntityManager _world;
    private readonly DodongoData _data;
    private readonly EnemyAnimationPlayer _pose;
    private readonly int _angle;
    private bool _initialized, _collisionDisabled;
    private int _shieldInvincibility;
    public Node2D Node => this;
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public bool Finished { get; private set; }
    public int CollisionZ => 0;
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
    public void ClearHealthAndCollision() => _collisionDisabled = true;

    internal DodongoFireballRoomEntity(DodongoFireballSpawn spawn, DodongoData data, RoomEntityManager world)
    {
        _data = data;
        _world = world;
        _angle = spawn.Angle;
        Position = spawn.Position;
        Visible = false;
        var fire = data.Fireball;
        AssetRoot = fire.AssetRoot;
        _pose = new(this, fire.Animations.Length);
        _pose.Load(OracleGraphicsCache.LoadImage(AssetRoot + $"gfx/{fire.Sprite}.png"), fire.Animations, fire.TileBase, fire.Palette);
    }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        // partCode41 ignores the JUST_HIT and DEAD statuses. Only the screen boundary retires it.
        if (_shieldInvincibility != 0) _shieldInvincibility--;
        if (!_initialized)
        {
            _initialized = true;
            int direction = _angle >> 3;
            Position += 4 * Vector2.Down + ((_angle & 8) == 0 ? Vector2.Down : Vector2.Right) * _data.ProjectileOffsets[direction];
            _pose.SetAnimation(direction);
            _world.OnSoundRequested(SoundId.SndLightTorch);
            ZIndex = _angle == 0 ? ObjectDrawPriority.FixedLowPriorityZIndex : ObjectDrawPriority.FixedHighPriorityZIndex;
            Visible = true;
            return;
        }
        Position = NativeObjectMovement.ApplySpeed(_world.RuntimeState, OracleObjectPosition.FromPixels(Position), ObjectSpeed.Speed300, _angle).PrecisePosition;
        if (!OracleObjectMath.IsInsideOriginalScreenBoundary(_world.ToScreen(Position))) { Finished = true; Visible = false; return; }
        _pose.Advance();
        QueueRedraw();
    }
    public void HandleLinkContact(Player player)
    {
        if (!_initialized || Finished || _collisionDisabled || _shieldInvincibility != 0 || !player.EnemyContactHeightOverlaps(0)) return;
        var fire = _data.Fireball;
        Vector2 radii = new(fire.RadiusX, fire.RadiusY);
        Rect2 bounds = new(Position.Floor() - radii, radii * 2);
        int shield = player.Inventory.ShieldLevel;
        if (player.IsUsingShield && player.CanAcceptShieldCollision && ObjectCollisionDatabase.For(AssetRoot).PartEnabled(0x41, shield) &&
            RoomEntityManager.ObjectCollisionXYOverlaps(bounds, player.ShieldCollisionBounds))
        {
            _shieldInvincibility = 28; // collisionEffect1f: ENEMYDMG_34
            _world.OnSoundRequested(SoundId.SndClink2);
            return;
        }
        if (player.NativeObjectVulnerable && player.OverlapsEnemyCollision(bounds, 0))
            player.ApplyEnemyContactDamage(Position, fire.Damage, RingDamageSource.Generic, 34, 15);
    }
    public override void _Draw()
    {
        if (Visible && !Finished) DrawTexture(_pose.CurrentTexture, new Vector2(-16,-16) + TransitionDrawOffset);
    }
}

internal sealed record DodongoFireballSpawn(Vector2 Position, int Angle) : PartSlotSpawn;
