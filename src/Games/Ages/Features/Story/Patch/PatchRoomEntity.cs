
namespace Oracles;

internal sealed class PatchRoomEntity(NpcCharacter npc)
    : NpcCharacterRoomEntityAdapter(npc, npc.SetTransitionDrawOffset), IRoomBlocker, ITalkTarget,
      IFixedRoomEntity, INativeInteractionRoomEntity,
      IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, INativeObjectGraphicsInitialization
{
    private PatchEvent? _owner;
    private bool _graphicsVisited;
    public bool NativeInitializationPending => _owner?.SlotInitializationPending(Entity.Record.SubId) == true;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => !_graphicsVisited && Entity.Active &&
        _owner?.GraphicsAdmissionReady(Entity.Record.SubId) == true
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(Entity.Record.Id, Entity.Record.SubId) : null;
    internal NpcCharacter Npc => Entity;
    internal void Bind(PatchEvent owner) => _owner = owner;
    public bool UpdatesDuringDialogue => Entity.Record.SubId < 2 || _owner?.SlotInitializationPending(Entity.Record.SubId) == true;
    public bool UpdatesDuringRoomEntityFreeze => UpdatesDuringDialogue || _owner?.KeepsInteractionsRunning == true;
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!Entity.Active) return;
        // The shared dispatcher has completed any necessary graphics transfer
        // before this handler's qualifying native state-zero visit.
        if (PendingGraphicsHeader.HasValue) _graphicsVisited = true;
        _owner?.UpdateActorSlot(Entity.Record.SubId);
    }
    public bool BlocksLink(Vector2 center) => Entity.Record.SubId < 2 && !NativeInitializationPending && Entity.BlocksLinkCenter(center);
    public NpcCharacter? FindTalkTarget(Player player) => Entity.Record.SubId < 2 && !NativeInitializationPending && Entity.CanTalkTo(player) ? Entity : null;
}
