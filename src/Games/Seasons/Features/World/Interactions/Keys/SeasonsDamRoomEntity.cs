namespace Oracles;

// miscellaneous1.s: unblockingD3Dam. This slot runs independently of the
// keyhole and resumes its simple script on the update counter1 reaches zero.
internal sealed class SeasonsDamRoomEntity(SeasonsGameplaySession session, Vector2 position) :
    INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime
{
    internal const int Dam = 0x14;
    internal const byte CompleteSignal = 0x80;
    private const int Enabled = 0x40, Id = 0x41, SubId = 0x42, State = 0x44, Counter1 = 0x46;
    private NativeInteractionState _slot = null!;
    private readonly SimpleScriptRunner _script = new(session.Room, "floodgate_commands",
        () => (long)session.AnimationTicks, session.Entities.OnRoomTileChanged,
        session.Sound.PlayNativeSound, session.Rooms.TrySetTile);
    public Node2D? PresentationNode => null;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && _slot[State] == 0;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public void BindNativeInteractionSlot(int slot)
    {
        _slot = new(session.Memory, slot);
        _slot.Clear();
        _slot[Enabled] = 1;
        _slot[Id] = SeasonsInteractionId.Miscellaneous1;
        _slot[SubId] = Dam;
        _slot.Position = position;
    }
    public void ReleaseNativeInteractionSlot() => _slot.Clear();

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        if (_slot[Counter1] != 0 && --_slot[Counter1] != 0) return;
        if (NativeInitializationPending)
        {
            _slot[State] = 1;
            return;
        }
        Finished = _script.Advance(out int delay);
        _slot[Counter1] = delay;
        if (Finished)
            session.Memory.SetField("wTmpcfc0", (byte)(session.Memory.ReadField("wTmpcfc0") | CompleteSignal));
    }
}
