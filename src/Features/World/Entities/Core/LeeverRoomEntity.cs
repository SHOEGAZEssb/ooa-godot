
namespace Oracles;

internal sealed class LeeverRoomEntity
    : CombatEnemyRoomEntityAdapter<LeeverCharacter>, IFixedRoomEntity,
        IScreenTransitionPreloadRoomEntity, IPostObjectMeleeCollisionRoomEntity
{
    public bool MeleeReportsContact => true;

    internal LeeverRoomEntity(
        LeeverCharacter leever,
        EnemyCombatSourceDescriptor combatSource,
        Action<int> soundRequested)
        : base(
            leever,
            leever.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(
                combatSource,
                leever,
                leever.Record.DamageQuarters,
                leever.TakeSwordHit,
                leever.TakeBurnHit,
                leever.ApplySwordKnockback,
                soundRequested))
    { }

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns) =>
        Entity.UpdateFrame(
            frame.Player.Position,
            frame.Player.FacingVector,
            frame.Counter,
            frame.LinkTarget ?? frame.Player.EnemyContactPosition);

    public override void HandleLinkContact(Player player) => HandleNativeLinkContact(player, Entity.Record.DamageQuarters);

    public ScreenTransitionPresentation PrepareForScreenTransition(
        ICollection<RoomEntitySpawn> spawns)
    {
        Entity.PrepareForScreenTransition();
        return ScreenTransitionPresentation.Hidden;
    }
}
