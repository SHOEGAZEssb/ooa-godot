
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

    internal static WallmasterRoomEntity Create(ImportedEnemyDefinition definition, RoomObjectRecord source,
        OracleRoomData room, Vector2 position, int instance, EnemyCombatSourceDescriptor combat,
        RoomEntityManager owner, int destinationGroup, int destinationRoom)
    {
        var wallmaster = new WallmasterCharacter
        {
            Name = $"Wallmaster_{source.Order}_{instance}",
            ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex
        };
        WallmasterCharacter? SpawnHand()
        {
            var allocated = owner.TryAllocateEnemy(_ =>
            {
                var hand = new WallmasterCharacter { Name = "WallmasterHand", ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex };
                hand.Initialize(definition with { SubId = 1 }, room, Vector2.Zero, 0, owner.Random, parent: wallmaster);
                return new WallmasterRoomEntity(hand, owner.OnSoundRequested, owner.OnRoomWarpRequested,
                    source.Group, source.Room, destinationGroup, destinationRoom,
                    combat with { SubId = 1, ObjectFlags = EnemyCombatSourceDescriptor.Uncounted, KillableEnemyIndex = 0 });
            }, nativeEnabled: 1);
            return allocated?.Node as WallmasterCharacter;
        }
        wallmaster.Initialize(definition, room, position, source.Y, owner.Random, spawnChild: SpawnHand);
        return new WallmasterRoomEntity(wallmaster, owner.OnSoundRequested, owner.OnRoomWarpRequested,
            source.Group, source.Room, destinationGroup, destinationRoom, combat);
    }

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
                completedOutcome: () => wallmaster.Record.SubId != 0 ?
                    RoomEnemyOutcome.EnemyDieUncounted() : RoomEnemyOutcome.SilentDefeat(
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

}
