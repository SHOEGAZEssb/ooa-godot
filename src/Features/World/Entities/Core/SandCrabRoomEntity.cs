
namespace Oracles;

internal sealed class SandCrabRoomEntity
    : CombatEnemyRoomEntityAdapter<SandCrabCharacter>, IFixedRoomEntity, IScreenTransitionPreloadRoomEntity
{
    internal SandCrabRoomEntity(
        SandCrabCharacter sandCrab,
        EnemyCombatSourceDescriptor combatSource,
        Action<int> soundRequested)
        : base(
            sandCrab,
            sandCrab.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(
                combatSource,
                sandCrab,
                sandCrab.Record.DamageQuarters,
                sandCrab.TakeSwordHit,
                sandCrab.TakeBurnHit,
                sandCrab.ApplySwordKnockback,
                soundRequested), collisionZ: () => sandCrab.ZFixed >> 8)
    { }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (Entity.InitializationPending) Entity.InitializeMovement();
        return ScreenTransitionPresentation.Visible;
    }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(frame.ScentSeedTarget);
}
