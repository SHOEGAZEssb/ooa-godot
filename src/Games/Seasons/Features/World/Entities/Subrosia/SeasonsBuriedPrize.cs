namespace Oracles;

// miscellaneous1.s: the exit lock and a possible ore reward occupy separate slots.
internal sealed class SeasonsBuriedPrize(SeasonsGameplaySession session, OracleRoomData room,
    NativeObjectInstruction source) : INativeInteractionRoomEntity, IFixedRoomEntity,
    IScreenTransitionPreloadRoomEntity, IRoomEntityLifetime
{
    internal const int Ore = 0x09, FeatherGate = 0x16;
    private const byte Dug = 0xff;
    private readonly Vector2 _position = new(source.X, source.Y);
    private readonly NativeScriptInputControl _control = new(session.Memory);
    private byte _originalTile;
    public bool NativeInitializationPending { get; private set; } = true;
    public bool Finished { get; private set; }
    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public void ReleaseNativeInteractionSlot() => _control.Cancel();

    private void Initialize()
    {
        NativeInitializationPending = false;
        if (source.SubId == FeatherGate)
        {
            _originalTile = room.GetMetatile(_position);
            _control.SetScreenTransitionsDisabled(1);
        }
        else if (source.Var03 == 0 && session.Save.HasRoomFlag(room.Group, room.Id, OracleSaveData.RoomFlagItem))
            Finished = true;
        else session.Memory.SetField("wccaa", (byte)room.GetPackedPosition(_position));
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) { Initialize(); return; }
        if (source.SubId == FeatherGate)
        {
            _control.SetScreenTransitionsDisabled(1);
            if (room.GetMetatile(_position) == _originalTile) return;
            _control.SetScreenTransitionsDisabled(0);
            Finished = true;
        }
        else if (session.Memory.ReadField("wccaa") == Dug)
        {
            // retry every visit until a PART slot opens, using Link's current direction.
            int angle = session.Memory.ReadWramByte(0xd008) * ObjectAngle.Right;
            Finished = session.Entities.TryCreatePart(new ItemDropSpawn(ItemDropDatabase.FiftyOreChunks, _position, angle, DugUp: true));
        }
    }
}
