
namespace Oracles;

internal sealed class BladeTrapRoomEntity : CombatEnemyRoomEntityAdapter<BladeTrapCharacter>,
    IFixedRoomEntity, ISwordAttackerKnockbackRoomEntity, IPostObjectMeleeCollisionRoomEntity,
    IItemCollisionHittableRoomEntity, IExpertPunchHittableRoomEntity,
    IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{

    private readonly Action<int> _sound;
    protected override int NativeItemReactionFlags => Entity.Record.SubId == 0 ? 1 : 8;
    public bool MeleeReportsContact => true;
    public SwordContactFlags MeleeContactFlags => (SwordContactFlags)NativeItemReactionFlags;
    internal BladeTrapRoomEntity(BladeTrapCharacter trap, EnemyCombatSourceDescriptor source,
        Action<int> sound) : base(trap, trap.SetTransitionDrawOffset,
        EnemyCombatDescriptor.WithContactDamage(source, trap, trap.Record.DamageQuarters,
            trap.TakeSwordHit, trap.TakeBurnHit, (_, _) => { }, sound, acceptedHitSound: 0)) => _sound = sound;

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(Entity.Record.SubId == 5 ? frame.LinkTarget ?? frame.Player.EnemyContactPosition : frame.Player.Position, frame.Counter);

    public bool UpdatesDuringDialogue => Entity.State == BladeTrapState.Uninitialized;
    public bool UpdatesDuringRoomEntityFreeze => Entity.State == BladeTrapState.Uninitialized;

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.PrepareForScreenTransition();
        return ScreenTransitionPresentation.Visible;
    }

    protected override bool TryApplySwitchHookEffect(int effect, SwitchHookItem hook, Vector2 linkPosition)
    {
        if (effect != CollisionEffect.Effect1b || !Entity.TakeSwitchHookHit()) return false;
        // LINKDMG_$1c ORs the blue trap's var3e=$08 into item.var2a;
        // ENEMYDMG_$28 gives invincibility without health loss or recoil.
        hook.NotifyObjectCollision(CollisionMidpoint(Entity.Position, hook.Position));
        return true;
    }

    public override void HandleLinkContact(Player player)
    {
        // The circular flame shares movement, but its source collision mode $04
        // admits contact damage only (no shield recoil or weapon collision).
        if (Entity.Record.Id == EnemyId.FlameTrap) { base.HandleLinkContact(player); return; }
        if (!Entity.CollisionEnabled || !player.EnemyContactHeightOverlaps(0)) return;
        // collision row $13 uses effect $06 for every shield level. The
        // enemy receives no damage/knockback; Link receives LINKDMG_$14.
        if (player.IsUsingShield && CombatDescriptor.Combat.Intersects(player.ShieldCollisionBounds))
        {
            if (player.CanAcceptShieldCollision)
            {
                player.ApplyShieldCollisionRecoil(Entity.Position, 0x0f, 0x13, NativeItemReactionFlags);
                Entity.DeferNativeHitStatus(); // effect $06 uses ENEMYDMG_1c.
                _sound(SoundId.SndBombLand);
            }
            return;
        }
        if (Entity.OverlapsLink(player.EnemyContactPosition))
            ApplyNativeLinkContactDamage(player, Entity.Record.DamageQuarters, RingDamageSource.BladeTrap);
    }

    public override bool ApplySwordHit(Rect2 hitbox, Vector2 sourcePosition, int damage,
        EnemyKnockbackStrength strength, ICollection<RoomEntitySpawn> spawns)
    {
        if (!base.ApplySwordHit(hitbox, sourcePosition, damage, strength, spawns)) return false;
        spawns.Add(new EnemyClinkSpawn(CollisionMidpoint(Entity.Position, hitbox.GetCenter())));
        _sound(SoundId.SndBombLand);
        return true;
    }

    public bool TryGetSwordAttackerKnockback(EnemyKnockbackStrength strength,
        out SwordAttackerKnockback response)
    {
        var profile = BladeTrapDatabase.For(AssetRoot).ArmoredKnockback;
        int frames = strength switch
        {
            EnemyKnockbackStrength.Low => profile.LowFrames,
            EnemyKnockbackStrength.Normal => profile.NormalFrames,
            EnemyKnockbackStrength.High => profile.HighFrames,
            _ => 0
        };
        response = new SwordAttackerKnockback(Entity.Position, frames);
        return frames != 0;
    }

    public override SeedHitResult ApplySeedHit(Rect2 hitbox, Vector2 sourcePosition,
        int seedItem, ICollection<RoomEntitySpawn> spawns) =>
        Entity.Record.Id != EnemyId.FlameTrap && seedItem is >= 0x20 and <= 0x24 && Entity.CollisionEnabled &&
        Entity.InvincibilityCounter == 0 && CombatDescriptor.Combat.Intersects(hitbox)
            ? SeedHitResult.Activate : SeedHitResult.None;

    public bool ApplyExpertPunch(Rect2 hitbox, Vector2 sourcePosition, int damage,
        ICollection<RoomEntitySpawn> spawns) => false;

    public bool ApplyItemCollision(RoomEntityItemCollision collision, Rect2 hitbox,
        Vector2 sourcePosition, int damage, ICollection<RoomEntitySpawn> spawns)
    {
        var collisions=ObjectCollisionDatabase.For(AssetRoot);
        int effect = collisions.Effect(collisions.EnemyMode(Entity.Record.Id),collisions.ItemColumn(collision));
        if (!Entity.CollisionEnabled || Entity.InvincibilityCounter != 0 ||
            !CombatDescriptor.Combat.Intersects(hitbox)) return false;
        return effect switch
        {
            CollisionEffect.None => false,
            CollisionEffect.Effect1c or CollisionEffect.Effect20 => true,
            _ => throw new InvalidOperationException(
                $"Blade trap $0e:${Entity.Record.SubId:x2} item collision ${collisions.ItemColumn(collision):x2} has unsupported effect ${effect:x2}.")
        };
    }
}
