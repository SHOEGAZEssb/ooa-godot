
namespace Oracles;

internal sealed class RosaNpcRoomEntity : NpcRoomEntity
{
    private readonly InventoryState _inventory;
    internal TokayAttachedVisualRoomEntity? Shovel { get; }
    internal bool ScriptOwnsNativeUpdate { get; set; }

    internal RosaNpcRoomEntity(NpcCharacter npc, InventoryState inventory,
        TokayAttachedVisualRoomEntity? shovel) : base(npc, deleteInactiveScripted: true)
    {
        _inventory = inventory;
        Shovel = shovel;
        // rosa.s checks linked status and essence bit before graphics, but
        // the placed interaction still owns its state-zero allocation.
        OrdinaryInitializationGraphics = InteractionGraphicsHeaders.For(npc.AssetRoot).Get(npc.Record.Id, npc.Record.SubId);
        InitializationGraphicsBeforePredicate = false;
        InitializationTail = NpcInitializationTail.Return;
    }

    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!ScriptOwnsNativeUpdate) RunNativeUpdate(frame.Player);
        return true;
    }

    internal void RunNativeUpdate(Player player)
    {
        if (_inventory.HasTreasure(TreasureId.Shovel))
            Entity.FaceLinkAndAnimateOneUpdate(player);
        else
            Entity.AnimateAsNpcOneUpdate(player);
    }
}
