
namespace Oracles;

/// <summary>Port presentation preferences, independent of the original save image.</summary>
internal sealed class PresentationSettings
{
    private const string DefaultPath = "user://presentation.cfg";
    internal bool HudBottom { get; set; }
    internal bool RoomOverlayEnabled { get; set; }
    internal ScreenShader Shader { get; set; }

    internal void Load(string path = DefaultPath)
    {
        using var config = new ConfigFile();
        bool loaded = config.Load(path) == Error.Ok;
        HudBottom = loaded &&
            config.GetValue("display", "hud_bottom", false).AsBool();
        RoomOverlayEnabled = loaded &&
            config.GetValue("display", "room_overlay_enabled", false).AsBool();
        string shader = loaded ? config.GetValue("display", "shader", nameof(ScreenShader.None)).AsString()
            : nameof(ScreenShader.None);
        if (!Enum.TryParse(shader, out ScreenShader mode) || !Enum.IsDefined(mode))
        {
            GD.PushWarning($"Unknown display shader '{shader}'. Using None.");
            mode = ScreenShader.None;
        }
        Shader = mode;
    }

    internal Error Save(string path = DefaultPath)
    {
        using var config = new ConfigFile();
        config.SetValue("display", "hud_bottom", HudBottom);
        config.SetValue("display", "room_overlay_enabled", RoomOverlayEnabled);
        config.SetValue("display", "shader", Shader.ToString());
        return config.Save(path);
    }
}
