namespace Oracles;

internal sealed class BrotherGoriyaRoomEntity : CombatEnemyRoomEntityAdapter<BrotherGoriyaCharacter>,IFixedRoomEntity,
    INativeEnemySlotRoomEntity,IScreenTransitionPreloadRoomEntity,IPostObjectMeleeCollisionRoomEntity,ILinkSwordStateAwareRoomEntity
{

    internal BrotherGoriyaRoomEntity(BrotherGoriyaCharacter actor,EnemyCombatSourceDescriptor source,Action<int> sound)
        :base(actor,actor.SetTransitionDrawOffset,EnemyCombatDescriptor.WithContactDamage(source,actor,actor.Record.DamageQuarters,
            actor.TakeSwordHit,actor.TakeBurnHit,actor.ApplySwordKnockback,sound,deathPuffAllowed:()=>false,
            completedOutcome:()=>RoomEnemyOutcome.BossTeardown(source.KillableEnemyIndex),acceptedHitSound:SoundId.SndBossDamage)){}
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
        if (effect == CollisionEffect.SwordNoKnockback)
            return MeleeReportsContact = ApplyNoKnockbackItemHit(origin, damage);

        bool accepted = base.ApplySwordHit(bounds, origin, damage, CollisionKnockback(_meleeCollision, effect), spawns);
        if (accepted)
        {
            Entity.DeferNativeHitStatus();
            MeleeReportsContact = true;
        }
        return accepted;
    }

    public void BindEnemySlot(int slot,Func<int,IRoomEntity?> resolve)=>Entity.BindSlot(slot,resolve);
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)=>Entity.UpdateFrame(frame,spawns);
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)=>
        throw new InvalidOperationException("Brother Goriya preload requires the actual Link owner.");
    public ScreenTransitionPresentation PrepareForScreenTransition(Player? player,ICollection<RoomEntitySpawn> spawns)
    {
        if(player is null)throw new InvalidOperationException("Brother Goriya preload requires the actual Link owner.");
        if(Entity.InitializationPending)Entity.UpdateFrame(new(player,0,false),spawns);
        return Entity.Visible?ScreenTransitionPresentation.Visible:ScreenTransitionPresentation.Hidden;
    }
}
