
namespace Oracles;

internal sealed class RopeRoomEntity
    : CombatEnemyRoomEntityAdapter<RopeCharacter>, IFixedRoomEntity,
        IScreenTransitionPreloadRoomEntity, INativeEnemyCounter1RoomEntity, IPostObjectMeleeCollisionRoomEntity,
        ISeedCollisionTarget, IBurningEnemyTarget
{
    private readonly RoomEntityManager _owner;
    protected override bool Stunned => Entity.StunCounter != 0;
    protected override bool SeedStatusDisablesCollision(int effect) =>
        effect is CollisionEffect.Burn or CollisionEffect.PegasusSeed || base.SeedStatusDisablesCollision(effect);
    public bool MeleeReportsContact => true;
    public int Counter1 { get => Entity.Counter; set => Entity.Counter = value; }
    public bool RetainsCounter1AfterDeletion => false;
    public RopeRoomEntity(
        RopeCharacter rope,
        EnemyCombatSourceDescriptor combatSource,
        Action<int> soundRequested, RoomEntityManager owner)
        : base(
            rope, rope.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(
                combatSource,
                rope,
                rope.Record.DamageQuarters,
                rope.TakeDeferredSwordHit,
                rope.TakeBurnHit,
                rope.ApplySwordKnockback,
                soundRequested),
            collisionZ: () => rope.ZFixed >> 8)
    { _owner = owner; }

    public override void HandleLinkContact(Player player) => HandleNativeLinkContact(player, Entity.Record.DamageQuarters);

    protected override bool TryApplySwitchHookEffect(int effect, SwitchHookItem hook, Vector2 linkPosition)
    {
        if (effect != CollisionEffect.SwordLowKnockback || !Entity.TakeSwitchHookHit(linkPosition, hook.HitDamage)) return false;
        // enemyStandardUpdate initializes var3e=$01. Effect08 ORs that
        // into item.var2a; it does not clear the item's collision-enable bit.
        hook.NotifyObjectCollision();
        CombatDescriptor.RequestSound(SoundId.SndDamageEnemy);
        return true;
    }

    public SeedCollisionResponse ApplySeedCollision(Rect2 bounds, Vector2 origin, SeedRecord seed,
        int collision, ICollection<RoomEntitySpawn> spawns) =>
        ApplyNativeTableSeedCollision(bounds, origin, seed, collision, spawns, _owner);

    protected override void BeginSeedStatus(bool ember, int damage) => Entity.BeginSeedStatus(ember, damage);
    protected override void CatchStatusGale(Vector2 origin, Func<byte> random)
    { Entity.EnterGaleState(); BeginNativeGale(origin, random); }
    public int BurnTargetId => Entity.Record.Id;
    public int BurnZFixed { get => Entity.ZFixed; set => Entity.ZFixed = value; }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame.Player.Position, frame.ScentSeedTarget,
            OracleObjectMovement.Shared.RelativeAngle(Vector2.Zero, frame.Player.FacingVector) / 8, frame.Counter);

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
        Entity.PrepareForScreenTransition();
}
