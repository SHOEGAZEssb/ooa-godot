
namespace Oracles;

internal sealed class ArrowMoblinRoomEntity
    : CombatEnemyRoomEntityAdapter<ArrowMoblinCharacter>, IFixedRoomEntity, ISomariaBlockCollisionRoomEntity,
      IBoomerangCollisionRoomEntity, IScreenTransitionPreloadRoomEntity, INativeEnemyCounter1RoomEntity,
      IPostObjectMeleeCollisionRoomEntity
{
    private const byte GoldenMoblinBit = 0x02;
    private readonly RoomEntityManager? _owner;
    private readonly OracleSaveData? _goldenSave;
    private bool PreviouslyDefeated => Entity.InitializationPending && _goldenSave is { } save &&
        (save.ReadField("wKilledGoldenEnemies") & GoldenMoblinBit) != 0;
    public int Counter1 { get => Entity.Counter; set => Entity.Counter = value; }
    public bool RetainsCounter1AfterDeletion => false;
    protected override bool Stunned => Entity.StunCounter != 0;
    internal ArrowMoblinRoomEntity(
        ArrowMoblinCharacter moblin,
        EnemyCombatSourceDescriptor combatSource,
        Action<int> soundRequested, RoomEntityManager? owner = null)
        : base(
            moblin,
            moblin.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(
                combatSource,
                moblin,
                moblin.Record.DamageQuarters,
                moblin.TakeSwordHit,
                moblin.TakeBurnHit,
                moblin.ApplySwordKnockback,
                soundRequested), collisionZ: () => moblin.ZFixed >> 8)
    {
        _owner = owner;
        if (moblin.Record.SubId == 2)
            _goldenSave = owner?.SaveData ?? throw new InvalidOperationException("ENEMY $0c:$02 requires the active save.");
    }

    public bool MeleeReportsContact => true;

    public override bool ApplySwordHit(Rect2 hitbox, Vector2 sourcePosition, int damage,
        EnemyKnockbackStrength strength, ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.NativeHitPending || !base.ApplySwordHit(hitbox, sourcePosition, damage, strength, spawns))
            return false;
        // enemyCode20 returns on JUST_HIT before the first recoil update.
        Entity.DeferNativeHitStatus();
        return true;
    }

    public override bool TryTakeEnemyOutcome(out RoomEnemyOutcome outcome)
    {
        if (!base.TryTakeEnemyOutcome(out outcome)) return false;
        if (_goldenSave is null || outcome.Kind != RoomEnemyOutcomeKind.EnemyDie) return true;
        if (PreviouslyDefeated)
        {
            // moblin_state_uninitialized jumps to enemyDelete, leaving wNumEnemies intact.
            _owner!.RetainPlacementCount(CombatDescriptor.Source!.Value.ObjectFlags);
            outcome = RoomEnemyOutcome.SilentDeletion(false);
        }
        else
            _goldenSave.WriteField("wKilledGoldenEnemies", (byte)(_goldenSave.ReadField("wKilledGoldenEnemies") | GoldenMoblinBit));
        return true;
    }

    public bool ApplySomariaBlockCollision(SomariaBlock block, ICollection<RoomEntitySpawn> spawns) =>
        ApplySomariaBlockCollision(block, Entity.Record.RawDamage, Entity.NativeHitPending, spawns);

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.InitializationPending) Entity.UpdateFrame(Vector2.Zero, previouslyDefeated: PreviouslyDefeated);
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        int arrowAngle = Entity.UpdateFrame(
            frame.LinkTarget ?? frame.Player.EnemyContactPosition, frame.ScentSeedTarget, frame.Counter, PreviouslyDefeated);
        if (arrowAngle >= 0)
        {
            spawns.Add(new EnemyArrowSpawn(
                Entity.Position, arrowAngle));
        }
    }
}
