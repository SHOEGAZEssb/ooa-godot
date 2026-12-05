namespace Oracle.Core;

/// <summary>A source NPC moving into position or consuming the player's trail.</summary>
public readonly record struct RoomFollowerFrame(string ArtworkKey, WalkingPosition Position, int Facing, int AnimationAge, bool Following, short Elevation = 0);

public sealed partial class LogicalRoomWalk
{
    private FollowerTrail? _followerTrail;
    private RoomFollowerFrame? _followerFrame;
    private int _approachTick;

    public RoomFollowerFrame? RoomFollower => _followerFrame;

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
        _followerFrame = new(artworkKey, FromTrail(pose), pose.Facing, 0, true);
    }

    /// <summary>Starts an imported companion in an explicitly staged room preview.</summary>
    public void SeedFollowerFixture(string artworkKey) => BeginFollower(artworkKey);

    private void TickFollower()
    {
        if (_followerTrail is not { } trail || _followerFrame is not { } old)
            return;
        trail.Observe(FollowerPose.At(Position, Facing));
        // The native queue consumes changed integer coordinates during the scroll,
        // rather than adding Link's fixed-point displacement to the follower.
        PublishFollowerPose(old, trail.Pose);
    }

    private void CrossScreenWithFollower(ScreenEdge direction)
    {
        if (_followerTrail is not { } trail || _followerFrame is not { } old)
            return;
        trail.CrossScreen(FollowerPose.At(Position, Facing), direction);
        // Rebase the path at the new edge without counting the wrap as a step.
        _followerFrame = old with { Position = FromTrail(trail.Pose) };
    }

    private static WalkingPosition FromTrail(FollowerPose pose)
        => new((ushort)(pose.X << 8), (ushort)(pose.Y << 8));

    private void PublishFollowerPose(RoomFollowerFrame previous, FollowerPose pose)
    {
        var now = FromTrail(pose);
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
