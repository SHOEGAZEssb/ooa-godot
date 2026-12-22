
namespace Oracles;

/// <summary>Retains a placed actor slot for a room event to discover and control.</summary>
internal sealed class EventOwnedNpcRoomEntity(NpcCharacter npc)
    : NpcCharacterRoomEntityAdapter(
        RequireEventOwned(npc), npc.SetTransitionDrawOffset),
        IVariableRoomEntity, IRoomBlocker, ITalkTarget, IOrdinaryNpcEntity, INativeObjectGraphicsInitialization
{
    internal Func<byte>? ArrivalGraphics { private get; init; }
    byte? INativeObjectGraphicsInitialization.PendingGraphicsHeader => ArrivalGraphics?.Invoke();
    bool INativeObjectGraphicsInitialization.GraphicsOnlyOnRoomArrival => true;
    private bool _positionInitialized;
    public bool RefreshVisibility { get; private set; } = true;
    // a native state-zero predicate must not delete an initialized actor when
    // a different live actor later changes the same room/save byte.
    internal void RetainInitializedVisibility() => RefreshVisibility = false;
    // imported positions model native state zero, before the event starts
    // moving its actor. Unrelated WRAM notifications must not restore them.
    public bool RefreshPosition => !_positionInitialized;
    public void CompleteStoryInitialization() => _positionInitialized = true;
    public NpcCharacter Npc => Entity;
    public void Update(double delta, Player player) =>
        // the event's native handler admits state zero to drawing. Generic
        // presentation must not expose a pose before that handler runs.
        Entity.UpdateNpc(delta, player.Position, initializeVisibility: false);
    public bool BlocksLink(Vector2 linkCenter) =>
        Entity.BlocksLinkCenter(linkCenter);
    public NpcCharacter? FindTalkTarget(Player player) =>
        Entity.CanTalkTo(player) ? Entity : null;

    private static NpcCharacter RequireEventOwned(NpcCharacter npc)
    {
        if (npc.Record.Implementation !=
            NpcImplementationClassification.EventOwned)
        {
            throw new InvalidOperationException(
                $"NPC {npc.Record.Group}:{npc.Record.Room:x2} " +
                $"${npc.Record.Id:x2}:${npc.Record.SubId:x2} " +
                $"var03=${npc.Record.Var03:x2} cannot use the event-owned " +
                $"adapter with classification {npc.Record.Implementation}.");
        }
        return npc;
    }
}
