using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private FlipperArtwork? _flipperArtwork;
    private Texture2D[] _swimPoses = [];

    internal void EnableImportedFlippers(FlipperMotion motion, FlipperArtwork? artwork)
    {
        _walk.EnableFlipperMotion(motion);
        if (artwork is null)
            return;
        _flipperArtwork = artwork;
        _swimPoses = Enumerable.Range(0, artwork.PoseCount)
            .Select(frame => Texture(artwork.Pose(frame), FlipperArtwork.Size)).ToArray();
    }

    internal void EquipFixtureFlippers() => _walk.GrantFlippers();

    private Texture2D? SwimPose()
        => _walk.Swimming != FlipperStage.Dry && _walk.Facing == 1 && _flipperArtwork is { } artwork
            ? _swimPoses[artwork.AtUpdate(_walk.SwimmingVisualFrame)] : null;
}
