
namespace Oracles;

internal sealed class WallmasterRoomEntity
    : CombatEnemyRoomEntityAdapter<WallmasterCharacter>, IFixedRoomEntity, IScreenTransitionPreloadRoomEntity
{
    private readonly Action<int> _soundRequested;
    private readonly Action<Warp> _warpRequested;
    private readonly int _group;
    private readonly int _room;
    private readonly int _destinationGroup;
    private readonly int _destinationRoom;

    public override int DimitriCollisionType => Entity.CollisionIdentity;

    public WallmasterRoomEntity(
        WallmasterCharacter wallmaster,
        Action<int> soundRequested,
        Action<Warp> warpRequested,
        int group,
        int room,
        int destinationGroup,
        int destinationRoom,
        EnemyCombatSourceDescriptor combatSource)
        : base(
            wallmaster, wallmaster.SetTransitionDrawOffset,
            EnemyCombatDescriptor.FromSource(
                combatSource,
                new EnemyCombatComponent(
                    () => wallmaster.IsDead,
                    () => wallmaster.CollisionBounds,
                    wallmaster.TakeSwordHit,
                    wallmaster.TakeBurnHit,
                    player =>
                    {
                        if (wallmaster.HandleLinkContact(player))
                            soundRequested(SoundId.SndBossDead);
                    },
                    wallmaster.TakeDeathPuff,
                    (sourcePosition, strength) =>
                    {
                        wallmaster.ApplySwordKnockback(
                            sourcePosition, strength);
                        soundRequested(
                            SoundId.SndDamageEnemy);
                    }),
                completedOutcome: () =>
                    RoomEnemyOutcome.SilentDefeat(
                        combatSource.KillableEnemyIndex,
                        combatSource.CountsAsEnemy)),
            collisionZ: () => wallmaster.ZFixed >> 8)
    {
        _soundRequested = soundRequested;
        _warpRequested = warpRequested;
        _group = group;
        _room = room;
        _destinationGroup = destinationGroup;
        _destinationRoom = destinationRoom;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Entity.InitializeState();
        return Entity.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        Entity.UpdateFrame(frame.Player, _soundRequested);
        if (Entity.TakeDeathPuff() is { } deathPuff)
            spawns.Add(deathPuff);
        if (Entity.TakeWarpedPlayer() is null)
            return;
        _warpRequested(new Warp(
            _group, _room, -1, 0, 0,
            _destinationGroup, _destinationRoom, 0x87, 0, WarpDestinationTransition.EnterScreen));
    }

    public override bool TryTakeEnemyOutcome(out RoomEnemyOutcome outcome)
    {
        if (Entity.TakeUncountedDeath())
        {
            outcome = RoomEnemyOutcome.EnemyDieUncounted();
            return true;
        }
        return base.TryTakeEnemyOutcome(out outcome);
    }
}
