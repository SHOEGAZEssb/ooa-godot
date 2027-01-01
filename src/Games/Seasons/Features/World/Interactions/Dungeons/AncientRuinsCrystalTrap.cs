namespace Oracles;

// INTERAC $65: a reserved controller survives both connected rooms; two
// separately allocated bounds actors run after it in physical slot order.
internal sealed class AncientRuinsCrystalTrap(RoomEntityManager owner, OracleRoomData initialRoom, int subId)
    : INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IScrollPersistentRoomEntity,
    IScreenTransitionPreloadRoomEntity
{
    private OracleRoomData _room = initialRoom;
    private const int Phase = 0xcfd0, Interval = 0x78, TerminalPhase = 9;
    private NativeInteractionState _slot = null!;
    private byte[]? _upper, _lower;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && _slot[0x44] == 0;
    public bool PersistsAcrossScroll => !Finished && (_slot[0x40] & 2) != 0;
    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public void BindNativeInteractionSlot(int slot)
    {
        _slot = new(owner.RuntimeState, slot);
        _slot.Clear();
        _slot.InitializeHeader(0x65, subId);
    }
    public void ReleaseNativeInteractionSlot()
    {
        if (Finished) return;
        _slot.Clear();
        Finished = true;
    }
    private bool InTrap => _room.Group == 4 && _room.Id is 0xc5 or 0xc6;
    public void EnterRoom(OracleRoomData room)
    {
        _room = room;
        if (!InTrap) { ReleaseNativeInteractionSlot(); return; }
        if (subId != 0) return;
        CaptureBoundary();
        int phase = owner.RuntimeState.ReadWramByte(Phase);
        if (phase != 0) ApplyPhase(phase, reload: true);
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns) =>
        ScreenTransitionPresentation.Hidden;

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished || (owner.RuntimeState.ReadField("wScrollMode") & 1) == 0) return;
        if (!InTrap) { ReleaseNativeInteractionSlot(); return; }
        if (NativeInitializationPending)
        {
            _slot[0x40] |= 2;
            _slot[0x44] = subId == 0 ? 1 : 2;
            if (subId != 0) return;
            _slot[0x46] = Interval;
            CaptureBoundary();
            for (int child = 1; child <= 2 && owner.InteractionSlotAvailable; child++)
                owner.AddEntity(new AncientRuinsCrystalTrap(owner, _room, child));
            return;
        }
        int phase = owner.RuntimeState.ReadWramByte(Phase);
        if (subId == 0)
        {
            owner.RuntimeState.SetField("wDisableScreenTransitions", 0);
            owner.BeginHorizontalScreenShake(60);
            if (--_slot[0x46] != 0) return;
            _slot[0x46] = Interval;
            owner.RuntimeState.SetField("wDisableScreenTransitions", 1);
            owner.RuntimeState.SetWramByte(Phase, (byte)++phase);
            ApplyPhase(phase, reload: false);
            owner.OnSoundRequested(SoundId.SndDoorClose);
            owner.BeginVerticalScreenShake(15);
            if (phase < TerminalPhase) return;
            frame.Player.RequestLethalWallSquish(vertical: true);
            ReleaseNativeInteractionSlot();
            return;
        }
        if (phase == TerminalPhase)
        {
            owner.BeginScreenShake(8);
            frame.Player.SetScriptedCoordinateHigh(horizontal: false, 0x58);
            return;
        }
        int y = OracleObjectPosition.HighByte(frame.Player.Position.Y);
        int clamped = Math.Clamp(y, phase * 8 + 0x10, (0x15 - phase) * 8 - 0x0e);
        if (y != clamped) frame.Player.SetScriptedCoordinateHigh(horizontal: false, clamped);
    }
    private void CaptureBoundary()
    {
        int width = _room.WidthInTiles * 2;
        _upper = _room.ReadBackgroundMappingRectangle(new(0, 0), width, 2);
        _lower = _room.ReadBackgroundMappingRectangle(new(0, (_room.HeightInTiles * 2 - 2) * 8), width, 2);
    }
    private void ApplyPhase(int phase, bool reload)
    {
        int width = _room.WidthInTiles * 2, rows = _room.HeightInTiles * 2;
        byte[] mapping = _room.ReadBackgroundMappingRectangle(new(0, 0), width, rows);
        int rowBytes = width * 2;
        byte[] blank = new byte[phase * rowBytes];
        for (int i = 0; i < blank.Length; i += 2) { blank[i] = 0x80; blank[i + 1] = 0x0b; }
        // func_545a's blank bands and two copied source rows at each edge;
        // the live tile/attribute owner preserves palette, bank and flips.
        blank.CopyTo(mapping, 0);
        _upper!.CopyTo(mapping, phase * rowBytes);
        _lower!.CopyTo(mapping, (rows - 2 - phase) * rowBytes);
        blank.CopyTo(mapping, (rows - phase) * rowBytes);
        _room.SetBackgroundMappingRectangle(new(0, 0), width, mapping, owner.AnimationTick());
        // func_537e: OR the upper/lower collision half-mask or complete row.
        // On a room reload the native owner restores the current phase,
        // including the layout write on even phases (func_53c7).
        int row = (phase + 1) / 2;
        for (int x = 0; x < 16; x++)
        {
            WriteCollision((byte)(row * 16 + x), (byte)((phase & 1) == 0 ? 15 : 12));
            WriteCollision((byte)((10 - row) * 16 + x), (byte)((phase & 1) == 0 ? 15 : 3));
            if (reload && (phase & 1) == 0)
            {
                WriteLayout((byte)(row * 16 + x), 0xb0);
                WriteLayout((byte)((10 - row) * 16 + x), 0xb2);
            }
        }
        owner.OnRoomTileChanged();
    }
    private void WriteCollision(byte position, byte value)
    {
        if (_room.HasPackedLayoutStorage(position))
            _room.SetPackedTileCollision(position, (byte)(_room.ReadNativeCollisionByte(position, owner.RuntimeState) | value));
    }
    private void WriteLayout(byte position, byte tile)
    {
        if (_room.HasPackedLayoutStorage(position)) _room.WritePackedLayoutWithoutCollision(position, tile);
    }
}
