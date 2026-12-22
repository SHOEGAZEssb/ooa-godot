
namespace Oracles;

internal sealed class BoomerangMoblinRoomEntity
    : CombatEnemyRoomEntityAdapter<BoomerangMoblinCharacter>, IFixedRoomEntity, IScreenTransitionPreloadRoomEntity
{
    public BoomerangMoblinRoomEntity(
        BoomerangMoblinCharacter moblin,
        EnemyCombatSourceDescriptor combatSource,
        Action<int> soundRequested)
        : base(
            moblin, moblin.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(
                combatSource,
                moblin,
                moblin.Record.DamageQuarters,
                moblin.TakeSwordHit,
                moblin.TakeBurnHit,
                moblin.ApplySwordKnockback,
                soundRequested))
    { }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        // The native scroll pass visits state zero once; its route and RNG
        // are already committed when normal movement resumes.
        if (Entity.InitializationPending) Entity.UpdateFrame(Vector2.Zero);
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        int angle = Entity.UpdateFrame(
            frame.LinkTarget ?? frame.Player.EnemyContactPosition, frame.ScentSeedTarget);
        if (angle >= 0)
            spawns.Add(new MoblinBoomerangSpawn(Entity, Entity.Position, angle));
    }
}

internal sealed record EnemyDeathPuffSpawn(
    Vector2 Position,
    bool HighKnockback = false,
    int EnemyId = -1,
    bool DecrementsRoomCount = false,
    bool DropsItem = true,
    int ZHigh = 0)
    : RoomEntitySpawn;

internal sealed record MoblinBoomerangSpawn(
    BoomerangMoblinCharacter Owner,
    Vector2 Position,
    int Angle) : RoomEntitySpawn;
