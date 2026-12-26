
namespace Oracles;

internal sealed class SpikedBeetleRoomEntity
    : CombatEnemyRoomEntityAdapter<SpikedBeetleCharacter>,
        IFixedRoomEntity, IScreenTransitionPreloadRoomEntity, IShovelHittableRoomEntity,
        IItemCollisionHittableRoomEntity,
        ISwordAttackerKnockbackRoomEntity, IPostObjectMeleeCollisionRoomEntity
{
    public bool MeleeReportsContact => true;
    private readonly Action<int> _soundRequested;

    // enemyCode14 switches to ENEMYCOLLISION_SPIKED_BEETLE_FLIPPED until recovery.
    public override int DimitriCollisionMode => Entity.FlippedCollision ? Entity.FlippedCollisionMode : base.DimitriCollisionMode;

    public SpikedBeetleRoomEntity(
        SpikedBeetleCharacter beetle,
        EnemyCombatSourceDescriptor combatSource,
        Action<int> soundRequested)
        : base(
            beetle,
            beetle.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(
                combatSource,
                beetle,
                beetle.Record.DamageQuarters,
                beetle.TakeDeferredSwordHit,
                beetle.TakeBurnHit,
                beetle.ApplyAcceptedSwordResponse,
                soundRequested,
                acceptedHitSound: 0),
            collisionZ: () => beetle.ZHigh)
    {
        _soundRequested = soundRequested;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.InitializeState();
        return ScreenTransitionPresentation.Visible;
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame.Player.Position);

    public override void HandleLinkContact(Player player)
    {
        if (Entity.ZHigh < -7)
            return;

        if (player.IsUsingShield &&
            CombatDescriptor.Source is { } source &&
            source.ShieldBumpResponse(player.Inventory.ShieldLevel,DimitriCollisionMode,DimitriCollisionType) is
                { } response &&
            CombatDescriptor.Combat.Intersects(player.ShieldCollisionBounds))
        {
            if (player.CanAcceptShieldCollision &&
                Entity.TryApplyFlipHit(
                player.ShieldCollisionBounds,
                player.ShieldCollisionBounds.GetCenter(),
                response.EnemyStrength))
            {
                player.ApplyShieldCollisionRecoil(
                    Entity.Position,
                    response.LinkInvincibilityFrames,
                    response.LinkKnockbackFrames);
                _soundRequested(SoundId.SndBombLand);
            }
            return;
        }

        HandleNativeLinkContact(player, Entity.Record.DamageQuarters);
    }

    public bool ApplyShovelHit(Rect2 hitbox, Vector2 sourcePosition)
    {
        var data = ObjectCollisionDatabase.For(AssetRoot);
        int effect = data.Effect(DimitriCollisionMode, data.ItemType(ItemId.Shovel));
        EnemyKnockbackStrength strength = effect switch
        {
            CollisionEffect.ShieldBump => EnemyKnockbackStrength.Low,
            CollisionEffect.Bump => EnemyKnockbackStrength.Normal,
            _ => throw new NotSupportedException($"{AssetRoot}: Spiked Beetle Shovel mode ${DimitriCollisionMode:x2}, effect ${effect:x2} requires its native response.")
        };
        if (!RoomEntityManager.ObjectCollisionZOverlaps(Entity.ZHigh, 0, 7) ||
            !Entity.TryApplyFlipHit(
                hitbox,
                sourcePosition,
                strength))
        {
            return false;
        }

        if (effect == CollisionEffect.ShieldBump) _soundRequested(SoundId.SndBombLand);
        return true;
    }

    public override bool ApplySwordHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int damage,
        EnemyKnockbackStrength knockbackStrength,
        ICollection<RoomEntitySpawn> spawns)
    {
        bool vulnerable = Entity.FlippedCollision;
        bool hit = base.ApplySwordHit(
            hitbox,
            sourcePosition,
            damage,
            knockbackStrength,
            spawns);
        if (hit)
        {
            if (vulnerable)
            {
                _soundRequested(SoundId.SndDamageEnemy);
            }
            else
            {
                // COLLISIONEFFECT_$15-$17 first allocates INTERAC_CLINK at
                // the enemy/item midpoint, then LINKDMG_$10/$14/$18 requests
                // SND_BOMB_LAND while writing recoil to the sword item.
                spawns.Add(new EnemyClinkSpawn(
                    CollisionMidpoint(
                        Entity.Position,
                        hitbox.GetCenter())));
                _soundRequested(SoundId.SndBombLand);
            }
        }
        return hit;
    }

    public bool TryGetSwordAttackerKnockback(
        EnemyKnockbackStrength strength,
        out SwordAttackerKnockback response)
    {
        int frames = Entity.FlippedCollision
            ? 0
            : Entity.ArmoredAttackerKnockbackFrames(strength);
        response = new SwordAttackerKnockback(Entity.Position, frames);
        return frames != 0;
    }

    public bool ApplyItemCollision(
        RoomEntityItemCollision collision,
        Rect2 hitbox,
        Vector2 sourcePosition,
        int damage,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.InvincibilityCounter != 0 ||
            !CombatDescriptor.Combat.Intersects(hitbox))
        {
            return false;
        }

        if (!Entity.FlippedCollision)
        {
            // normal mode maps bombs to effect $00 and thrown objects to
            // effect $1c. Effect $20 consumes a sword beam without health,
            // invincibility, recoil, or a clink.
            return collision == RoomEntityItemCollision.SwordBeam;
        }

        return ApplySwordHit(
            hitbox,
            sourcePosition,
            damage,
            collision == RoomEntityItemCollision.Bomb
                ? EnemyKnockbackStrength.High
                : EnemyKnockbackStrength.Normal,
            spawns);
    }

    public override SeedHitResult ApplySeedHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int seedItem,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (!Entity.CollisionEnabled ||
            Entity.InvincibilityCounter != 0 ||
            !CombatDescriptor.Combat.Intersects(hitbox))
        {
            return SeedHitResult.None;
        }
        if (seedItem == ItemId.MysterySeed)
            return SeedHitResult.Activate;
        if (seedItem == ItemId.ScentSeed)
        {
            return Entity.FlippedCollision
                ? base.ApplySeedHit(
                    hitbox, sourcePosition, seedItem, spawns)
                : SeedHitResult.Activate;
        }
        if (seedItem == ItemId.EmberSeed)
        {
            return Entity.FlippedCollision
                ? base.ApplySeedHit(
                    hitbox, sourcePosition, seedItem, spawns)
                : SeedHitResult.Consume;
        }
        return SeedHitResult.None;
    }
}
