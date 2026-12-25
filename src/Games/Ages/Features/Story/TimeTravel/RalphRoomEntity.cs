namespace Oracles;

// INTERAC_RALPH $37:$0d: state zero loads graphics, selects the script,
// then runs its first commands and animation on that same native slot visit.
internal sealed class RalphRoomEntity : NativeNpcRoomEntity
{
    private readonly RalphPortalEvent _owner;

    internal RalphRoomEntity(NpcCharacter npc, RoomEventContext context, RalphPortalEvent owner)
        : base(npc, context.Entities.RuntimeState, context.Player, _ => npc.Record.DownAnimation,
            _ => npc.Message)
    {
        _owner = owner;
        InitializationGraphics = () => InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot)
            .Get(AgesInteractionId.Ralph, 0x0d);
    }

    protected override int InitialNativeTextId => 0;

    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
        => _owner.InitializeActor(this);

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        _owner.AdvanceActor(this);
        return true;
    }
}
