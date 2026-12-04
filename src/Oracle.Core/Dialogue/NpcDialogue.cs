namespace Oracle.Core;

/// <summary>A sourced standing NPC placement and its ordinary A-button response.</summary>
public readonly record struct NpcTalkPlacement(byte Group, byte Room, byte Y, byte X, byte RadiusY, byte RadiusX, ushort Text, byte RequiredStoryFlag = 0, SceneProgram? Script = null, ushort RepeatText = 0, ushort VisibleUpdates = 0, ushort MoveAfter = 0, sbyte MoveX = 0, sbyte MoveY = 0, NpcCueDialogue? CueDialogue = null, bool CueAlreadyMoved = false)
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

/// <summary>A different response selected only after the room's prerequisite conversations.</summary>
public readonly record struct NpcCueDialogue(byte RequiredCues, byte CompletionCue, ushort Text, NpcCueMotion? Motion = null)
{
    internal bool IsReady(byte cues) => (cues & ~CompletionCue) == RequiredCues;

    internal SceneProgram Program()
    {
        var commands = new List<SceneInstruction>();
        if (Motion is { } motion)
        {
            if (motion.Before > 0)
                commands.Add(new(SceneOp.WaitFrames, Value: motion.Before));
            commands.Add(new(SceneOp.WalkAxisPath));
            if (motion.After > 0)
                commands.Add(new(SceneOp.WaitFrames, Value: motion.After));
            if (motion.DoneRoomFlag != 0)
                commands.Add(new(SceneOp.ApplyEffect, Value: motion.DoneRoomFlag, Effect: SceneEffect.SetRoomFlag));
        }
        commands.Add(new(SceneOp.ShowText, Value: Text));
        commands.Add(new(SceneOp.ApplyEffect, Value: CompletionCue, Effect: SceneEffect.PublishCue));
        commands.Add(new(SceneOp.End));
        return new([.. commands]);
    }
}

/// <summary>A short sourced actor move gated by an ordinary A-button conversation.</summary>
public readonly record struct NpcCueMotion(byte Before, byte Duration, byte After, short StepX, short StepY, byte DoneRoomFlag = 0);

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
public sealed class NpcDialogue(NpcTalkPlacement placement, NativeTextbox? box, NativeTextbox? repeat = null, NativeTextbox? cueText = null)
{
    public NpcTalkPlacement Placement { get; } = placement;
    private bool _heard;
    private bool _completedCue = placement.CueAlreadyMoved;
    internal byte PendingRoomFlags { get; set; }
    private NativeTextbox? _selectedBox;
    public NativeTextbox? Box => _selectedBox ?? box;
    public WalkingPosition Position { get; private set; } = InitialPosition(placement);
    public int? MotionAge { get; private set; }
    internal bool HoldsControl => _conversation is not null || Box?.IsOpen == true;
    internal ushort CurrentTextId { get; private set; }
    public byte? MapAdvice { get; private set; }
    public byte Cues { get; private set; }
    private SceneScript? _conversation;
    private NpcCueMotion? _motion;

    public bool TryOpen(byte group, byte room, bool canTalk, WalkingPosition position, byte facing, bool aPressed, byte visitCues = 0)
    {
        if (_conversation?.Text is not null && Box?.IsOpen == false)
            TickConversation(position);
        if (HoldsControl || group != Placement.Group || room != Placement.Room || !canTalk ||
            !aPressed || !AButtonReach.Contains(position, facing, Position.X >> 8, Position.Y >> 8, Placement.RadiusX, Placement.RadiusY))
            return false;
        var cue = Placement.CueDialogue;
        var useCue = cue is { } response && cueText is not null && (_completedCue || response.IsReady(visitCues));
        var (text, id, program) = useCue
            ? (cueText, cue!.Value.Text, _completedCue ? null : cue.Value.Program())
            : _heard && repeat is not null ? (repeat, Placement.RepeatText, null)
            : (box, Placement.Text, Placement.Script);
        if (text is null)
            return false;
        (_selectedBox, CurrentTextId) = (text, id);
        _heard = true;
        if (program is null)
            text.Open();
        else
        {
            _motion = useCue ? cue!.Value.Motion : null;
            _conversation = new SceneScript(program, PublishEffect, advanceMotion: AdvanceCueMotion);
            TickConversation(position);
        }
        return true;
    }

    internal WalkingPosition Separate(WalkingPosition player)
        => Placement.RadiusX == 0 ? player :
            ContactGeometry.Separate(Position, player, Placement.RadiusY + 6, Placement.RadiusX + 6);

    internal void TickConversation(WalkingPosition position)
    {
        if (_conversation is null || Box?.IsOpen != false)
            return;
        if (_conversation.Text is not null)
        {
            _conversation.CloseText();
            if (_motion is not null)
                _completedCue = true;
        }
        _conversation.Tick(SceneSignal.None, position);
        if (_conversation.Text is { } id)
        {
            if (id != CurrentTextId)
                throw new InvalidDataException("The NPC script did not open its imported text.");
            Box.Open();
        }
        if (_conversation.Complete)
        {
            _conversation = null;
            _motion = null;
            MotionAge = null;
        }
    }

    private bool AdvanceCueMotion(byte path)
    {
        if (path != 0 || _motion is not { } movement)
            throw new InvalidDataException("Unknown conversation actor motion.");
        var age = (MotionAge ?? 0) + 1;
        if (age <= movement.Duration)
            Position = new((ushort)(Position.X + movement.StepX), (ushort)(Position.Y + movement.StepY));
        if (age < movement.Duration)
        {
            MotionAge = age;
            return false;
        }
        MotionAge = null;
        return true;
    }

    private static WalkingPosition InitialPosition(NpcTalkPlacement placement)
    {
        if (!placement.CueAlreadyMoved || placement.CueDialogue?.Motion is not { } movement)
            return placement.Position;
        return new((ushort)((placement.Position.X + movement.StepX * movement.Duration) & 0xff00),
            (ushort)((placement.Position.Y + movement.StepY * movement.Duration) & 0xff00));
    }

    private void PublishEffect(SceneEffect effect, byte value)
    {
        switch (effect)
        {
            case SceneEffect.SetPresentMapAdvice:
                MapAdvice = value;
                break;
            case SceneEffect.SetRoomFlag:
                PendingRoomFlags |= value;
                break;
            case SceneEffect.PublishCue:
                Cues |= value;
                break;
            default:
                throw new InvalidDataException("This NPC dialogue does not support the requested script effect.");
        }
    }
}
