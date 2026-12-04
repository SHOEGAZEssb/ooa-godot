namespace Oracle.Core;

/// <summary>A sourced standing NPC placement and its ordinary A-button response.</summary>
public readonly record struct NpcTalkPlacement(byte Group, byte Room, byte Y, byte X, byte RadiusY, byte RadiusX, ushort Text, byte RequiredStoryFlag = 0, SceneProgram? Script = null, ushort RepeatText = 0, ushort VisibleUpdates = 0, ushort MoveAfter = 0, sbyte MoveX = 0, sbyte MoveY = 0)
{
    public WalkingPosition Position => new((ushort)(X << 8), (ushort)(Y << 8));

    /// <summary>Resource identity shared by the capture and room previews.</summary>
    public string ArtworkKey => $"{Group:x2}{Room:x2}-{Text:x4}-{Y:x2}{X:x2}";

    internal bool IsPresent(LayoutAddress address, Func<byte, bool>? hasFlag)
        => Group == address.Group && Room == address.Index && (RequiredStoryFlag == 0 || hasFlag?.Invoke(RequiredStoryFlag) == true);

    internal WalkingPosition Separate(WalkingPosition position)
        => ContactGeometry.Separate(Position, position, RadiusY + 6, RadiusX + 6);

    public bool CanTalkFrom(WalkingPosition position, byte facing)
        => AButtonReach.Contains(position, facing, X, Y, RadiusX, RadiusY);
}

internal static class AButtonReach
{
    internal static bool Contains(WalkingPosition position, byte facing, int x, int y, int radiusX, int radiusY)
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
        return Math.Abs(px - x) < radiusX && Math.Abs(py - y) < radiusY;
    }
}

/// <summary>Ordinary talk admission and the existing modal textbox.</summary>
public sealed class NpcDialogue(NpcTalkPlacement placement, NativeTextbox? box, NativeTextbox? repeat = null)
{
    public NpcTalkPlacement Placement { get; } = placement;
    private bool _heard;
    public NativeTextbox? Box { get; private set; } = box;
    internal ushort CurrentTextId => repeat is not null && ReferenceEquals(repeat, Box) ? Placement.RepeatText : Placement.Text;
    public byte? MapAdvice { get; private set; }
    public byte Cues { get; private set; }
    private SceneScript? _conversation;

    public bool TryOpen(byte group, byte room, bool canTalk, WalkingPosition position, byte facing, bool aPressed)
    {
        CompleteConversation(position);
        if (Box is not { IsOpen: false } text || group != Placement.Group || room != Placement.Room || !canTalk ||
            !aPressed || !Placement.CanTalkFrom(position, facing))
            return false;
        if (_heard && repeat is not null)
        {
            Box = repeat;
            repeat.Open();
            return true;
        }
        if (Placement.Script is { } program)
        {
            _conversation = new SceneScript(program, PublishEffect);
            _conversation.Tick(SceneSignal.None, position);
            if (_conversation.Text != Placement.Text)
                throw new InvalidDataException("The NPC script did not open its imported text.");
        }
        _heard = true;
        text.Open();
        return true;
    }

    internal void CompleteConversation(WalkingPosition position)
    {
        if (_conversation is null || Box?.IsOpen != false)
            return;
        _conversation.CloseText();
        _conversation.Tick(SceneSignal.None, position);
        if (!_conversation.Complete)
            throw new InvalidDataException("A single-line NPC script must end after its text.");
        _conversation = null;
    }

    private void PublishEffect(SceneEffect effect, byte value)
    {
        switch (effect)
        {
            case SceneEffect.SetPresentMapAdvice:
                MapAdvice = value;
                break;
            case SceneEffect.PublishCue:
                Cues |= value;
                break;
            default:
                throw new InvalidDataException("This NPC dialogue does not support the requested script effect.");
        }
    }
}
