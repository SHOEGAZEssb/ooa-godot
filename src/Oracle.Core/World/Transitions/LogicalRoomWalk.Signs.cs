namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private SignTextCatalog? _signs;
    private Func<LayoutAddress, RoomLayout?>? _signLayout;
    private Func<ushort, NativeTextbox?>? _findSignText;
    public NativeTextbox? SignText { get; private set; }
    public ushort? SignTextLine { get; private set; }

    /// <summary>Read native signs against the same metatiles and collision map as other room interactions.</summary>
    public void EnableSigns(SignTextCatalog signs, Func<LayoutAddress, RoomLayout?> findLayout, Func<ushort, NativeTextbox?> text)
        => (_signs, _signLayout, _findSignText) = (signs, findLayout, text);

    private bool TryReadSign()
    {
        if (_signs is not { } signs || _signLayout?.Invoke(Room.Address) is not { } layout ||
            ControlsLocked || _bracelet?.OwnsAction == true || Bomb?.Held == true)
            return false;
        var facing = (byte)Facing;
        var walls = walking.ScanWalls(Position, _tiles.Collisions);
        if (!AdjacentTile.FacesWall(facing, walls))
            return false;
        var cell = AdjacentTile.InFront(Position, facing);
        var x = cell & 15;
        var y = cell >> 4;
        if (x >= layout.Width || y >= layout.Height ||
            _tiles.MetatileOr(cell, layout.TileAt(x, y)) != SignTextCatalog.SignMetatile)
            return false;
        var line = facing == 0 ? signs.At(Room.Address, cell) : SignTextCatalog.WrongSide;
        if (_findSignText?.Invoke(line) is not { } box)
            return false;
        SignText = box;
        SignTextLine = line;
        box.Open();
        ControlsLocked = true;
        PoseAngle = 0xff;
        return true;
    }

    private bool TickSignText(byte pressed, int frame)
    {
        if (SignText is not { } box)
            return false;
        PoseAngle = 0xff;
        box.Tick((pressed & 3) != 0, (pressed & 0xf0) != 0, frame);
        if (!box.IsOpen)
            (SignText, SignTextLine) = (null, null);
        return true;
    }
}
