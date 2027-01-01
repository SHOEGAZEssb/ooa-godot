
namespace Oracles;

internal sealed class BuzzBlobRoomEntity : CombatEnemyRoomEntityAdapter<BuzzBlobCharacter>,
    IFixedRoomEntity, IPostObjectItemCollisionRoomEntity, IPlayerInteractable,
    IScreenTransitionPreloadRoomEntity, ISeedCollisionTarget, IBurningEnemyTarget
{
    private readonly Action<int, string, Vector2> _showText;
    private readonly RoomEntityManager _owner;
    protected override bool Stunned => Entity.StunCounter != 0;
    protected override bool SeedStatusDisablesCollision(int effect) =>
        effect is CollisionEffect.Burn or CollisionEffect.PegasusSeed || base.SeedStatusDisablesCollision(effect);
    public int BurnTargetId => Entity.Record.Id;
    public int BurnZFixed { get => Entity.BurnZFixed; set => Entity.BurnZFixed = value; }
    private bool _shockLink;
    private bool _talkPending;
    internal BuzzBlobRoomEntity(BuzzBlobCharacter enemy,
        EnemyCombatSourceDescriptor source, RoomEntityManager owner, Action<int> soundRequested,
        Action<int, string, Vector2> showText)
        : base(enemy, enemy.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(source, enemy,
                enemy.Record.DamageQuarters, enemy.TakeSwordHit, enemy.TakeBurnHit,
                enemy.ApplySwordNoKnockback, soundRequested), collisionZ: () => enemy.BurnZFixed >> 8)
    {
        _showText = showText;
        _owner = owner;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (_talkPending)
        {
            _talkPending = false;
            int id = Entity.ChooseText();
            _showText(id, BuzzBlobBehaviorProfile.For(AssetRoot).CukemanText(id), Entity.Position);
        }
        if (_shockLink)
        {
            _shockLink = false;
            frame.Player.ApplyElectricShock(Entity.Position, NativeItemReactionFlags);
        }
        Entity.UpdateFrame(frame.ScentSeedTarget, frame.Counter);
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.PrepareForScreenTransition();
        return ScreenTransitionPresentation.Visible;
    }

    public override bool ApplyMeleeItemCollision(int collisionType, Rect2 hitbox, Vector2 origin,
        int damage, ICollection<RoomEntitySpawn> spawns)
    {
        if (ObjectCollisionDatabase.For(AssetRoot).Effect(DimitriCollisionMode, collisionType) == CollisionEffect.ElectricShock)
            return ApplySwordHit(hitbox, origin, damage, EnemyKnockbackStrength.None, spawns);
        return base.ApplyMeleeItemCollision(collisionType, hitbox, origin, damage, spawns);
    }

    public override bool ApplySwordHit(Rect2 hitbox, Vector2 sourcePosition,
        int damage, EnemyKnockbackStrength knockbackStrength, ICollection<RoomEntitySpawn> spawns)
    {
        if (SeedBurning || !RoomEntityManager.ObjectCollisionXYOverlaps(Entity.CollisionBounds, hitbox) || !Entity.BeginShock())
            return false;
        _shockLink = true;
        return true;
    }

    public bool ApplyItemCollision(RoomEntityItemCollision collision, Rect2 hitbox,
        Vector2 sourcePosition, int damage, ICollection<RoomEntitySpawn> spawns)
        => ApplyMeleeItemCollision(ItemColumn(collision), hitbox, sourcePosition, damage, spawns);

    protected override void BeginSeedStatus(bool ember, int damage) => Entity.BeginSeedStatus(ember, damage);

    protected override void CatchStatusGale(Vector2 origin, Func<byte> random)
    {
        Entity.ClearSeedStun();
        BeginNativeGale(origin, random);
    }

    public SeedCollisionResponse ApplySeedCollision(Rect2 bounds, Vector2 origin, SeedRecord seed,
        int collision, ICollection<RoomEntitySpawn> spawns)
    {
        // collisionEffects.s:func_07_47b7 intercepts ITEM24 before
        // applying the randomly selected seed effect when enemy.var3f bit5
        // is set. Buzz Blob state zero always sets that bit.
        if (seed.SeedItem == ItemId.MysterySeed)
        {
            if (Entity.NativeHitPending || WeaponCollisionEffect(collision, bounds) is not int effect)
                return default;
            if (effect is not (CollisionEffect.Effect20 or CollisionEffect.Burn or
                CollisionEffect.SwordNoKnockback or CollisionEffect.PegasusSeed or CollisionEffect.GaleSeed))
                throw new NotSupportedException($"buzzblob.s: Mystery Seed collision effect ${effect:x2}.");
            Entity.QueueCukemanHit();
            return new(true, SeedHitResult.Activate, true);
        }
        return ApplyNativeTableSeedCollision(bounds, origin, seed, collision, spawns, _owner);
    }

    public override SeedHitResult ApplySeedHit(Rect2 bounds, Vector2 origin, int seedItem,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (seedItem != ItemId.MysterySeed) return base.ApplySeedHit(bounds, origin, seedItem, spawns);
        return SeedSatchelDatabase.For(AssetRoot).TryGet(seedItem, out var seed)
            ? ApplySeedCollision(bounds, origin, seed, ItemCollisionType.EmberSeed, spawns).Effect
            : SeedHitResult.None;
    }

    public bool TryInteract(Player player)
    {
        if (!Entity.IsCukeman || Entity.IsDead) return false;
        Vector2 point = player.Position.Floor() + (Vector2)player.FacingVector * 10;
        Vector2 difference = point - Entity.Position;
        if (Mathf.Abs(difference.X) >= Entity.Record.RadiusX ||
            Mathf.Abs(difference.Y) >= Entity.Record.RadiusY) return false;
        _talkPending = true;
        player.ApplyObjectInteractionGrace();
        return true;
    }
}
