using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private FeatherArtwork? _featherArtwork;
    private Texture2D[] _featherPoses = [];

    internal void EnableImportedFeather(FeatherMotion motion, FeatherArtwork? artwork)
    {
        _walk.EnableFeatherMotion(motion);
        if (artwork is null)
            return;
        _featherArtwork = artwork;
        _featherPoses = Enumerable.Range(0, artwork.PoseCount)
            .Select(index => Texture(artwork.Pose(index), FeatherArtwork.Size)).ToArray();
    }

    internal void EquipFixtureFeather() => _walk.Inventory.Grant(InventoryItem.Feather, 1);

    private Texture2D? FeatherPose()
        => _walk.FeatherFrame is int frame && _walk.Facing == 1 && _featherArtwork is { } artwork
            ? _featherPoses[artwork.AtUpdate(frame)] : null;
}
