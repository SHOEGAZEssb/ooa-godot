namespace Oracles;

// PART_TINGLE_BALLOON $44 owns its native slot, sprite, motion and collision.
internal sealed class TingleBalloonPartRoomEntity(TingleRoomEntity parent,
    NpcCharacter sprite, TingleDatabase database) : IRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    IScreenTransitionPreloadRoomEntity, ISwordHittableRoomEntity, IItemCollisionHittableRoomEntity,
    IObjectCollisionHeightRoomEntity
{
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public Node2D Node => sprite;
    public bool Finished { get; private set; }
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
    public int CollisionZ => ZFixed >> 8;

    public void SetTransitionDrawOffset(Vector2 offset) => sprite.SetTransitionDrawOffset(offset);

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (State == 0) Advance();
        return Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Advance();

    private void Advance()
    {
        if (Finished) return;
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

    public bool ApplySwordHit(Rect2 hitbox, Vector2 sourcePosition, int damage,
        EnemyKnockbackStrength knockbackStrength, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished || State != 1 || parent.State != 1 ||
            !new Rect2(Position - new Vector2(4, 4), new Vector2(8, 8)).Intersects(hitbox))
            return false;
        Finished = true;
        sprite.SetScriptVisible(false);
        parent.BalloonPopped();
        spawns.Add(new TingleBalloonExplosionSpawn(
            Position + new Vector2(database.Record.ExplosionXOffset, database.Record.ExplosionYOffset),
            CollisionZ, database.ExplosionVisual));
        return true;
    }

    public bool ApplyItemCollision(RoomEntityItemCollision collision, Rect2 hitbox,
        Vector2 sourcePosition, int damage, ICollection<RoomEntitySpawn> spawns) =>
        database.Record.BalloonAcceptsItemCollision((int)collision) &&
        ApplySwordHit(hitbox, sourcePosition, damage, EnemyKnockbackStrength.Normal, spawns);
}
