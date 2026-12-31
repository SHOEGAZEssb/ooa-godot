namespace Oracles;

// PART_TINGLE_BALLOON $44 owns its native slot, sprite, motion and collision.
internal sealed class TingleBalloonPartRoomEntity(TingleRoomEntity parent,
    NpcCharacter sprite, TingleDatabase database) : IRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IScreenTransitionPreloadRoomEntity, ISwordHittableRoomEntity, IPostObjectItemCollisionRoomEntity,
    IPostObjectMeleeCollisionRoomEntity, ILinkSwordStateAwareRoomEntity, IObjectCollisionHeightRoomEntity
{
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public Node2D Node => sprite;
    public bool Finished { get; private set; }
    internal bool HitPending { get; private set; }
    private int _swordType = ItemCollisionType.L1Sword;
    public bool MeleeReportsContact => true;
    public SwordContactFlags MeleeContactFlags => SwordContactFlags.Part;
    public bool UpdatesDuringDialogue => State == 0;
    public bool UpdatesDuringRoomEntityFreeze => State == 0;
    internal int State { get; private set; }
    internal int Counter { get; private set; }
    internal int SpeedZ { get; private set; }
    internal int ZFixed { get; private set; }
    internal Vector2 Position => sprite.Position;
    internal int AnimationCounter => State == 0 ? 0 : sprite.CurrentAnimationCounter;
    internal bool Visible => sprite.Visible;
    internal int VisibleFlags => sprite.NativeDrawFlags ?? 0;
    internal int NativeRenderOamFlags =>
        (PartGraphicsHeaders.For(sprite.AssetRoot).GetInitialOamFlags(PartId.TingleBalloon) & 0xf8) | sprite.Record.Palette;
    public int CollisionZ => ZFixed >> 8;

    public void SetTransitionDrawOffset(Vector2 offset) => sprite.SetTransitionDrawOffset(offset);

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (State == 0) Advance(spawns);
        return Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Advance(spawns);

    private void Advance(ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        if (HitPending)
        {
            HitPending = false;
            Finished = true;
            sprite.SetScriptVisible(false);
            parent.BalloonPopped();
            spawns.Add(new TingleBalloonExplosionSpawn(
                Position + new Vector2(database.Record.ExplosionXOffset, database.Record.ExplosionYOffset),
                CollisionZ, database.ExplosionVisual));
            return;
        }
        if (State == 0)
        {
            State = 1;
            Counter = database.Record.BalloonCounter;
            SpeedZ = database.Record.BalloonSpeedZ;
            ZFixed = database.Record.InitialZ << 8;
            sprite.SetScriptVisible(true);
            sprite.SetFixedDrawPriority(ObjectDrawPriority.InFrontOfLinkZIndex);
        }
        // State zero falls through to state one. The native handler sets
        // animation 0 once, but never calls partAnimate during bobbing.
        if (--Counter == 0)
        {
            Counter = database.Record.BalloonCounter;
            SpeedZ = unchecked((short)-SpeedZ);
        }
        int z = ZFixed, speed = SpeedZ;
        OracleObjectMath.UpdateSpeedZ(ref z, ref speed, 0);
        ZFixed = z;
        SpeedZ = speed;
        sprite.SetScriptDrawOffset(new Vector2(0, CollisionZ));
        parent.PublishBalloonZ(ZFixed);
    }

    public void SetLinkSwordState(SwordActionState state, int swordLevel, int? itemCollisionType = null) =>
        _swordType = itemCollisionType ?? SwordCollision.Type(state, swordLevel);

    private ObjectCollisionDatabase Collisions => ObjectCollisionDatabase.For(sprite.AssetRoot);
    private bool Contact(Rect2 bounds, int collision)
    {
        var radii = Collisions.PartRadii(database.Record.BalloonPart);
        var radius = new Vector2(radii.RadiusX, radii.RadiusY);
        if (Finished || HitPending || State != 1 || parent.State != 1 ||
            !Collisions.PartEnabled(database.Record.BalloonPart, collision) ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(new(Position - radius, radius * 2), bounds))
            return false;
        // collisionEffects.s sets the PART hit status after the object pass.
        // partCode44 consumes it in the next physical PART dispatch.
        HitPending = true;
        return true;
    }

    public bool ApplySwordHit(Rect2 hitbox, Vector2 sourcePosition, int damage,
        EnemyKnockbackStrength knockbackStrength, ICollection<RoomEntitySpawn> spawns) =>
        Contact(hitbox, _swordType);

    public bool ApplyItemCollision(RoomEntityItemCollision collision, Rect2 hitbox,
        Vector2 sourcePosition, int damage, ICollection<RoomEntitySpawn> spawns) =>
        Contact(hitbox, Collisions.ItemColumn(collision));
}
