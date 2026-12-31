
namespace Oracles;

// miscellaneous1.s: interaction6b_subid13/14. The state-0 WRAM writes
// change logical layout/collision only; the loaded background stays intact.
internal sealed class GoronBombStatueRoomEntity
    : NpcCharacterRoomEntityAdapter, IFixedRoomEntity, IRoomBlocker, INativeObjectGraphicsInitialization, IScreenTransitionPreloadRoomEntity
{
    private bool _initialized;
    internal NpcCharacter Npc => Entity;
    internal int NativeState => _initialized ? 1 : 0;
    public byte? PendingGraphicsHeader => !_initialized
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(Entity.Record.Id, Entity.Record.SubId) : null;

    internal GoronBombStatueRoomEntity(
        NpcCharacter npc, OracleRoomData room, Func<long> animationTick)
        : base(npc, npc.SetTransitionDrawOffset)
    {
        // no collision-radius initializer runs: retain the cleared object
        // radii rather than the ordinary NPC adapter's $06/$06 defaults.
        npc.SetCollisionRadii(0, 0);
        npc.SetAnimationRate(0);
        room.SetPositionTileAndCollision(
            npc.Position, 0x00, 0x0f, animationTick(), preserveRenderedTile: true);
    }

    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        _initialized = true;
        // The native state-zero handler falls through to the relative-priority
        // helper with terrain effects before the incoming scrolling pass freezes.
        Entity.SetTerrainEffectsEnabled(true);
        return base.PrepareForScreenTransition(spawns);
    }

    ScreenTransitionPresentation IScreenTransitionPreloadRoomEntity.PrepareForScreenTransition(
        Player? player, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized && player is not null)
            Entity.PushPlayerAwayAndUpdateDrawPriority(player);
        return PrepareForScreenTransition(spawns);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        _initialized = true;
        Entity.PushPlayerAwayAndUpdateDrawPriority(frame.Player);
    }

    public bool BlocksLink(Vector2 linkCenter) => Entity.BlocksLinkCenter(linkCenter);
}
