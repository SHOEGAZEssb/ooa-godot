
namespace Oracles;

internal sealed class PumpkinHeadBossRoomEntity : INativeEnemyRoomEntity, IFixedRoomEntity,
    ILinkContactEntity, ISwordHittableRoomEntity, ISeedHittableRoomEntity,
    IRoomEntityLifetime, IRoomEnemyCounterEntity, IRoomEnemyOutcomeSource,
    IBraceletInteractableRoomEntity,
    IObjectCollisionHeightRoomEntity, IUpdatesDuringDialogueRoomEntity,
    IUpdatesDuringRoomEntityFreeze, IScreenTransitionPreloadRoomEntity,
    INativeObjectGraphicsInitialization, ITasEnemySlotIdentity
{
    private readonly PumpkinHeadBoss _boss;
    private readonly int _damage;
    private readonly EnemyCombatSourceDescriptor _source;
    private bool _outcomeTaken;
    internal PumpkinHeadBossRoomEntity(
        PumpkinHeadBoss boss,
        int damage, EnemyCombatSourceDescriptor source)
    {
        _boss = boss;
        _damage = damage;
        _source = source;
    }

    public Node2D Node => _boss;
    public bool Finished => _boss.IsDead;
    public bool CountsAsEnemy => !_boss.IsDead;
    public bool UpdatesDuringDialogue => _boss.InitializationPending;
    public bool UpdatesDuringRoomEntityFreeze => _boss.InitializationPending;
    EnemyCombatSourceDescriptor? ITasEnemySlotIdentity.Source => _source;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => _boss.InitializationPending
        ? EnemyDefinitionDatabase.For(_source.AssetRoot).GraphicsHeader(_source.Id) : null;
    public int CollisionZ => _boss.CollisionZ;

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        _boss.UpdateFrame(frame.Player, spawns, frame.Counter, frame.LinkTarget ?? frame.Player.EnemyContactPosition);
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        _boss.PrepareForScreenTransition();
        return ScreenTransitionPresentation.Hidden;
    }
    public void HandleLinkContact(Player player) => _boss.HandleLinkContact(player, _damage);
    public bool ApplySwordHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int damage,
        EnemyKnockbackStrength knockbackStrength,
        ICollection<RoomEntitySpawn> spawns) =>
        _boss.ApplySwordHit(hitbox, sourcePosition, damage, spawns);
    public SeedHitResult ApplySeedHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int seedItem,
        ICollection<RoomEntitySpawn> spawns) =>
        seedItem == ItemId.MysterySeed && _boss.CollisionBounds.Intersects(hitbox)
            ? SeedHitResult.Activate
            :
        seedItem == ItemId.EmberSeed &&
        _boss.ApplySwordHit(hitbox, sourcePosition, 2, spawns)
            ? SeedHitResult.Consume
            : seedItem == ItemId.ScentSeed &&
                _boss.ApplySwordHit(hitbox, sourcePosition, 2, spawns)
                ? SeedHitResult.Activate
            : SeedHitResult.None;
    public bool TryUseBracelet(
        Player player,
        Vector2I releaseDirection) =>
        _boss.TryUseBracelet(player, releaseDirection);

    public bool TryTakeEnemyOutcome(out RoomEnemyOutcome outcome)
    {
        if (!Finished || _outcomeTaken)
        {
            outcome = default;
            return false;
        }

        _outcomeTaken = true;
        outcome = RoomEnemyOutcome.BossTeardown(killableEnemyIndex: 0);
        return true;
    }

    public void SetTransitionDrawOffset(Vector2 offset) =>
        _boss.SetTransitionDrawOffset(offset);
}

// Each follower owns its ENEMY slot and state-zero admission. The encounter
// shares presentation and combat data with the body; shadow allocation never
// gates these two original handler visits.
internal sealed class PumpkinHeadFollowerRoomEntity(PumpkinHeadBoss boss, EnemyCombatSourceDescriptor source)
    : INativeEnemyRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity,
      INativeObjectGraphicsInitialization, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
      ITasEnemySlotIdentity
{
    public Node2D? PresentationNode => null;
    public bool Finished => boss.IsDead;
    public bool UpdatesDuringDialogue => boss.IntroState(source.SubId) == 0;
    public bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => UpdatesDuringDialogue
        ? EnemyDefinitionDatabase.For(source.AssetRoot).GraphicsHeader(source.Id) : null;
    EnemyCombatSourceDescriptor? ITasEnemySlotIdentity.Source => source;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (UpdatesDuringDialogue) boss.UpdateFollowerIntro(source.SubId);
        return ScreenTransitionPresentation.Hidden;
    }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => boss.UpdateFollowerIntro(source.SubId);
    internal PumpkinHeadBoss Boss => boss;
    internal int SubId => source.SubId;
}
