namespace Oracles;

internal sealed class PoeSisterRoomEntity(PoeSisterCharacter actor,
    EnemyCombatSourceDescriptor source, SeasonsGameplaySession session)
    : DungeonBossRoomEntity<PoeSisterCharacter>(actor, source, session.Entities, ()=>actor.ZHigh,true),
      ISeedCollisionTarget, IGaleSeedTarget, IBoomerangCollisionRoomEntity
{
    public override int DimitriCollisionMode=>Entity.Mode;
    public override int DimitriCollisionType=>Entity.CollisionType;
    public override void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
        =>Entity.Update(frame,spawns);

    bool IGaleSeedTarget.TryCatchGale(Rect2 hitbox,int seedZ,Func<byte> random)
    {
        if(GaleCaught||Entity.NativeHitPending||
            !RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ,seedZ,7))return false;
        int? effect=WeaponCollisionEffect(ItemCollisionType.GaleSeed,hitbox);
        if(effect==CollisionEffect.Effect20)return true;
        if(effect!=CollisionEffect.GaleSeed)return false;
        Entity.EnterGale();
        BeginNativeGale(hitbox.GetCenter(),random);
        return true;
    }

    void IGaleSeedTarget.UpdateGale(int cameraY)
    {
        bool hit=Entity.NativeHitPending;
        base.UpdateGale(cameraY);
        if(!hit&&((INativeGaleMotionSource)this).NativeGaleMotion?.Counter==1)
            session.ShowText(0x0a08);
    }

    SeedCollisionResponse ISeedCollisionTarget.ApplySeedCollision(Rect2 bounds,Vector2 origin,
        SeedRecord seed,int collision,ICollection<RoomEntitySpawn> spawns)
    {
        if(Entity.NativeHitPending)return default;
        if(WeaponCollisionEffect(collision,bounds)==CollisionEffect.GaleSeed)
        {
            Entity.EnterGale();
            BeginNativeGale(origin,()=>session.Entities.Random.Next().Value);
            return new(true,seed.SeedItem==ItemId.MysterySeed?SeedHitResult.ActivateRandomSeed:SeedHitResult.Activate,true);
        }
        SeedCollisionResponse response=base.ApplySeedCollision(bounds,origin,seed,collision,spawns);
        if(response.Contact&&seed.SeedItem==ItemId.MysterySeed&&response.Effect==SeedHitResult.Activate)
            response=response with {Effect=SeedHitResult.ActivateRandomSeed};
        return response;
    }

    public override BoomerangCollisionResponse ApplyBoomerangCollision(BoomerangItem item,ICollection<RoomEntitySpawn> spawns)
    {
        if(item.CollisionEnabled&&!GaleCaught&&!Entity.NativeHitPending&&
            RoomEntityManager.ObjectCollisionZOverlaps(CollisionZ,item.ZHigh,7)&&
            WeaponCollisionEffect(item.CollisionType,item.CollisionBounds)==CollisionEffect.Effect21)
        {
            if(!Entity.TakeSwordHit(item.Position,item.Damage))return default;
            Entity.DeferNativeZeroKnockbackHit(item.Position);
            CombatDescriptor.RequestSound(SoundId.SndBossDamage);
            return new(true,true);
        }
        return base.ApplyBoomerangCollision(item,spawns);
    }

    public override bool TryTakeEnemyOutcome(out RoomEnemyOutcome outcome)
    {
        if(!base.TryTakeEnemyOutcome(out outcome))return false;
        if(GaleCaught)return true;
        if(Entity.FirstFightDefeat)outcome=RoomEnemyOutcome.RoomCountDecrement();
        else if(!Entity.LastPairedDefeat)outcome=RoomEnemyOutcome.EnemyDie(CombatDescriptor.Source!.Value.KillableEnemyIndex);
        return true;
    }
}
