
namespace Oracles;

internal sealed class ArrowMoblinRoomEntity
    : CombatEnemyRoomEntityAdapter<ArrowMoblinCharacter>, IFixedRoomEntity, ISomariaBlockCollisionRoomEntity,
      IBoomerangCollisionRoomEntity, IScreenTransitionPreloadRoomEntity, INativeEnemyCounter1RoomEntity,
      IPostObjectMeleeCollisionRoomEntity, ISeedCollisionTarget, IBurningEnemyTarget
{
    private const byte GoldenMoblinBit = 0x02;
    private readonly RoomEntityManager _owner;
    private readonly OracleSaveData? _goldenSave;
    private bool PreviouslyDefeated => Entity.InitializationPending && _goldenSave is { } save &&
        (save.ReadField("wKilledGoldenEnemies") & GoldenMoblinBit) != 0;
    public int Counter1 { get => Entity.Counter; set => Entity.Counter = value; }
    public bool RetainsCounter1AfterDeletion => false;
    protected override bool Stunned => Entity.StunCounter != 0;
    internal ArrowMoblinRoomEntity(
        ArrowMoblinCharacter moblin,
        EnemyCombatSourceDescriptor combatSource,
        Action<int> soundRequested, RoomEntityManager owner)
        : base(
            moblin,
            moblin.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(
                combatSource,
                moblin,
                moblin.Record.DamageQuarters,
                moblin.TakeDeferredSwordHit,
                moblin.TakeBurnHit,
                moblin.ApplySwordKnockback,
                soundRequested), collisionZ: () => moblin.ZFixed >> 8)
    {
        _owner = owner;
        if (moblin.Record.SubId == 2)
            _goldenSave = owner.SaveData;
    }

    public bool MeleeReportsContact => true;

    // collisionEffects.s: ordinary Link contact publishes ENEMYDMG_1c
    // (JUST_HIT without enemy damage or recoil) after damaging Link.
    public override void HandleLinkContact(Player player) => HandleNativeLinkContact(player, Entity.Record.DamageQuarters);

    protected override int SeedStatusBurnEffect => CollisionEffect.Effect34;
    protected override bool SeedStatusDisablesCollision(int effect) =>
        effect is CollisionEffect.Effect34 or CollisionEffect.PegasusSeed || base.SeedStatusDisablesCollision(effect);

    public SeedCollisionResponse ApplySeedCollision(Rect2 bounds, Vector2 origin, SeedRecord seed,
        int collision, ICollection<RoomEntitySpawn> spawns) =>
        ApplyNativeTableSeedCollision(bounds, origin, seed, collision, spawns,
            _owner);

    protected override void BeginSeedStatus(bool ember, int damage) => Entity.BeginSeedStatus(ember, damage);
    protected override void CatchStatusGale(Vector2 origin, Func<byte> random)
    {
        Entity.ClearSeedStun();
        BeginNativeGale(origin, random);
    }

    public int BurnTargetId => Entity.Record.Id;
    public int BurnZFixed { get => Entity.ZFixed; set => Entity.ZFixed = value; }
    public override void ReleaseBurn() => Entity.ReleaseBurn();

    public override bool TryTakeEnemyOutcome(out RoomEnemyOutcome outcome)
    {
        if (!base.TryTakeEnemyOutcome(out outcome)) return false;
        if (_goldenSave is null || outcome.Kind != RoomEnemyOutcomeKind.EnemyDie) return true;
        if (PreviouslyDefeated)
        {
            // moblin_state_uninitialized jumps to enemyDelete, leaving wNumEnemies intact.
            _owner.RetainPlacementCount(CombatDescriptor.Source!.Value.ObjectFlags);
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
