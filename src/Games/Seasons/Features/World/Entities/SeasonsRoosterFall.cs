namespace Oracles;

// flyingRooster_subidBit7Set stays in state zero through the downward scroll.
internal sealed class SeasonsRoosterFall(SeasonsGameplaySession session) : INativeInteractionRoomEntity,
    IFixedRoomEntity, IRoomEntityLifetime, IScrollPersistentRoomEntity
{
    private const byte FallHelper = 0x80, Persistent = 3, Airborne = 0x80;
    private const byte ScrollPhases = 0x0e, ArrivalZ = 0xe8, ArrivalY = 0x28;
    private NativeInteractionState _slot = null!;

    internal static void Spawn(SeasonsGameplaySession session)
    {
        var owner = session.Entities;
        if (owner.TryAllocateInteraction(() => new SeasonsRoosterFall(session)) != null) return;
        // unchecked getFreeInteractionSlot leaves hl=$e040 (echo of sound RAM).
        owner.WriteSoundAllocationAlias(0xc040, SeasonsInteractionId.FlyingRooster);
        owner.WriteSoundAllocationAlias(0xc041, FallHelper);
        owner.WriteSoundAllocationAlias(0xc040, Persistent);
    }

    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public bool Finished { get; private set; }
    public bool PersistsAcrossScroll => true;
    public bool NativeInitializationPending => true;
    public void EnterRoom(OracleRoomData room) { }
    public void BindNativeInteractionSlot(int slot)
    {
        _slot = new(session.Memory, slot);
        _slot.Clear();
        _slot[0x40] = Persistent;
        _slot[0x41] = SeasonsInteractionId.FlyingRooster;
        _slot[0x42] = FallHelper;
    }
    public void ReleaseNativeInteractionSlot() => _slot.Clear();

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        var link = session.Link;
        if ((session.RoomId & 0xf0) == 0)
        {
            if (link.ScriptedZHigh != 0) return;
            link.SetScriptedCoordinateHigh(false, (int)link.Position.Y + 1);
            session.Memory.SetField("wLinkInAir", Airborne);
            session.Memory.SetField("wScreenTransitionDirection", ScreenBoundaryController.ForcedDown);
            return;
        }
        if ((session.Memory.ReadField("wScrollMode") & ScrollPhases) != 0) return;
        link.SetScriptedZHigh(ArrivalZ);
        link.SetScriptedCoordinateHigh(false, ArrivalY);
        Finished = true;
    }
}
