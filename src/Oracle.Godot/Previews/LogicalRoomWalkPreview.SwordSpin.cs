using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private SwordSpinArtwork? _spinArtwork;
    private Texture2D[] _spinPoses = [];

    internal void EnableSwordSpin(SwordSpinArtwork artwork)
    {
        _walk.EnableSwordSpin(artwork);
        _spinArtwork = artwork;
        _spinPoses = Enumerable.Range(0, artwork.Frames)
            .Select(index => Texture(artwork.Pose(index), SwordSpinArtwork.Size)).ToArray();
    }

    private Texture2D? SwordSpinPose() => _spinArtwork is { } art &&
        (_walk.Sword.HoldingSword || _walk.Sword.SpinningTick >= 0)
        ? _spinPoses[art.PoseIndex(_walk.Facing, _walk.Sword)] : null;
}
