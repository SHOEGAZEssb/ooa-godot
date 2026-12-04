using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Scale the native game frame uniformly and letterbox unused window space.</summary>
internal static class HandheldDisplay
{
    internal static readonly Vector2I Size = new(StartupClip.Width, StartupClip.Height);
    internal static readonly Rect2 Bounds = new(Vector2.Zero, Size);

    internal static void Fit(Window window)
    {
        window.ContentScaleAspect = Window.ContentScaleAspectEnum.Keep;
        window.ContentScaleSize = Size;
    }
}
