namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private Dictionary<LayoutAddress, RoomApproachCue[]>? _approachCues;
    private Func<ushort, NativeTextbox?>? _approachTextFactory;
    private SceneScript? _approachScript;
    private DPad _approachWalkDirection;
    private int _approachWalkUpdates;

    public NativeTextbox? ApproachText { get; private set; }

    /// <summary>Bind imported scripted edge triggers without replacing the normal room-scroll engine.</summary>
    public void EnableApproachCues(IEnumerable<RoomApproachCue> cues, Func<ushort, NativeTextbox?> textFactory)
    {
        _approachCues = cues.GroupBy(cue => cue.Room).ToDictionary(group => group.Key, group => group.ToArray());
        _approachTextFactory = textFactory;
    }

    private bool TickApproachCue(ref DPad buttons, byte pressed, int frame)
    {
        if (_approachScript is null && _approachWalkUpdates == 0 && !ControlsLocked && Room.Outdoors &&
            Vitality.Health > 0 && Vitality.Knockback == 0 && (Restrictions & LinkRestrictions.Movement) == 0 &&
            _approachCues?.GetValueOrDefault(Room.Address) is { } candidates)
        {
            foreach (var cue in candidates)
            {
                if ((RoomFlags & cue.DoneFlag) != 0 || !cue.IsApproached(Position, buttons) ||
                    _approachTextFactory?.Invoke(cue.Text) is not { } text)
                    continue;
                var address = Room.Address;
                _approachWalkDirection = cue.Direction;
                _approachScript = new(cue.Program(), (effect, value) =>
                {
                    if (effect == SceneEffect.SetRoomFlag)
                        _progress.Merge(address, value);
                    else if (effect == SceneEffect.PublishCue)
                        _approachWalkUpdates = value;
                    else
                        throw new InvalidDataException("Unsupported edge-approach effect.");
                });
                _approachScript.Tick(SceneSignal.None, Position, roomFlags: RoomFlags);
                ApproachText = text;
                text.Open();
                ControlsLocked = true;
                PoseAngle = 0xff;
                return true;
            }
        }

        if (_approachScript is { } script)
        {
            if (ApproachText is { } text)
            {
                text.Tick((pressed & 3) != 0, (pressed & 0xf0) != 0, frame);
                if (!text.IsOpen)
                {
                    ApproachText = null;
                    script.CloseText();
                }
            }
            else
                script.Tick(SceneSignal.None, Position, roomFlags: RoomFlags);

            if (!script.Complete)
            {
                ControlsLocked = true;
                PoseAngle = 0xff;
                return true;
            }
            _approachScript = null;
        }

        if (_approachWalkUpdates > 0)
        {
            _approachWalkUpdates--;
            buttons = _approachWalkDirection;
            PoseAngle = AngleFor(buttons);
        }
        return false;
    }
}
