using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private const byte OpeningStoryComplete = 0x0a;
    private ImageTexture? _startupHud;

    internal Season? SceneSeason => _walk.SceneSeason;

    // Original Start/Select menus unlock after the in-world opening scene,
    // not when the file's cinematic first gives the player movement.
    private bool OpeningMenusAvailable => _startupHud is null || _walk.HasStoryFlag(OpeningStoryComplete);

    internal void UseStartupPresentation(ReadOnlySpan<byte> nativeHud)
    {
        var rgb = new byte[StartupClip.Width * ProloguePresentation.HudHeight * 3];
        StartupClip.DecodeRgb565(nativeHud, rgb);
        using var buffer = Image.CreateFromData(StartupClip.Width, ProloguePresentation.HudHeight, false, Image.Format.Rgb8, rgb);
        _startupHud = ImageTexture.CreateFromImage(buffer);
    }

    private bool DrawStartupPresentation()
    {
        if (_startupHud is null)
            return false;
        // The imported strip represents the new game's unequipped three-heart state.
        // Never display that state once health, wallet, or equipped items differ.
        if (_walk.Vitality.Health == 12 && _walk.Vitality.MaxHealth == 12 && _walk.Rupees == 0 &&
            _walk.Inventory.A == InventoryItem.None && _walk.Inventory.B == InventoryItem.None)
        {
            DrawTexture(_startupHud, new Vector2(0, -ProloguePresentation.HudHeight));
            return true;
        }
        return false;
    }
}
