namespace Oracles;

// rupeeRoomRupees.s reads the active tile sampled by Link's collision pass.
internal sealed class SeasonsRupeeRoomEntity(SeasonsGameplaySession session,SeasonsRupeeRooms.Grid grid) :
    INativeInteractionRoomEntity,IFixedRoomEntity,IScreenTransitionPreloadRoomEntity
{
    private NativeInteractionState _state=null!;
    public bool NativeInitializationPending=>_state[0x44]==0;
    public Node2D? PresentationNode=>null;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public void BindNativeInteractionSlot(int slot)
    {
        _state=new(session.Memory,slot); _state.Clear();
        _state[0x40]=1; _state[0x41]=0x1d; _state[0x42]=grid.SubId;
    }
    private void Initialize()
    {
        _state[0x44]=1; _state[0x70]=grid.Origin; _state.SetWord(0x71,grid.Address);
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    { Initialize(); return ScreenTransitionPresentation.Hidden; }
    public void UpdateFrame(RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) {Initialize();return;}
        if (session.Memory.ReadField("wActiveTileIndex") is not (0x3c or 0x3d)) return;
        byte position=session.Memory.ReadField("wActiveTilePos");
        int delta=(position-grid.Origin)&255, x=delta&15, y=delta>>4;
        if (x>=8 || y>=8) throw new InvalidOperationException($"INTERAC $1d: rupee tile ${position:x2} outside grid ${grid.Origin:x2}.");
        int address=grid.Address+y;
        session.Save.WriteWramByte(address,(byte)(session.Save.ReadWramByte(address)|(1<<x)));
        int value=grid.Rewards[session.Entities.Random.Next().Value&15];
        if (RingEffects.DropMultiplier(session.Inventory,RingDropKind.Rupee)==2) value++;
        session.Inventory.GiveTreasure(TreasureId.Rupees,value);
        if (session.Rooms.TrySetTile(position,0xa0)) session.Entities.OnRoomTileChanged();
    }
}
