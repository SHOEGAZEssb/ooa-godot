using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D[] _switchPoses = [];

    internal void EnableImportedBreakableSwitches(RoomObjectCatalog objects, BreakableSwitchScripts scripts,
        BreakableSwitchArtwork art, byte mode, Func<ushort, NativeTextbox?> text)
    {
        _switchPoses = new[] { false, true }.Select(broken =>
        {
            using var image = Image.CreateFromData(BreakableSwitchArtwork.Size, BreakableSwitchArtwork.Size, false,
                Image.Format.Rgba8, art.Pose(broken));
            return (Texture2D)ImageTexture.CreateFromImage(image);
        }).ToArray();
        _walk.EnableBreakableSwitches(new(scripts, objects, mode), art, _roomRandom, text);
    }
}
