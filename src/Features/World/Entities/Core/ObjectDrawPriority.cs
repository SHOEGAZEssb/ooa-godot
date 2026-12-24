
namespace Oracles;

internal static class ObjectDrawPriority
{
    internal const int TerrainShadowZIndex = 7;
    // native visible & 3 buckets, ordered ahead of Link within each queue.
    internal const int FixedHighPriorityZIndex = 12; // objectSetVisible80
    internal const int InFrontOfLinkZIndex = 11; // objectSetVisible81
    internal const int BehindLinkZIndex = 9; // objectSetVisible82
    internal const int FixedLowPriorityZIndex = 8; // objectSetVisible83
    internal const int LinkPriorityYOffset = 0x0b;

    internal static int FromVisible(int visible) => (visible & 3) switch
    {
        0 => FixedHighPriorityZIndex,
        1 => InFrontOfLinkZIndex,
        2 => BehindLinkZIndex,
        _ => FixedLowPriorityZIndex
    };

    internal static int ToVisibleBucket(int zIndex) => zIndex switch
    {
        FixedHighPriorityZIndex => 0,
        InFrontOfLinkZIndex => 1,
        BehindLinkZIndex => 2,
        FixedLowPriorityZIndex => 3,
        _ => throw new ArgumentOutOfRangeException(nameof(zIndex), zIndex,
            "A native object priority must map to visible bucket $00-$03.")
    };

    // Link and the companion share bucket 1. Their scene order breaks the tie.
    internal static int FromCompanionVisible(int visible) =>
        (visible & 3) == 1 ? Player.NormalZIndex : FromVisible(visible);
    // bank0.s: objectSetPriorityRelativeToLink/@getPriority. These are byte
    // comparisons of yh/zh, not comparisons of subpixel or screen positions.
    internal static int RelativeToLink(float objectY, float linkY, int zHigh = 0)
    {
        if (((zHigh - 1) & 0xff) < 0x10)
            return FixedLowPriorityZIndex;
        int threshold = (Mathf.FloorToInt(linkY) + LinkPriorityYOffset) & 0xff;
        return (Mathf.FloorToInt(objectY) & 0xff) > threshold
            ? InFrontOfLinkZIndex : BehindLinkZIndex;
    }

    internal static int RelativeToLink(float objectY, Player link, int zHigh = 0) =>
        RelativeToLink(objectY, link.NativeObjectPriorityY, zHigh);

    // commonCode.s: companionSetPriorityRelativeToLink decrements the native bucket.
    internal static int CompanionRelativeToLink(float objectY, float linkY, int zHigh = 0) =>
        FromVisible(ToVisibleBucket(RelativeToLink(objectY, linkY, zHigh)) - 1);

    internal static int CompanionRelativeToLink(float objectY, Player link, int zHigh = 0) =>
        CompanionRelativeToLink(objectY, link.NativeObjectPriorityY, zHigh);
}
