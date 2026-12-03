namespace Oracle.Core;

/// <summary>A sourced standing NPC placement and its ordinary A-button response.</summary>
public readonly record struct NpcTalkPlacement(byte Group, byte Room, byte Y, byte X, byte RadiusY, byte RadiusX, ushort Text, byte RequiredStoryFlag = 0)
{
    public WalkingPosition Position => new((ushort)(X << 8), (ushort)(Y << 8));

    public bool CanTalkFrom(WalkingPosition position, byte facing)
    {
        const int reach = 10;
        var (dx, dy) = facing switch
        {
            0 => (0, -reach),
            1 => (reach, 0),
            2 => (0, reach),
            3 => (-reach, 0),
            _ => throw new ArgumentOutOfRangeException(nameof(facing)),
        };
        var px = ((position.X >> 8) + dx) & 255;
        var py = ((position.Y >> 8) + dy) & 255;
        // The native A-button list compares absolute distances strictly.
        return Math.Abs(px - X) < RadiusX && Math.Abs(py - Y) < RadiusY;
    }
}

/// <summary>Ordinary talk admission and the existing modal textbox.</summary>
public sealed class NpcDialogue(NpcTalkPlacement placement, NativeTextbox box)
{
    public NpcTalkPlacement Placement { get; } = placement;
    public NativeTextbox Box { get; } = box;

    public bool TryOpen(byte group, byte room, bool canTalk, WalkingPosition position, byte facing, bool aPressed)
    {
        if (Box.IsOpen || group != Placement.Group || room != Placement.Room || !canTalk ||
            !aPressed || !Placement.CanTalkFrom(position, facing))
            return false;
        Box.Open();
        return true;
    }
}
