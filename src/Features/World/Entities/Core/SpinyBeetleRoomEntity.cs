
namespace Oracles;

internal sealed class SpinyBeetleRoomEntity
    : CombatEnemyRoomEntityAdapter<SpinyBeetleCharacter>,
        IFixedRoomEntity, IScreenTransitionPreloadRoomEntity, IPostObjectMeleeCollisionRoomEntity
{
    private readonly Action<int> _soundRequested;
    public bool MeleeReportsContact => true;
    // spinyBeetle.s uses ENEMY_BEAMOS's active-collision mask under a rock.
    public override int DimitriCollisionType => Entity.ProtectedByRock ? EnemyId.Beamos : base.DimitriCollisionType;
    protected override int GaleCollisionMode => Entity.CoverProtects || Entity.ProtectedByRock
        ? Entity.CoverData.Mode : base.GaleCollisionMode;

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.InitializeState();
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public SpinyBeetleRoomEntity(
        SpinyBeetleCharacter beetle,
        EnemyCombatSourceDescriptor combatSource,
        Action<int> soundRequested)
        : base(
            beetle,
            beetle.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(
                combatSource,
                beetle,
                beetle.Record.DamageQuarters,
                beetle.TakeSwordHit,
                beetle.TakeBurnHit,
                beetle.ApplySwordKnockback,
                soundRequested,
                acceptedHitSound: 0))
    {
        _soundRequested = soundRequested;
    }

    public override bool FreezesDuringSeedBurn => false;

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame.Player);

    public override void HandleLinkContact(Player player)
    {
        if (!player.EnemyContactHeightOverlaps(CollisionZ))
            return;
        Entity.RegisterLinkContact(player.EnemyContactPosition);
        base.HandleLinkContact(player);
    }

    public override bool ApplySwordHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int damage,
        EnemyKnockbackStrength knockbackStrength,
        ICollection<RoomEntitySpawn> spawns)
    {
        bool struckCover = Entity.CoverProtects;
        bool hit = base.ApplySwordHit(
            hitbox,
            sourcePosition,
            damage,
            knockbackStrength,
            spawns);
        if (hit) Entity.DeferNativeHitStatus(); // enemyCode1b returns on the weapon JUST_HIT visit.
        if (hit && struckCover && SeedBurning)
            CancelSeedBurn();
        if (hit && !struckCover)
            _soundRequested(SoundId.SndDamageEnemy);
        return hit;
    }
}
