namespace Oracle.Core;

/// <summary>A source NPC moving into position or consuming the player's trail.</summary>
public readonly record struct RoomFollowerFrame(string ArtworkKey, WalkingPosition Position, int Facing, int AnimationAge, bool Following, short Elevation = 0)
{
    /// <summary>Whether the native follower priority puts it behind ordinary Link.</summary>
    public bool IsBehindLink(WalkingPosition link)
    {
        var height = unchecked((byte)(Elevation >> 8));
        // The native actor comparison adds eleven to Link's Y in one byte,
        // so the comparison still uses wrapped coordinates during scrolling.
        var linkLimit = unchecked((byte)((link.Y >> 8) + 11));
        return height is >= 1 and <= 16 || (Position.Y >> 8) <= linkLimit;
    }
}

/// <summary>Owns the follower's trail and pose across free movement and scripted scenes.</summary>
internal sealed class RoomFollowerSession
{
    private FollowerTrail? _trail;

    internal RoomFollowerFrame? Current { get; private set; }

    internal void AdmitStaged(string artworkKey, WalkingPosition position, int facing)
    {
        _trail = null;
        Current = new(artworkKey, position, facing, 0, false);
    }

    internal bool TrySuspendForScene(int facing)
    {
        if (Current is not { Following: true } actor)
            return false;
        _trail = null;
        Current = actor with { Following = false, Facing = facing, AnimationAge = 0 };
        return true;
    }

    internal void PoseStaged(WalkingPosition position, int facing, int age, short? elevation = null)
    {
        var actor = Staged;
        Current = actor with { Position = position, Facing = facing, AnimationAge = age, Elevation = elevation ?? actor.Elevation };
    }

    internal void ResumeFollowing(FollowerPose leader) => BeginFollowing(Staged.ArtworkKey, leader);

    internal void BeginFollowing(string artworkKey, FollowerPose leader)
    {
        _trail = new(leader);
        var previous = Current is { } actor && actor.ArtworkKey == artworkKey ? actor.Position : default;
        Current = new(artworkKey, FromTrail(leader, previous), leader.Facing, 0, true);
    }

    internal void Observe(FollowerPose leader)
    {
        if (_trail is not { } trail || Current is not { } actor)
            return;
        // The native queue consumes changed integer coordinates during the scroll.
        trail.Observe(leader);
        var pose = trail.Pose;
        var position = FromTrail(pose, actor.Position);
        var age = actor.Facing == pose.Facing ? actor.AnimationAge : 0;
        if (actor.Position != position)
            age += 2;
        Current = actor with { Position = position, Facing = pose.Facing, AnimationAge = age };
    }

    internal void CrossScreen(FollowerPose leader, ScreenEdge direction)
    {
        if (_trail is not { } trail || Current is not { } actor)
            return;
        trail.CrossScreen(leader, direction);
        // Rebase at the new edge without counting the wrap as a step.
        Current = actor with { Position = FromTrail(trail.Pose, actor.Position) };
    }

    internal void Release()
    {
        _trail = null;
        Current = null;
    }

    private RoomFollowerFrame Staged => Current is { Following: false } actor
        ? actor : throw new InvalidOperationException("The scripted scene does not own the follower.");

    // The native path writes only the integer bytes of the follower's position.
    private static WalkingPosition FromTrail(FollowerPose pose, WalkingPosition previous)
        => new((ushort)((pose.X << 8) | (previous.X & 0xff)), (ushort)((pose.Y << 8) | (previous.Y & 0xff)));
}
