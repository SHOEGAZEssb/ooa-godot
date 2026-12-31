
namespace Oracles;

internal sealed class GibdoRoomEntity : CombatEnemyRoomEntityAdapter<GibdoCharacter>, IFixedRoomEntity,
    IRoomEnemyReplacementSource, IBurningEnemyTarget, ISeedCollisionTarget, IScreenTransitionPreloadRoomEntity
{
    private readonly RoomObjectRecord _source;
    private readonly Func<bool> _canSpawnPart;
    private readonly Func<byte> _random;
    private bool _replacementPending;
    internal GibdoRoomEntity(GibdoCharacter gibdo, RoomObjectRecord source,
        EnemyCombatSourceDescriptor combat, Action<int> sound, Func<bool> canSpawnPart, Func<byte> random)
        : base(gibdo, gibdo.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(combat, gibdo, gibdo.Record.DamageQuarters,
                gibdo.TakeSwordHit, _ => false, gibdo.ApplySwordNoKnockback, sound), collisionZ: () => gibdo.ZFixed >> 8)
    { _source = source; _canSpawnPart = canSpawnPart; _random = random; }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        _replacementPending = Entity.UpdateFrame(frame.Counter);
        if (Entity.IsDead && !Entity.DiedInHazard && CombatDescriptor.Combat.CreateDeathPuff() is { } puff)
            spawns.Add(puff with { DecrementsRoomCount = CombatDescriptor.CountsAsEnemy });
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        // The restricted enemy pass dispatches state zero before the incoming room is drawn.
        if (Entity.InitializationPending) Entity.UpdateFrame();
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public bool TryTakeReplacement(out RoomEnemyReplacement replacement)
    {
        replacement = default;
        if (!_replacementPending) return false;
        _replacementPending = false;
        Entity.Replaced = true;
        var behavior = EnemyBehaviorTables.For(AssetRoot).Gibdo;
        replacement = new(_source with {
            Id = behavior[5].Value, SubId = behavior[6].Value,
            X = (int)Entity.Position.X, Y = (int)Entity.Position.Y,
            SourceOverride = _source.Source + " via gibdo.s:@stateA/enemyReplaceWithID"
        }, KillableEnemyIndex, Entity.ZFixed >> 8, NativeEnabledMask: 0x73);
        return true;
    }

    public SeedCollisionResponse ApplySeedCollision(Rect2 hitbox, Vector2 origin, SeedRecord seed,
        int collisionType, ICollection<RoomEntitySpawn> spawns)
    {
        if (GaleCaught || Entity.HasPendingHit || !Entity.CollisionEnabled || Entity.InvincibilityCounter != 0 ||
            EnemyBehaviorTables.For(AssetRoot).GibdoActiveCollisions[collisionType].Value == 0 ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(Entity.CollisionBounds, hitbox)) return default;
        int effect = EnemyBehaviorTables.For(AssetRoot).GibdoCollisionEffects[collisionType].Value;
        switch (effect)
        {
            case CollisionEffect.None: return new(true, SeedHitResult.None, false);
            case CollisionEffect.SwordNoKnockback:
                Entity.BeginScentHit(origin, -(sbyte)seed.Damage);
                CombatDescriptor.RequestSound(SoundId.SndDamageEnemy); break;
            case CollisionEffect.Burn:
                Entity.BeginEmberHit();
                if (_canSpawnPart()) spawns.Add(new BurningEnemySpawn(this));
                break;
            case CollisionEffect.PegasusSeed:
                Entity.BeginPegasusHit();
                CombatDescriptor.RequestSound(SoundId.SndDamageEnemy); break;
            case CollisionEffect.GaleSeed:
                Entity.ClearSeedStun(); BeginNativeGale(origin, _random); break;
            default: throw new NotSupportedException($"ENEMY_GIBDO $12 seed collision${collisionType:x2}, effect${effect:x2} is unsupported.");
        }
        return new(true, seed.SeedItem == ItemId.MysterySeed ? SeedHitResult.ActivateRandomSeed : SeedHitResult.Activate, effect != CollisionEffect.SwordNoKnockback);
    }
    public override void HandleLinkContact(Player player)
    {
        if (Entity.HasPendingHit || !RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ, player.EnemyContactZ, 7)) return;
        bool shield = player.IsUsingShield && RoomEntityManager.ObjectCollisionXYOverlaps(Entity.CollisionBounds, player.ShieldCollisionBounds);
        if (Entity.StunCounter != 0 && !shield) return;
        base.HandleLinkContact(player);
    }
    public override bool BurnTargetAlive => GodotObject.IsInstanceValid(Entity) && !Entity.IsDead && !Entity.Replaced;
    public int BurnTargetId => Entity.Record.Id;
    public int BurnZFixed { get => Entity.ZFixed; set => Entity.ZFixed = value; }
}
