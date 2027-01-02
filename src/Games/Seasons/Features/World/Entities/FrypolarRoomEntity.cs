namespace Oracles;

internal sealed class FrypolarRoomEntity(FrypolarCharacter actor, EnemyCombatSourceDescriptor source, RoomEntityManager world)
    : DungeonBossRoomEntity<FrypolarCharacter>(actor, source, world, () => actor.ZHigh, true), ISeedCollisionTarget
{
    public override void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Entity.Update(frame, spawns);

    SeedCollisionResponse ISeedCollisionTarget.ApplySeedCollision(Rect2 bounds, Vector2 origin, SeedRecord seed,
        int collision, ICollection<RoomEntitySpawn> spawns)
    {
        if (WeaponCollisionEffect(collision, bounds) is null) return default;
        if (!Entity.TryChangeFormFromSeed(collision)) return new(true, SeedHitResult.None, false);
        return new(true, seed.SeedItem == ItemId.MysterySeed ? SeedHitResult.ActivateRandomSeed : SeedHitResult.Activate, false);
    }
}
