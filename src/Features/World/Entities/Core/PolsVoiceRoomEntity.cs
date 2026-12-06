
namespace Oracles;

internal sealed class PolsVoiceRoomEntity
    : CombatEnemyRoomEntityAdapter<PolsVoiceCharacter>, IFixedRoomEntity,
        IInstrumentReactiveRoomEntity, IScreenTransitionPreloadRoomEntity,
        IItemCollisionHittableRoomEntity, IExpertPunchHittableRoomEntity
{
    private IReadOnlyList<EnemyBehaviorValue>? _collisionEffectsSourceCache;
    private IReadOnlyList<EnemyBehaviorValue> _collisionEffects => _collisionEffectsSourceCache ??= EnemyBehaviorTables.For(AssetRoot).PolsVoiceCollisionEffects;
    private bool _instrumentDeathPuffQueued;

    internal PolsVoiceRoomEntity(
        PolsVoiceCharacter polsVoice,
        EnemyCombatSourceDescriptor combatSource,
        Action<int> soundRequested)
        : base(
            polsVoice,
            polsVoice.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(
                combatSource,
                polsVoice,
                polsVoice.Record.DamageQuarters,
                polsVoice.TakeBumpHit,
                polsVoice.TakeBurnHit,
                polsVoice.ApplyPolsVoiceBump,
                soundRequested,
                acceptedHitSound: 0),
            collisionZ: () => polsVoice.ZHigh)
    { }

    public override bool ApplyMeleeItemCollision(int collisionType, Rect2 bounds, Vector2 origin,
        int damage, ICollection<RoomEntitySpawn> spawns)
    {
        if (collisionType != ItemCollisionType.FistPunch)
            return base.ApplyMeleeItemCollision(collisionType, bounds, origin, damage, spawns);
        RequireCollisionEffect(collisionType, CollisionEffect.BumpLowKnockback);
        return base.ApplySwordHit(bounds, origin, 0, EnemyKnockbackStrength.Low, spawns);
    }

    public override bool ApplySwordHit(
        Godot.Rect2 hitbox,
        Godot.Vector2 sourcePosition,
        int damage,
        EnemyKnockbackStrength knockbackStrength,
        ICollection<RoomEntitySpawn> spawns)
    {
        int expectedEffect = knockbackStrength switch
        {
            EnemyKnockbackStrength.Low => CollisionEffect.BumpLowKnockback,
            EnemyKnockbackStrength.Normal => CollisionEffect.Bump,
            EnemyKnockbackStrength.High => CollisionEffect.BumpHighKnockback,
            _ => throw new ArgumentOutOfRangeException(
                nameof(knockbackStrength), knockbackStrength,
                "Pols Voice received an unknown sword collision strength.")
        };
        RequireCollisionEffect(
            knockbackStrength switch
            {
                EnemyKnockbackStrength.Low => ItemCollisionType.L1Sword,
                EnemyKnockbackStrength.Normal => ItemCollisionType.L2Sword,
                _ => ItemCollisionType.SwordSpin
            },
            expectedEffect);
        return base.ApplySwordHit(
            hitbox, sourcePosition, damage, knockbackStrength, spawns);
    }

    public bool ApplyExpertPunch(
        Godot.Rect2 hitbox,
        Godot.Vector2 sourcePosition,
        int damage,
        ICollection<RoomEntitySpawn> spawns) =>
        ApplyDamagingCollision(
            RoomEntityItemCollision.ExpertPunch,
            hitbox,
            sourcePosition,
            damage,
            EnemyKnockbackStrength.Normal,
            spawns);

    public bool ApplyItemCollision(
        RoomEntityItemCollision collision,
        Godot.Rect2 hitbox,
        Godot.Vector2 sourcePosition,
        int damage,
        ICollection<RoomEntitySpawn> spawns) => collision switch
    {
        RoomEntityItemCollision.ExpertPunch => ApplyExpertPunch(
            hitbox, sourcePosition, damage, spawns),
        RoomEntityItemCollision.ThrownObject => ApplyDamagingCollision(
            collision, hitbox, sourcePosition, damage,
            EnemyKnockbackStrength.Normal, spawns),
        RoomEntityItemCollision.Bomb => ApplyDamagingCollision(
            collision, hitbox, sourcePosition, damage,
            EnemyKnockbackStrength.High, spawns),
        RoomEntityItemCollision.SwordBeam => ApplyBumpCollision(
            collision, hitbox, sourcePosition,
            EnemyKnockbackStrength.Normal, spawns),
        _ => false
    };

    public override SeedHitResult ApplySeedHit(
        Godot.Rect2 hitbox,
        Godot.Vector2 sourcePosition,
        int seedItem,
        ICollection<RoomEntitySpawn> spawns)
    {
        if (!Entity.CollisionEnabled || Entity.InvincibilityCounter != 0 ||
            !CombatDescriptor.Combat.Intersects(hitbox))
        {
            return SeedHitResult.None;
        }
        switch (seedItem)
        {
            case ItemId.EmberSeed: // ITEM_EMBER_SEED -> COLLISIONEFFECT_20, no health damage.
                RequireCollisionEffect(ItemCollisionType.EmberSeed, CollisionEffect.Effect20);
                return SeedHitResult.Activate;
            case ItemId.ScentSeed: // ITEM_SCENT_SEED -> COLLISIONEFFECT_BUMP.
                RequireCollisionEffect(ItemCollisionType.ScentSeed, CollisionEffect.Bump);
                return base.ApplySwordHit(
                    hitbox,
                    sourcePosition,
                    damage: 0,
                    EnemyKnockbackStrength.Normal,
                    spawns)
                        ? SeedHitResult.Activate
                        : SeedHitResult.None;
            case ItemId.MysterySeed: // ITEM_MYSTERY_SEED -> COLLISIONEFFECT_20 special path.
                RequireCollisionEffect(ItemCollisionType.MysterySeed, CollisionEffect.Effect20);
                return SeedHitResult.Activate;
            default:
                return SeedHitResult.None;
        }
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame.Player.Position, instrumentPlaying: false);

    public void UpdateDuringInstrument(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        Entity.UpdateFrame(frame.Player.Position, instrumentPlaying: true);
        if (!Entity.DiedFromInstrument || _instrumentDeathPuffQueued ||
            CombatDescriptor.Combat.CreateDeathPuff() is not { } deathPuff)
        {
            return;
        }
        _instrumentDeathPuffQueued = true;
        spawns.Add(deathPuff with
        {
            DecrementsRoomCount = CombatDescriptor.CountsAsEnemy,
            UpdateThisFrame = true
        });
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.PrepareForScreenTransition();

    private bool ApplyDamagingCollision(
        RoomEntityItemCollision collision,
        Godot.Rect2 hitbox,
        Godot.Vector2 sourcePosition,
        int damage,
        EnemyKnockbackStrength knockbackStrength,
        ICollection<RoomEntitySpawn> spawns)
    {
        int collisionType = (int)collision;
        RequireCollisionEffect(
            collisionType,
            collision == RoomEntityItemCollision.Bomb ? CollisionEffect.SwordHighKnockback : CollisionEffect.Sword);
        if (!CombatDescriptor.Combat.Intersects(hitbox) ||
            !Entity.TakeDamagingHit(sourcePosition, damage))
        {
            return false;
        }
        Entity.ApplySwordKnockback(sourcePosition, knockbackStrength);
        CombatDescriptor.RequestSound(SoundId.SndDamageEnemy);
        return true;
    }

    private bool ApplyBumpCollision(
        RoomEntityItemCollision collision,
        Godot.Rect2 hitbox,
        Godot.Vector2 sourcePosition,
        EnemyKnockbackStrength knockbackStrength,
        ICollection<RoomEntitySpawn> spawns)
    {
        RequireCollisionEffect((int)collision, CollisionEffect.Bump);
        return base.ApplySwordHit(
            hitbox,
            sourcePosition,
            damage: 0,
            knockbackStrength,
            spawns);
    }

    private void RequireCollisionEffect(int collisionType, int expectedEffect)
    {
        EnemyBehaviorValue effect = _collisionEffects[collisionType];
        if (effect.Value != expectedEffect)
        {
            throw new InvalidOperationException(
                $"{effect.Source} maps ENEMYCOLLISION_POLS_VOICE $21 item " +
                $"collision ${collisionType:x2} to effect ${effect.Value:x2}; " +
                $"runtime support requires ${expectedEffect:x2}.");
        }
    }
}
