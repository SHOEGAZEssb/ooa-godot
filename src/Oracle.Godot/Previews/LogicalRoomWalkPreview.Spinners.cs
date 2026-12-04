using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D[][] _spinnerPoses = [];

    internal void EnableImportedSpinners(RoomObjectCatalog objects, DungeonSpinnerRules rules, DungeonSpinnerArtwork art, byte mode)
    {
        _spinnerPoses = new Texture2D[2][];
        for (var color = 0; color < _spinnerPoses.Length; color++)
        {
            _spinnerPoses[color] = new Texture2D[DungeonSpinnerArtwork.PoseCount];
            for (var frame = 0; frame < DungeonSpinnerArtwork.PoseCount; frame++)
            {
                using var image = Image.CreateFromData(DungeonSpinnerArtwork.Size, DungeonSpinnerArtwork.Size,
                    false, Image.Format.Rgba8, art.Pose(color != 0, frame));
                _spinnerPoses[color][frame] = ImageTexture.CreateFromImage(image);
            }
        }
        _walk.EnableDungeonSpinners(rules, address => objects.SpinnersIn(address, mode));
    }
}
