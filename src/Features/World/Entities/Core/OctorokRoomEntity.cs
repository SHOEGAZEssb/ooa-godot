
namespace Oracles;

internal sealed class OctorokRoomEntity
    : CombatEnemyRoomEntityAdapter<OctorokCharacter>, IFixedRoomEntity,
      IBoomerangCollisionRoomEntity, ISomariaBlockCollisionRoomEntity,
      IScreenTransitionPreloadRoomEntity, ISeedCollisionTarget, IBurningEnemyTarget, IGaleSeedTarget
{
    private readonly RoomEntityManager _owner;
    public OctorokRoomEntity(
        OctorokCharacter octorok,
        EnemyCombatSourceDescriptor combatSource,
        Action<int> soundRequested, RoomEntityManager owner)
        : base(
            octorok,
            octorok.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(
                combatSource,
                octorok,
                octorok.Record.DamageQuarters,
                octorok.TakeSwordHit,
                octorok.TakeBurnHit,
                octorok.ApplySwordKnockback,
                soundRequested), collisionZ: () => octorok.ZFixed >> 8)
    { _owner = owner; }


    protected override bool Stunned => Entity.StunCounter != 0;
    protected override bool SeedStatusDisablesCollision(int effect) =>
        effect is CollisionEffect.Burn or CollisionEffect.PegasusSeed || base.SeedStatusDisablesCollision(effect);
    public int BurnTargetId => Entity.Record.Id;
    public int BurnZFixed { get => Entity.ZFixed; set => Entity.ZFixed = value; }
    protected override void BeginSeedStatus(bool ember, int damage) => Entity.BeginSeedStatus(ember, damage);
    protected override void CatchStatusGale(Vector2 origin, Func<byte> random)
    { Entity.EnterGaleState(); BeginNativeGale(origin, random); }
    public SeedCollisionResponse ApplySeedCollision(Rect2 bounds, Vector2 origin, SeedRecord seed,
        int collision, ICollection<RoomEntitySpawn> spawns) =>
        ApplyNativeTableSeedCollision(bounds, origin, seed, collision, spawns, _owner);
    bool IGaleSeedTarget.TryCatchGale(Rect2 bounds, int seedZ, Func<byte> random)
    {
        if (GaleCaught || Entity.NativeHitPending ||
            !RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ, seedZ, 7) ||
            WeaponCollisionEffect(ItemCollisionType.GaleSeed, bounds) != CollisionEffect.GaleSeed)
            return false;
        CatchStatusGale(bounds.GetCenter(), random);
        return true;
    }
    // collisionEffect02 applies ENEMYDMG_1c as well as Link damage.
    public override void HandleLinkContact(Player player) => HandleNativeLinkContact(player, Entity.Record.DamageQuarters);

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
        Entity.PrepareForScreenTransition();

    public bool ApplySomariaBlockCollision(SomariaBlock block, ICollection<RoomEntitySpawn> spawns) =>
        ApplySomariaBlockCollision(block, Entity.Record.RawDamage, Entity.NativeHitPending, spawns);

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.UpdateFrame(
                frame.LinkTarget ?? frame.Player.EnemyContactPosition, frame.ScentSeedTarget, frame.Counter))
            // ecom_spawnProjectile copies the parent's high XY bytes only.
            spawns.Add(new OctorokRockSpawn(new(OracleObjectPosition.HighByte(Entity.Position.X),
                OracleObjectPosition.HighByte(Entity.Position.Y)), Entity.Angle));
        if (Entity.IsDead && !Entity.DiedInHazard && !Entity.HasCompletedKnockbackDeath)
            QueueCountedDeathPuff(spawns);
    }

}

internal sealed record OctorokRockSpawn(Vector2 Position, int Angle)
    : RoomEntitySpawn(UpdateThisFrame: true);
