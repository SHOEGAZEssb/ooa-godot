
namespace Oracles;

internal sealed class PincerRoomEntity : CombatEnemyRoomEntityAdapter<PincerCharacter>,IFixedRoomEntity,
    IScreenTransitionPreloadRoomEntity,IUpdatesDuringDialogueRoomEntity,IUpdatesDuringRoomEntityFreeze,
    INativeEnemySlotRoomEntity,INativeEnemyCounter1RoomEntity,ISeedCollisionTarget,IItemCollisionHittableRoomEntity,IBurningEnemyTarget
{
    public override bool CountsAsEnemy=>!Entity.Spawned && base.CountsAsEnemy;
    public override int DimitriCollisionMode=>Entity.CollisionMode;
    protected override bool Stunned=>Entity.StunCounter!=0;
    public bool UpdatesDuringDialogue=>Entity.State==0;
    public bool UpdatesDuringRoomEntityFreeze=>Entity.State==0;
    public int Counter1 {get=>Entity.Counter1;set=>Entity.Counter1=value;}
    public bool RetainsCounter1AfterDeletion=>false;
    internal EnemyCombatSourceDescriptor Source {get;}
    internal PincerRoomEntity(PincerCharacter actor,EnemyCombatSourceDescriptor source,Action<int> sound)
        :base(actor,actor.SetTransitionDrawOffset,EnemyCombatDescriptor.WithContactDamage(source,actor,actor.Record.DamageQuarters,
            actor.Hit,_=>false,(_,_)=>{},sound,
            completedOutcome:()=>actor.Spawned || actor.BodyDeleted ? RoomEnemyOutcome.SilentDeletion(false) : RoomEnemyOutcome.EnemyDie(source.KillableEnemyIndex)),
            collisionZ:()=>actor.ZFixed>>8) => Source=source;
    public void BindEnemySlot(int slot,Func<int,IRoomEntity?> resolve)=>Entity.NativeSlot=slot;
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame.NativeLinkPose.Position, frame.Counter, spawns,
            frame.LinkTarget ?? frame.Player.EnemyContactPosition);
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {if(Entity.State==0)Entity.UpdateFrame(Vector2.Zero,0,spawns);return ScreenTransitionPresentation.Hidden;}
    public override void HandleLinkContact(Player player)
    {
        // enemyCheckCollisions skips items during invincibility but still checks Link.
        if(!Entity.CollisionEnabled || Entity.NativeHitPending ||
            !player.EnemyContactHeightOverlaps(CollisionZ))return;
        if(player.IsUsingShield && RoomEntityManager.ObjectCollisionXYOverlaps(Entity.CollisionBounds,player.ShieldCollisionBounds))
        {
            if(!player.CanAcceptShieldCollision)return;
            int effect = ObjectCollisionDatabase.For(AssetRoot).Effect(Entity.CollisionMode, player.Inventory.ShieldLevel);
            var (invincibility,recoil)=effect switch
            {
                CollisionEffect.Effect06=>(15,19),CollisionEffect.Effect07=>(22,25),
                _=>throw new NotSupportedException($"pincer.s $45: shield effect${effect:x2} unsupported.")
            };
            player.ApplyShieldCollisionRecoil(Entity.Position,invincibility,recoil);
            Entity.DeferNativeHitStatus();return;
        }
        if (!Stunned && player.OverlapsEnemyCollision(Entity.CollisionBounds) &&
            player.ApplyEnemyContactDamage(Entity.Position, Entity.Record.DamageQuarters))
            Entity.DeferNativeHitStatus();
    }
    protected override bool TryApplySwitchHookEffect(int effect,SwitchHookItem hook,Vector2 linkPosition)
    {
        if(effect!=CollisionEffect.SwordNoKnockback || !Entity.Hit(hook.Position,hook.HitDamage))return false;
        hook.NotifyObjectCollision();CombatDescriptor.RequestSound(SoundId.SndDamageEnemy);return true;
    }
    public bool ApplyItemCollision(RoomEntityItemCollision item,Rect2 bounds,Vector2 origin,int damage,ICollection<RoomEntitySpawn> spawns)
    {
        return ApplyMeleeItemCollision(ItemColumn(item), bounds, origin, damage, spawns);
    }
    public override SeedHitResult ApplySeedHit(Rect2 bounds,Vector2 origin,int item,ICollection<RoomEntitySpawn> spawns)=>throw new InvalidOperationException("Pincer requires its seed's live collision identity.");
    public SeedCollisionResponse ApplySeedCollision(Rect2 bounds,Vector2 origin,SeedRecord seed,int collision,ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.NativeHitPending || WeaponCollisionEffect(collision, bounds) is not int effect) return default;
        switch (effect)
        {
            case CollisionEffect.None:
                return new(true, SeedHitResult.None, false);
            case CollisionEffect.Effect1c:
            case CollisionEffect.Effect20:
                Entity.DeferNativeHitStatus();
                break;
            case CollisionEffect.SwordNoKnockback:
                ApplyNoKnockbackItemHit(origin, -(sbyte)seed.Damage);
                break;
            case CollisionEffect.Burn:
                Entity.BeginEmberHit(-(sbyte)seed.Damage);
                if (PartSlotAvailable()) spawns.Add(new BurningEnemySpawn(this));
                break;
            case CollisionEffect.PegasusSeed:
                Entity.BeginPegasusHit();
                CombatDescriptor.RequestSound(SoundId.SndDamageEnemy);
                break;
            default:
                throw new NotSupportedException($"pincer.s $45: seed ${collision:x2} effect ${effect:x2} unsupported.");
        }
        var result = seed.SeedItem == ItemId.MysterySeed ? SeedHitResult.ActivateRandomSeed : SeedHitResult.Activate;
        return new(true, result, effect is CollisionEffect.Burn or CollisionEffect.PegasusSeed or CollisionEffect.Effect20);
    }
    public override void ReleaseBurn() => Entity.ReleaseBurn();
    internal Func<bool> PartSlotAvailable {private get;set;}=null!;
    public int BurnTargetId => EnemyId.Pincer;
    public int BurnZFixed {get=>Entity.ZFixed;set=>Entity.ZFixed=value;}
}
