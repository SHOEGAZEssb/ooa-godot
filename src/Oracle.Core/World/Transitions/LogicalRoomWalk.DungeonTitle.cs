namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private Func<LogicalRoomGround, DungeonTitleAdmission?>? _findDungeonTitle;
    private DungeonTitleAdmission? _pendingDungeonTitle;
    public NativeTextbox? DungeonTitleBox { get; private set; }
    public (LayoutAddress Room, WalkingPosition Position)? DungeonEntranceCheckpoint { get; private set; }

    public void EnableDungeonTitles(Func<LogicalRoomGround, DungeonTitleAdmission?> find)
        => _findDungeonTitle = find;

    private void AdmitDungeonTitle()
    {
        // Interaction $12 only arms on the native doorway walk-in and from below.
        _pendingDungeonTitle = Position.Y >= 0x7800 ? _findDungeonTitle?.Invoke(Room) : null;
    }

    private void ObserveDungeonTitle()
    {
        if (_pendingDungeonTitle is not { } title || Vitality.Health == 0 ||
            !ContactGeometry.Overlaps(title.Placement.Position, Position, 14, 14))
            return;
        _pendingDungeonTitle = null;
        RememberFloorEntrance();
        DungeonEntranceCheckpoint = (Room.Address, Position);
        DungeonTitleBox = title.Box;
        DungeonTitleBox.Open();
        ControlsLocked = true;
        PoseAngle = 0xff;
    }

    private bool TickDungeonTitle(byte pressed, int frame)
    {
        if (DungeonTitleBox is not { } box)
            return false;
        ControlsLocked = true;
        PoseAngle = 0xff;
        box.Tick((pressed & 3) != 0, (pressed & 0xf0) != 0, frame);
        if (!box.IsOpen)
            DungeonTitleBox = null;
        return true;
    }
}
