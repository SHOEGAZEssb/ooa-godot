
namespace Oracles;

internal sealed class GelRoomEntity
    : CombatEnemyRoomEntityAdapter<GelCharacter>, IFixedRoomEntity, IPlayerRestriction, ISomariaBlockCollisionRoomEntity,
        IAfterPlayerUpdateRoomEntity, IBoomerangCollisionRoomEntity, IScreenTransitionPreloadRoomEntity,
        IPostObjectMeleeCollisionRoomEntity, ILinkSwordStateAwareRoomEntity
{
    private int _meleeCollision = ItemCollisionType.L1Sword;
    public bool MeleeReportsContact { get; private set; }

    public void SetLinkSwordState(SwordActionState state, int level, int? itemCollisionType = null) =>
        _meleeCollision = itemCollisionType ?? SwordCollision.Type(state, level);

    public override bool ApplySwordHit(Rect2 bounds, Vector2 origin, int damage, EnemyKnockbackStrength strength,
        ICollection<RoomEntitySpawn> spawns)
    {
        MeleeReportsContact = false;
        if (Entity.NativeHitPending || WeaponCollisionEffect(_meleeCollision, bounds) is not int effect)
            return false;
        if (effect == CollisionEffect.None) return true;
        if (effect != CollisionEffect.SwordNoKnockback)
            throw new InvalidOperationException($"ENEMY_GEL $43 unexpected sword collision effect${effect:x2}.");
        // The sword's $0b collision publishes ENEMYDMG_0c. The Gel still
        // visits JUST_HIT with normal AI before NO_HEALTH allocates its puff.
        MeleeReportsContact = ApplyNoKnockbackItemHit(origin, damage);
        return MeleeReportsContact;
    }

    protected override void DamageByBoomerang(BoomerangItem item, int effect, ICollection<RoomEntitySpawn> spawns)
    {
        if (effect != CollisionEffect.SwordNoKnockback || !Entity.TakeBoomerangHit(item.Position, item.Damage))
            throw new InvalidOperationException("ENEMY_GEL $43 rejected eligible boomerang effect$0b.");
        CombatDescriptor.RequestSound(SoundId.SndDamageEnemy);
    }
    protected override bool TryApplySwitchHookEffect(int effect, SwitchHookItem hook, Vector2 linkPosition)
    {
        // objectCollisionTable's Gel mode $33 selects collisionEffect0b /
        // ENEMYDMG_0c: $fe damage, $20 invincibility and zero recoil, with
        // JUST_HIT left for gel.s's next dispatch. The hook retracts rather
        // than exchanging this enemy (Gel's state $03 is a stub).
        if (effect != CollisionEffect.SwordNoKnockback ||
            !Entity.TakeDeferredNoKnockbackHit(linkPosition, hook.HitDamage)) return false;
        Entity.DeferNativeHitStatus();
        hook.NotifyObjectCollision();
        CombatDescriptor.RequestSound(SoundId.SndDamageEnemy);
        return true;
    }
    public GelRoomEntity(
        GelCharacter gel,
        EnemyCombatSourceDescriptor combatSource,
        Action<int> soundRequested, OracleRuntimeState runtime)
        : base(
            gel,
            gel.SetTransitionDrawOffset,
            EnemyCombatDescriptor.FromSource(
                combatSource,
                CreateCombat(gel, soundRequested), soundRequested: soundRequested),
            collisionZ: () => gel.ZFixed >> 8)
    { _runtime = runtime; }

    public bool ApplySomariaBlockCollision(SomariaBlock block, ICollection<RoomEntitySpawn> spawns) =>
        ApplySomariaBlockCollision(block, Entity.Definition.RawDamage, Entity.NativeHitPending, spawns, deferNativeStatus: false);

    protected override void ApplySomariaEnemyDamage(SomariaBlock block, ICollection<RoomEntitySpawn> spawns)
    {
        if (!Entity.TakeSomariaHit(block.Position, -block.Damage))
            throw new InvalidOperationException("ENEMY$43 rejected an eligible Somaria effect$2f collision.");
        CombatDescriptor.RequestSound(SoundId.SndDamageEnemy);
    }


    private readonly OracleRuntimeState _runtime;
    public bool DisablesSword => Entity.AttachmentRestrictionActive;
    public bool AlternatesMovementWithSwordRestriction => false;
    public void AfterPlayerUpdate()
    {
        Entity.ClearAttachmentRestriction();
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.InitializeStateZero();
        return ScreenTransitionPresentation.Visible;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Entity.UpdateFrame(frame.Player.Position, frame.Player.NativePlanarAngle, frame.AnyButtonJustPressed,
            frame.LinkTarget ?? frame.Player.EnemyContactPosition);
        // Keep direction input intact; only Link translation reads this bit.
        if (Entity.AttachmentRestrictionActive && (frame.Counter & 1) != 0)
            _runtime.SetField("wLinkImmobilized", (byte)(_runtime.ReadField("wLinkImmobilized") | 0x20));
    }

    private static EnemyCombatComponent CreateCombat(
        GelCharacter gel,
        Action<int> soundRequested) =>
        new(
            () => gel.IsDead,
            () => gel.CollisionBounds,
            (_, damage) => gel.TakeSwordHit(damage),
            gel.TakeSwordHit,
            player =>
            {
                if (gel.OverlapsLink(player.EnemyContactPosition))
                    gel.QueueLinkContact();
            },
            () => gel.IsDead && !gel.DiedInHazard
                ? new EnemyDeathPuffSpawn(gel.Position, EnemyId: gel.Definition.Id, SourceEnemy: gel)
                : null,
            (sourcePosition, strength) =>
            {
                gel.ApplySwordNoKnockback(sourcePosition, strength);
                soundRequested(SoundId.SndDamageEnemy);
            });
}
