
namespace Oracles;

internal sealed class HardhatBeetleRoomEntity
    : CombatEnemyRoomEntityAdapter<HardhatBeetleCharacter>,
        IFixedRoomEntity, IScreenTransitionPreloadRoomEntity, IPostObjectMeleeCollisionRoomEntity
{
    public bool MeleeReportsContact => true;

    public HardhatBeetleRoomEntity(
        HardhatBeetleCharacter beetle,
        EnemyCombatSourceDescriptor combatSource,
        Action<int> soundRequested,
        Action? fellInHole = null)
        : base(
            beetle,
            beetle.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(
                combatSource,
                beetle,
                beetle.Record.Id == AgesEnemyId.HarmlessHardhatBeetle ? 0 : beetle.Record.DamageQuarters,
                beetle.TakeBumpHit,
                beetle.TakeBurnHit,
                beetle.ApplySwordBump,
                soundRequested,
                acceptedHitSound: 0))
    { _fellInHole = fellInHole; }

    private readonly Action? _fellInHole;
    public override bool ApplySwordHit(Rect2 hitbox, Vector2 sourcePosition, int damage,
        EnemyKnockbackStrength strength, ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.NativeHitPending || !base.ApplySwordHit(hitbox, sourcePosition, damage, strength, spawns))
            return false;
        Entity.DeferNativeHitStatus();
        return true;
    }

    protected override bool TryApplySwitchHookEffect(int effect, SwitchHookItem hook, Vector2 linkPosition)
    {
        if (effect != CollisionEffect.Bump || !Entity.TakeSwitchHookHit(linkPosition)) return false;
        hook.NotifyObjectCollision();
        return true;
    }

    public override void HandleLinkContact(Player player)
    {
        if (Entity.Record.Id != AgesEnemyId.HarmlessHardhatBeetle)
        {
            HandleNativeLinkContact(player, Entity.Record.DamageQuarters);
            return;
        }
        if (player.IsUsingShield && CombatDescriptor.Combat.Intersects(player.ShieldCollisionBounds))
        { base.HandleLinkContact(player); return; }
        // collision $42/$00 selects collisionEffect06: LINKDMG_14 and
        // ENEMYDMG_1c. Only Link recoils, with no health subtraction.
        if (!Entity.IsDead && Entity.CollisionEnabled && Entity.InvincibilityCounter == 0 &&
            player.OverlapsEnemyCollision(Entity.CollisionBounds) && player.TryApplyHarmlessContactRecoil(Entity.Position))
            CombatDescriptor.RequestSound(SoundId.SndBombLand);
    }
    public override void OnFinished(ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.DeathHazard == HazardType.Hole) _fellInHole?.Invoke();
        base.OnFinished(spawns);
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame.Player.Position);

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.PrepareForScreenTransition();
        return ScreenTransitionPresentation.Visible;
    }

    public override SeedHitResult ApplySeedHit(
        Rect2 hitbox,
        Vector2 sourcePosition,
        int seedItem,
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.CollisionEnabled &&
        CombatDescriptor.Combat.Intersects(hitbox)
            ? seedItem == ItemId.MysterySeed
                ? SeedHitResult.Activate
                : seedItem == ItemId.ScentSeed
                    ? SeedHitResult.Activate
                : seedItem == ItemId.EmberSeed
                    ? SeedHitResult.Consume
                    : SeedHitResult.None
            : SeedHitResult.None;
}
