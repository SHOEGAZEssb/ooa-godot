namespace Oracle.Core;

/// <summary>Tracks the shared background graphics clock independently of individual room layouts.</summary>
public sealed class RoomTileAnimationClock
{
    private int _age;

    public RoomTileAnimation? Animation { get; private set; }
    public RoomTileAnimation.Frame? Current => Animation?.At(_age);

    /// <summary>Reset when the native loader changes groups, or seed from the real prologue handoff.</summary>
    public void Start(RoomTileAnimation? animation, bool fromOpening = false)
        => (Animation, _age) = (animation, fromOpening ? animation?.OpeningPhase ?? 0 : 0);

    /// <summary>Same-group scrolls preserve and freeze the running phase.</summary>
    public void Tick(RoomTileAnimation? animation, bool scrolling)
    {
        if (Animation != animation)
            Start(animation);
        else if (!scrolling && animation is not null)
            _age = animation.Next(_age);
    }
}
