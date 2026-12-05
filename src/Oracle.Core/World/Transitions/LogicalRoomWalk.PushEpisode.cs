namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private RoomPushEpisode? _pushEpisode;
    private ActorMotion? _pushActorMotion;
    private ScriptedPushBody? _pushBody;
    private SceneScript? _pushScript;
    private IReadOnlyDictionary<ushort, NativeTextbox>? _pushLines;
    private bool _pushControlLock;
    private bool _pushEpisodeFinished;
    private bool _pushExitWarning;
    private NpcDialogue? _pushIdleNpc;
    private int _pushPlayerAge;
    private int _pushMotion = -1;
    private int _pushMotionAge;
    private ScriptedHop? _pushHop;
    private ScriptedAxisWalk? _pushPlayerPath;
    private LayoutAddress _pushRoom;

    public ScriptedPushBody? ScenePushBody => _pushBody;
    public PushPlayerPose? ScenePushPlayerPose => _pushControlLock && _pushPlayerAge > 0 &&
        _pushBody is { Direction: { } direction } body && _pushEpisode?.PlayerAnimation is { } animation
        ? animation.At(direction, _pushPlayerAge, body.Recipe.SlideUpdates) : null;

    public NativeTextbox? PushSceneText { get; private set; }
    public ushort? PushSceneTextId => _pushExitWarning ? _pushEpisode?.ExitGuard?.Text : _pushScript?.Text;

    public void EnablePushEpisode(RoomPushEpisode episode, IReadOnlyDictionary<ushort, NativeTextbox> lines, ActorMotion? actorMotion = null)
    {
        if (episode.TextIds.Any(line => !lines.ContainsKey(line)))
            throw new InvalidDataException("A push encounter is missing dialogue.");
        if (episode.Motions.Any(motion => motion.Kind == PushSceneMotionKind.NativeApproach) && actorMotion is null)
            throw new InvalidDataException("A push encounter is missing native actor motion.");
        (_pushEpisode, _pushLines, _pushActorMotion) = (episode, lines, actorMotion);
    }

    private bool TickPushEpisode(byte pressed, int frame)
    {
        if (_pushEpisode is not { } episode || Room.Address != episode.Room)
        {
            if (_pushBody is not null)
            {
                _pushBody = null;
                _pushScript = null;
                _pushEpisodeFinished = false;
                _pushExitWarning = false;
                _pushIdleNpc = null;
                PushSceneText = null;
            }
            return false;
        }
        if (_pushBody is null)
        {
            if ((RoomFlags & (episode.LeftFlag | episode.RightFlag)) != 0)
                return false;
            _pushBody = new(episode.Body);
            _pushRoom = Room.Address;
        }
        if (_pushEpisodeFinished)
            return false;

        if (_pushScript is null)
        {
            if (ControlsLocked || _followerFrame is not { Following: true } actor || !episode.Approach.Contains(Position))
                return false;
            _followerTrail = null;
            _followerFrame = actor with { Following = false, Facing = FacingToward(actor.Position, _pushBody.Position), AnimationAge = 0 };
            Facing = FacingToward(Position, _pushBody.Position);
            _pushControlLock = true;
            _pushMotion = -1;
            _pushScript = new(episode.Program, applyEffect: (effect, _) =>
                {
                    if (effect != SceneEffect.BeginFollowing || _followerFrame is not { } follower)
                        throw new InvalidDataException("Unsupported push scene actor handoff.");
                    BeginFollower(follower.ArtworkKey);
                }, advanceMotion: id => AdvancePushMotion(episode, id),
                applyRoomEffect: (effect, value) =>
                {
                    if (effect == RoomSceneEffect.SetControlLock)
                    {
                        _pushControlLock = value != 0;
                        if (!_pushControlLock && _pushBody.Phase == PushBodyPhase.Still)
                            AdmitIdlePushActor(episode);
                    }
                    else if (effect == RoomSceneEffect.FacePlayer)
                        Facing = value;
                    else if (effect == RoomSceneEffect.FaceActor && _followerFrame is { } staged)
                        _followerFrame = staged with { Facing = value, AnimationAge = 0 };
                    else if (effect == RoomSceneEffect.PlaySound)
                        Audio.Submit((byte)value);
                    else
                        throw new InvalidDataException("Unsupported push scene effect.");
                });
        }

        if (_pushBody.Direction is not null)
            _pushPlayerAge++;

        if (PushSceneText is { } dialogue)
        {
            dialogue.Tick((pressed & 3) != 0, (pressed & 0xf0) != 0, frame);
            if (!dialogue.IsOpen)
            {
                PushSceneText = null;
                if (_pushExitWarning)
                    _pushExitWarning = false;
                else
                    _pushScript.CloseText();
            }
            ControlsLocked = true;
            PoseAngle = 0xff;
            return true;
        }

        if (_pushControlLock)
            PoseAngle = 0xff;
        var signals = _pushBody.Phase == PushBodyPhase.Sliding ? SceneSignal.PushStarted : SceneSignal.None;
        if (_pushBody.Direction == ScreenEdge.Left)
            signals |= SceneSignal.PushLeft;
        _pushScript.Tick(signals, Position);
        if (_pushScript.Text is { } text)
        {
            PushSceneText = _pushLines![text];
            PushSceneText.Open();
        }
        if (_pushScript.Complete)
            _pushEpisodeFinished = true;
        ControlsLocked |= _pushControlLock;
        return _pushControlLock;
    }

    private void AdmitIdlePushActor(RoomPushEpisode episode)
    {
        if (_pushIdleNpc is not null || episode.IdleTalk is not { } talk ||
            _followerFrame is not { Following: false } actor)
            return;

        // The scene continues to render the actor; the visit owns talk admission and contact.
        var placement = new NpcTalkPlacement(episode.Room.Group, episode.Room.Index, (byte)(actor.Position.Y >> 8),
            (byte)(actor.Position.X >> 8), talk.RadiusY, talk.RadiusX, talk.Text);
        _pushIdleNpc = new(placement, _pushLines![talk.Text]);
        _npcVisit.Attach(_pushIdleNpc);
    }

    private static int FacingToward(WalkingPosition source, WalkingPosition target)
    {
        var dx = target.X - source.X;
        var dy = target.Y - source.Y;
        return Math.Abs(dx) >= Math.Abs(dy) ? dx < 0 ? 3 : 1 : dy < 0 ? 0 : 2;
    }

    private bool AdvancePushMotion(RoomPushEpisode episode, byte index)
    {
        if (index >= episode.Motions.Count)
            throw new InvalidDataException("Unknown push scene motion.");
        var motion = episode.Motions[index];
        if (_pushMotion != index)
        {
            _pushMotion = index;
            _pushMotionAge = 0;
            _pushHop = null;
            _pushPlayerPath = null;
        }
        var actor = _followerFrame ?? throw new InvalidOperationException("The scripted actor has not arrived.");
        switch (motion.Kind)
        {
            case PushSceneMotionKind.AnimateActor:
                _followerFrame = actor with { AnimationAge = actor.AnimationAge + 1 };
                return ++_pushMotionAge >= motion.X;
            case PushSceneMotionKind.Hop:
            case PushSceneMotionKind.HopHoldingPose:
                _pushHop ??= new(motion.Speed, motion.Y);
                _pushHop.Tick();
                _followerFrame = actor with
                {
                    Elevation = _pushHop.Z,
                    AnimationAge = actor.AnimationAge + (motion.Kind == PushSceneMotionKind.Hop ? 1 : 0),
                };
                return _pushHop.Landed;
            case PushSceneMotionKind.Approach:
                var target = new WalkingPosition((ushort)(motion.X << 8), (ushort)(motion.Y << 8));
                int dx = target.X - actor.Position.X, dy = target.Y - actor.Position.Y;
                var distance = Math.Sqrt((long)dx * dx + (long)dy * dy);
                if (distance <= motion.Speed)
                {
                    _followerFrame = actor with { Position = target, Facing = 0, AnimationAge = 0 };
                    return true;
                }
                var facing = FacingToward(actor.Position, target);
                _followerFrame = actor with
                {
                    Position = new((ushort)(actor.Position.X + (int)(dx * motion.Speed / distance)),
                        (ushort)(actor.Position.Y + (int)(dy * motion.Speed / distance))),
                    Facing = facing,
                    AnimationAge = facing == actor.Facing ? actor.AnimationAge + 3 : 0,
                };
                return false;
            case PushSceneMotionKind.NativeApproach:
                var (moved, arrived) = _pushActorMotion!.Approach(actor.Position,
                    new((ushort)(motion.X << 8), (ushort)(motion.Y << 8)), (byte)motion.Speed, motion.ArrivalRadius);
                _followerFrame = actor with
                {
                    Position = moved,
                    Facing = arrived ? 0 : actor.Facing,
                    AnimationAge = arrived ? 0 : actor.AnimationAge + 3,
                };
                return arrived;
            case PushSceneMotionKind.PlayerWaypoint:
                _pushPlayerPath ??= new((Position.Y >> 8) <= motion.Y
                    ? [new(false, motion.Y), new(true, motion.X)]
                    : [new(true, motion.X), new(false, motion.Y)]);
                var linkFacing = (byte)Facing;
                Position = _pushPlayerPath.Tick(Position, ref linkFacing, out var angle);
                (Facing, PoseAngle) = (linkFacing, angle);
                if (_pushPlayerPath.Complete)
                    Facing = 0;
                return _pushPlayerPath.Complete;
            case PushSceneMotionKind.WalkActor:
                _followerFrame = actor with
                {
                    Position = actor.Position with { X = (ushort)(actor.Position.X + motion.Speed) },
                    Facing = motion.ActorFacing(actor.Facing, motion.Speed < 0 ? 3 : 1),
                    AnimationAge = actor.AnimationAge + 1,
                };
                return ++_pushMotionAge >= motion.X;
            case PushSceneMotionKind.WalkActorVertical:
                _followerFrame = actor with
                {
                    Position = actor.Position with { Y = (ushort)(actor.Position.Y + motion.Speed) },
                    Facing = motion.ActorFacing(actor.Facing, motion.Speed < 0 ? 0 : 2),
                    AnimationAge = actor.AnimationAge + 1,
                };
                return ++_pushMotionAge >= motion.X;
            case PushSceneMotionKind.Slide:
                var body = _pushBody!;
                Position = body.AdvanceWithPusher(Position);
                if (body.Direction == ScreenEdge.Left && _pushMotionAge++ >= motion.X)
                    _followerFrame = actor with
                    {
                        Position = actor.Position with { Y = (ushort)(actor.Position.Y + motion.Speed) },
                        Facing = motion.ActorFacing(actor.Facing, 2),
                        AnimationAge = actor.AnimationAge + 1,
                    };
                if (body.Phase != PushBodyPhase.Settled)
                    return false;
                var tile = ((body.Position.Y >> 12) << 4) | (body.Position.X >> 12);
                _tiles.Replace(tile, 0, 15);
                _progress.Merge(_pushRoom, body.Direction == ScreenEdge.Left ? episode.LeftFlag : episode.RightFlag);
                Audio.Submit(episode.SettleControl);
                Audio.Submit(episode.SettleSound);
                return true;
            default:
                throw new InvalidDataException("Unknown push scene motion.");
        }
    }

    private bool TryWarnAtPushExit(DPad buttons)
    {
        if (_pushScript is null || _pushEpisodeFinished || _pushControlLock ||
            _pushBody?.Phase != PushBodyPhase.Still || _pushEpisode?.ExitGuard is not { } guard ||
            guard.Constrain(Position, buttons) is not { } constrained)
            return false;

        Position = constrained;
        PoseAngle = 0xff;
        ControlsLocked = true;
        _pushExitWarning = true;
        PushSceneText = _pushLines![guard.Text];
        PushSceneText.Open();
        return true;
    }

    private WalkingPosition TickPushBody(WalkingPosition candidate, DPad buttons, ItemButtons items)
    {
        if (_pushBody is not { } body || _pushEpisode is not { } episode)
            return candidate;
        var safe = body.Separate(candidate);
        if (body.TryPress(safe, buttons, Facing, items != ItemButtons.None,
                allowed: _pushScript is not null && !_pushControlLock && !_pushEpisodeFinished))
        {
            if (_pushIdleNpc is { } idle)
            {
                _npcVisit.Detach(idle);
                _pushIdleNpc = null;
            }
            _pushPlayerAge = 0;
            Audio.Submit(episode.SlideSound);
        }
        return safe;
    }
}
