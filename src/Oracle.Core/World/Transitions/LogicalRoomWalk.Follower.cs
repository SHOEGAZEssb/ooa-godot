namespace Oracle.Core;

/// <summary>A source NPC moving into position or consuming the player's trail.</summary>
public readonly record struct RoomFollowerFrame(string ArtworkKey, WalkingPosition Position, int Facing, int AnimationAge, bool Following, short Elevation = 0);

public sealed partial class LogicalRoomWalk
{
    private FollowerTrail? _followerTrail;
    private RoomFollowerFrame? _followerFrame;
    private int _approachTick;

    public RoomFollowerFrame? RoomFollower => _followerFrame;
    /// <summary>The follower drifts by the same scroll displacement as Link before the trail is handed off.</summary>
    public RoomFollowerFrame? VisibleRoomFollower
    {
        get
        {
            if (_followerFrame is not { } follower || _transition is not { } crossing)
                return _followerFrame;
            var x = unchecked((ushort)(follower.Position.X + Position.X - crossing.Start.X));
            var y = unchecked((ushort)(follower.Position.Y + Position.Y - crossing.Start.Y));
            return follower with { Position = new(x, y) };
        }
    }

    private bool ApproachFollower(RoomArrivalCue scene, RoomFollowerCue cue)
    {
        if (_approachTick == 0)
        {
            _npcVisit.Detach(cue.X, cue.Y);
            _followerFrame = new(cue.ArtworkKey(scene.Room), new((ushort)(cue.X << 8), (ushort)(cue.Y << 8)),
                cue.Facing, 0, false);
        }
        var previous = _followerFrame!.Value;
        var position = new WalkingPosition(previous.Position.X, (ushort)(previous.Position.Y + cue.StepY));
        _followerFrame = previous with { Position = position, AnimationAge = previous.AnimationAge + 1 };
        return ++_approachTick >= cue.Duration;
    }

    internal void BeginFollower(string artworkKey)
    {
        var pose = FollowerPose.At(Position, Facing);
        _followerTrail = new(pose);
        _followerFrame = new(artworkKey, new((ushort)(pose.X << 8), (ushort)(pose.Y << 8)), pose.Facing, 0, true);
    }

    /// <summary>Starts an imported companion in an explicitly staged room preview.</summary>
    public void SeedFollowerFixture(string artworkKey) => BeginFollower(artworkKey);

    private void TickFollower()
    {
        if (_followerTrail is not { } trail || _followerFrame is not { } old || Scrolling is not null)
            return;
        trail.Observe(FollowerPose.At(Position, Facing));
        PublishFollowerPose(old, trail.Pose);
    }

    private void CrossScreenWithFollower(ScreenEdge direction)
    {
        if (_followerTrail is not { } trail || _followerFrame is not { } old)
            return;
        trail.CrossScreen(FollowerPose.At(Position, Facing), direction);
        PublishFollowerPose(old, trail.Pose);
    }

    private void PublishFollowerPose(RoomFollowerFrame previous, FollowerPose pose)
    {
        var now = new WalkingPosition((ushort)(pose.X << 8), (ushort)(pose.Y << 8));
        var age = previous.Facing == pose.Facing ? previous.AnimationAge : 0;
        if (previous.Position != now)
            age += 2;
        _followerFrame = previous with { Position = now, Facing = pose.Facing, AnimationAge = age };
    }

    private void ReleaseFollower()
    {
        _followerTrail = null;
        _followerFrame = null;
    }
}
