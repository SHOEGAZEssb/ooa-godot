
namespace Oracles;

internal sealed class StalfosRoomEntity
    : CombatEnemyRoomEntityAdapter<StalfosCharacter>, IFixedRoomEntity, IScreenTransitionPreloadRoomEntity, INativeObjectGraphicsInitialization,
        IPostObjectMeleeCollisionRoomEntity, ILinkSwordStateAwareRoomEntity
{
    private readonly Func<bool> _canSpawnPart;
    private int _meleeCollision = ItemCollisionType.L1Sword;
    public bool MeleeReportsContact { get; private set; }

    public void SetLinkSwordState(SwordActionState state, int level, int? itemCollisionType = null) =>
        _meleeCollision = itemCollisionType ?? SwordCollision.Type(state, level);

    public override bool ApplySwordHit(Rect2 bounds, Vector2 origin, int damage, EnemyKnockbackStrength strength,
        ICollection<RoomEntitySpawn> spawns)
    {
        MeleeReportsContact = false;
        if (Entity.NativeHitPending || WeaponCollisionEffect(_meleeCollision, bounds) is not int effect)
            return false;
        if (effect == CollisionEffect.None) return true;
        var recoil = CollisionKnockback(_meleeCollision, effect);
        if (!CombatDescriptor.Combat.ApplyDamageAfterCollision(origin, damage, recoil, spawns, CombatDescriptor.CountsAsEnemy))
            return false;
        Entity.DeferNativeHitStatus();
        MeleeReportsContact = true;
        return true;
    }
    public StalfosRoomEntity(
        StalfosCharacter stalfos,
        EnemyCombatSourceDescriptor combatSource,
        Action<int> soundRequested,
        Func<bool>? canSpawnPart = null)
        : base(
            stalfos,
            stalfos.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(
                combatSource,
                stalfos,
                stalfos.Record.DamageQuarters,
                stalfos.TakeSwordHit,
                damage => stalfos.TakeSwordHit(Vector2.Zero, damage),
                stalfos.ApplySwordKnockback,
                soundRequested), collisionZ: () => stalfos.ZFixed >> 8)
    { _canSpawnPart = canSpawnPart ?? (static () => true); }

    public byte? PendingGraphicsHeader => Entity.InitializationPending
        ? EnemyDefinitionDatabase.For(Entity.Record.AssetRoot).GraphicsHeader(EnemyId.Stalfos) : null;

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        // the scroll dispatch admits state zero, but retains its first RNG and movement
        // decisions until the next eligible object pass. State zero needs no Link target.
        if (Entity.InitializationPending) Entity.UpdateFrame(Vector2.Zero);
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.UpdateFrame(frame.Player.Position, frame.Player.StartedItemAnimationThisUpdate, _canSpawnPart,
            frame.LinkTarget ?? frame.Player.EnemyContactPosition))
            spawns.Add(new StalfosBoneSpawn(OracleObjectMath.ToPixelPosition(Entity.Position), Entity.ZFixed >> 8));
    }

}

internal sealed record StalfosBoneSpawn(Vector2 Position, int ZHigh = 0) : RoomEntitySpawn;
