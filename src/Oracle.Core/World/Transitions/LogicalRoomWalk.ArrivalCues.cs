namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private Dictionary<LayoutAddress, RoomArrivalCue>? _arrivalCues;
    private Func<ushort, NativeTextbox?>? _arrivalTextFactory;
    private SceneScript? _arrivalScene;
    private NativeTextbox? _pendingArrivalText;

    public NativeTextbox? ArrivalText { get; private set; }

    /// <summary>Elapsed room updates since the staged cast received its entry script cue.</summary>
    public int? ArrivalCastCueAge(byte cue) => _npcVisit.CastCueAge(cue);

    /// <summary>Bind the shared scene runner to imported room-entry cues.</summary>
    public void EnableArrivalCues(IEnumerable<RoomArrivalCue> cues, Func<ushort, NativeTextbox?> text)
    {
        _arrivalCues = cues.ToDictionary(cue => cue.Room);
        _arrivalTextFactory = text;
    }

    private bool TickArrivalCue(byte pressed, int frame)
    {
        if (_arrivalScene is null)
        {
            if (ControlsLocked || !Room.Outdoors || Vitality.Health == 0 ||
                _arrivalCues?.GetValueOrDefault(Room.Address) is not { Text: > 0 } cue ||
                (RoomFlags & cue.DoneFlag) != 0 || _arrivalTextFactory?.Invoke(cue.Text) is not { } box)
                return false;
            _pendingArrivalText = box;
            _approachTick = 0;
            var room = Room.Address;
            var path = new ScriptedAxisWalk([new(true, cue.TargetX), new(false, cue.TargetY)]);
            Facing = 0;
            _arrivalScene = new(cue.Program(), (effect, value) =>
            {
                if (effect == SceneEffect.SetRoomFlag)
                    _progress.Merge(room, value);
                else if (effect == SceneEffect.BeginFollowing && cue.Follower is { } actor)
                    BeginFollower(actor.ArtworkKey(cue.Room));
                else
                    throw new InvalidDataException("Unsupported entry-scene effect.");
            }, motion =>
            {
                if (motion == 1 && cue.Follower is { } actor)
                    return ApproachFollower(cue, actor);
                var facing = (byte)Facing;
                Position = path.Tick(Position, ref facing, out var angle);
                (Facing, PoseAngle) = (facing, angle);
                if (cue.CastCue != 0 && _npcVisit.CastCueAge(cue.CastCue) is null &&
                    Position.X >> 8 == cue.TargetX && Position.Y >> 8 == cue.TargetY)
                    _npcVisit.PublishCastCue(cue.CastCue, cue.CastSounds, Audio);
                return path.Complete;
            });
        }

        ControlsLocked = true;
        PoseAngle = 0xff;
        if (ArrivalText is { } active)
        {
            active.Tick((pressed & 3) != 0, (pressed & 0xf0) != 0, frame);
            if (!active.IsOpen)
            {
                ArrivalText = null;
                _arrivalScene.CloseText();
            }
            return true;
        }
        _arrivalScene.Tick(SceneSignal.None, Position, roomFlags: RoomFlags);
        if (_arrivalScene.Text is not null && _pendingArrivalText is { } textToShow)
        {
            _pendingArrivalText = null;
            ArrivalText = textToShow;
            textToShow.Open();
        }
        if (_arrivalScene.Complete)
            _arrivalScene = null;
        return true;
    }
}
