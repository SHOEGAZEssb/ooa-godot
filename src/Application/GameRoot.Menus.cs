
namespace Oracles;

public partial class GameRoot
{
    internal GameplaySession? _gameplaySession;
    internal GameplayMenus? _gameplayMenus => _gameplaySession?.Menus;
    internal GameplayPauseController _gameplayPause => _gameplayMenus!.Pause;
    internal OracleMenuLifecycle _menuLifecycle => _gameplayMenus!.Lifecycle;
    internal MapMenuController _mapMenu => _gameplayMenus!.Map;
    internal InventoryMenuController _inventoryMenu => _gameplayMenus!.Inventory;
    internal DebugFlagMenuController _debugFlagMenu => _gameplayMenus!.Flags;
    internal DebugCollisionController _debugCollision => _gameplayMenus!.Collision;
    public bool MapMenuOpen => _gameplayMenus?.Map.IsActive ?? false;
    public bool InventoryMenuOpen => _gameplayMenus?.Inventory.IsActive ?? false;
    public bool DebugFlagMenuOpen => _gameplayMenus?.Flags.IsActive ?? false;

    private void BindGameplayMenus(GameplayMenus menus, Action release, Action<OracleSaveData> restore)
    {
        _releaseActiveGameplay = release;
        _restoreCheckpointGameplay = restore;
        _gameplayPause.SetRoomOverlayEnabled(_presentationSettings.RoomOverlayEnabled);
        ApplyScreenShader();
        menus.Inventory.ConfigureOptions(
            () => new(menus.Collision.CollisionsDisabled, menus.Pause.RoomOverlayEnabled,
                _presentationSettings.HudBottom, _presentationSettings.Shader),
            (option, direction) =>
            {
                switch (option)
                {
                    case SaveOption.Noclip:
                        menus.Collision.SetEnabled(!menus.Collision.CollisionsDisabled);
                        return;
                    case SaveOption.RoomId:
                        _presentationSettings.RoomOverlayEnabled = !menus.Pause.RoomOverlayEnabled;
                        menus.Pause.SetRoomOverlayEnabled(_presentationSettings.RoomOverlayEnabled);
                        break;
                    case SaveOption.Hud:
                        _presentationSettings.HudBottom = !_presentationSettings.HudBottom;
                        break;
                    case SaveOption.Shader:
                        int count = Enum.GetValues<ScreenShader>().Length;
                        _presentationSettings.Shader = (ScreenShader)(((int)_presentationSettings.Shader + direction + count) % count);
                        ApplyScreenShader();
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(option));
                }
                if (_persistSaveData && _presentationSettings.Save() is var error && error != Error.Ok)
                    GD.PushWarning($"Could not save presentation preference: {error}.");
            });
    }

    private void ApplyScreenShader()
    {
        var filter = GetNodeOrNull<CanvasLayer>("ScreenFilter");
        if (_presentationSettings.Shader == ScreenShader.None)
        {
            filter?.Hide();
            return;
        }
        if (filter is null)
        {
            filter = GD.Load<PackedScene>("res://scenes/screen_filter.tscn").Instantiate<CanvasLayer>();
            AddChild(filter);
        }
        var material = (ShaderMaterial)filter.GetNode<ColorRect>("Panel").Material;
        material.SetShaderParameter("mode", (int)_presentationSettings.Shader);
        filter.Show();
    }
}
