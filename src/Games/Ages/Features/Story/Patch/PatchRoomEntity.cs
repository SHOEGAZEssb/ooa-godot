
namespace Oracles;

internal sealed class PatchRoomEntity(NpcCharacter npc, OracleRuntimeState memory)
    : NpcCharacterRoomEntityAdapter(npc, npc.SetTransitionDrawOffset), IRoomBlocker, ITalkTarget,
      IFixedRoomEntity, INativeInteractionRoomEntity,
      IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, INativeObjectGraphicsInitialization
{
    private PatchEvent? _owner;
    private NativeInteractionState? _allocation;
    private bool OwnsPatchBody => Entity.Record.SubId is 0 or 1;
    internal int? NativeEnabled => _allocation?[0x40];
    internal int NativePatchState => NativeInitializationPending ? 0 : _owner?.State ?? 0;
    internal int? BrokenItemState => _owner?.BrokenItemState;
    internal PatchRoomEntity? BrokenItemCart => _owner?.CartOwner;
    internal int? FixedItemState => _owner?.FixedItemState(Entity);
    internal int? FixedItemCounter => _owner?.FixedItemCounter(Entity);
    internal NpcCharacter? FixedItemParent => _owner?.FixedItemParent(Entity);
    public bool ReleaseBindingOnNpcDeactivation => OwnsPatchBody;
    public void BindNativeInteractionSlot(int slot)
    {
        if (!OwnsPatchBody) return;
        _allocation = new(memory, slot);
        _allocation[0x40] = 1;
        _allocation[0x41] = Entity.Record.Id;
        _allocation[0x42] = Entity.Record.SubId;
        _allocation[0x43] = Entity.Record.Var03;
    }
    public void ReleaseNativeInteractionSlot()
    {
        _allocation?.Clear();
        _allocation = null;
    }
    private bool _graphicsVisited;
    private Vector2 _cartPosition = npc.Position;
    internal int CartState { get; set; }
    internal int CartAngle { get; set; }
    internal int CartSpeed { get; private set; }
    internal Vector2 CartPosition => _cartPosition;
    internal void InitializeCart(int angle, int speed, int radius)
    {
        CartAngle = angle; CartSpeed = speed; CartState = 1;
        Entity.SetCollisionRadii(radius, radius);
        Entity.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex);
        Entity.SetScriptVisible(true);
    }
    internal void SetCartPosition(Vector2 position)
    {
        _cartPosition = position;
        Entity.Position = OracleObjectMath.ToPixelPosition(position);
    }
    internal void ResetCartPositionHigh(Vector2 position)
        => SetCartPosition(position + _cartPosition - _cartPosition.Floor());
    internal void AdvanceCart(OracleRuntimeState memory)
        => Entity.Position = NativeObjectMovement.ApplySpeed(memory, ref _cartPosition, CartSpeed, CartAngle);

    public bool NativeInitializationPending => Entity.Record.SubId == 2 ? CartState == 0 :
        _owner?.SlotInitializationPending(Entity.Record.SubId) == true;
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
        bool initializesPatch = OwnsPatchBody && NativeInitializationPending;
        _owner?.UpdateActorSlot(Entity.Record.SubId);
        // patch_subid00/01 call interactionSetAlwaysUpdateBit on their
        // actual state-zero visit. Deletion retires the allocation.
        if (initializesPatch && Entity.Active && _allocation is { } allocation)
            allocation[0x40] |= 0x80;
    }
    public bool BlocksLink(Vector2 center) => Entity.Record.SubId < 2 && !NativeInitializationPending && Entity.BlocksLinkCenter(center);
    public NpcCharacter? FindTalkTarget(Player player) => Entity.Record.SubId < 2 && !NativeInitializationPending && Entity.CanTalkTo(player) ? Entity : null;
}
