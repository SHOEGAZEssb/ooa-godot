using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private const byte OpeningStoryComplete = 0x0a;
    private ImageTexture? _startupHud;
    private StatusBarArt? _statusBar;
    private StatusBarState? _drawnHud;
    private readonly byte[] _hudNative = new byte[StartupClip.Width * ProloguePresentation.HudHeight * 2];
    private readonly byte[] _hudRgb = new byte[StartupClip.Width * ProloguePresentation.HudHeight * 3];

    internal Season? SceneSeason => _walk.SceneSeason;

    // Original Start/Select menus unlock after the in-world opening scene,
    // not when the file's cinematic first gives the player movement.
    private bool OpeningMenusAvailable => _statusBar is null || _walk.HasStoryFlag(OpeningStoryComplete);

    internal void UseStartupPresentation(StatusBarArt art, bool fromOpening)
    {
        _statusBar = art;
        _tileAnimation.Start(_admit(_walk.Room.Address)?.TileAnimation, fromOpening);
    }

    private Vector2 MenuScreenOffset => _statusBar is null ? Vector2.Zero : new(0, -ProloguePresentation.HudHeight);

    private bool DrawStartupPresentation(Vector2? position = null, StatusBarArt? overrideArt = null)
    {
        var art = overrideArt ?? _statusBar;
        if (art is null)
            return false;
        var inventory = _walk.Inventory;
        var seedB = Seed(inventory.B);
        var seedA = Seed(inventory.A);
        var state = new StatusBarState(_walk.HudHealth, _walk.Vitality.MaxHealth, _walk.HudRupees,
            inventory.B, inventory.Level(inventory.B), inventory.A, inventory.Level(inventory.A),
            (byte)seedB, Stock(inventory.B, seedB), (byte)seedA, Stock(inventory.A, seedA));
        if (_drawnHud != state)
        {
            art.Draw(_hudNative, state);
            StartupClip.DecodeRgb565(_hudNative, _hudRgb);
            using var image = Image.CreateFromData(StartupClip.Width, ProloguePresentation.HudHeight, false,
                Image.Format.Rgb8, _hudRgb);
            if (_startupHud is null)
                _startupHud = ImageTexture.CreateFromImage(image);
            else
                _startupHud.Update(image);
            _drawnHud = state;
        }
        DrawTexture(_startupHud!, position ?? MenuScreenOffset);
        return true;

        SatchelSeed Seed(InventoryItem item) => item == InventoryItem.SeedSatchel ? _walk.SelectedSatchelSeed : SatchelSeed.Ember;
        int Stock(InventoryItem item, SatchelSeed seed) => item switch
        {
            InventoryItem.Bomb => _walk.BombStock,
            InventoryItem.SeedSatchel or InventoryItem.SeedShooter or InventoryItem.Slingshot => seed switch
            {
                SatchelSeed.Pegasus => _walk.PegasusSeeds,
                SatchelSeed.Gale => _walk.GaleSeeds,
                SatchelSeed.Mystery => _walk.MysterySeeds,
                _ => _walk.EmberSeeds,
            },
            _ => 0,
        };
    }
}
