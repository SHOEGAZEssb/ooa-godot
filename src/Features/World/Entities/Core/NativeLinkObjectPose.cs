namespace Oracles;

/// <summary>High-byte coordinates of w1Link (D0), distinct from the active mounted object (D1).</summary>
internal readonly record struct NativeLinkObjectPose(Vector2 PrecisePosition, int ZHigh)
{
    internal Vector2 Position => OracleObjectMath.ToPixelPosition(PrecisePosition);
    internal static NativeLinkObjectPose Capture(Player player) => new(
        player.PrecisePosition, unchecked((sbyte)player.ObjectZHigh));
    internal NativeLinkObjectPose Move(Vector2 movement) => this with { PrecisePosition = PrecisePosition + movement };

    // itemInitializeFromLinkPosition includes the Ages raised-floor offset.
    internal Vector2 WithItemOffset(Player player, Vector2 offset) => Position + offset + new Vector2(0,
        player.Inventory.RuntimeState.Game == OracleGame.Ages ? player.World.RaisedFloorOffset : 0);
}
