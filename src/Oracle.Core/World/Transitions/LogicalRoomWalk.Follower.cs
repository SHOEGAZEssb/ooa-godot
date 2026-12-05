namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private readonly RoomFollowerSession _follower = new();
    private int _approachTick;
    private RoomFollowerFrame? _publishedScrollFollower;

    public RoomFollowerFrame? RoomFollower => _follower.Current;
    /// <summary>The follower in the same published frame as the scroll viewport.</summary>
    public RoomFollowerFrame? DisplayRoomFollower => HasPublishedScrollFrame ? _publishedScrollFollower : RoomFollower;

    private FollowerPose LeaderPose => FollowerPose.At(Position, Facing);

    private bool ApproachFollower(RoomArrivalCue scene, RoomFollowerCue cue)
    {
        if (_approachTick == 0)
        {
            _npcVisit.Detach(cue.X, cue.Y);
            _follower.AdmitStaged(cue.ArtworkKey(scene.Room), new((ushort)(cue.X << 8), (ushort)(cue.Y << 8)), cue.Facing);
        }
        var previous = _follower.Current!.Value;
        var position = new WalkingPosition(previous.Position.X, (ushort)(previous.Position.Y + cue.StepY));
        _follower.PoseStaged(position, previous.Facing, previous.AnimationAge + 1);
        return ++_approachTick >= cue.Duration;
    }

    /// <summary>Bind the imported animation clock for this follower rig.</summary>
    public void EnableFollowerCadence(string key, FollowerAnimationCadence cadence) => _follower.BindCadence(key, cadence);

    internal void BeginFollower(string artworkKey) => _follower.BeginFollowing(artworkKey, LeaderPose);

    /// <summary>Starts an imported companion in an explicitly staged room preview.</summary>
    public void SeedFollowerFixture(string artworkKey) => BeginFollower(artworkKey);

    private void TickFollower()
    {
        if (HasPublishedScrollFrame)
            _publishedScrollFollower = _follower.Current;
        _follower.Observe(LeaderPose, _transition?.Timing?.AdvancesFollowerPose(_scrollTick) ?? true);
    }

    private void CrossScreenWithFollower(ScreenEdge direction) => _follower.CrossScreen(LeaderPose, direction);

    private void ReleaseFollower() => _follower.Release();
}
