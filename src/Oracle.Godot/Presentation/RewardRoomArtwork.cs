using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Renders the shared room reward and native textbox over the room and Link.</summary>
internal sealed class RewardRoomArtwork(byte[]? picture, NativeTextbox text)
{
    private readonly Texture2D? _rupee = picture is null ? null : Texture(picture, RupeeRewardCapture.PictureSize,
        RupeeRewardCapture.PictureSize, Image.Format.Rgba8);
    private readonly Texture2D?[] _pages = new Texture2D?[text.ImageCount];

    public RewardRoomArtwork(RupeeRewardCapture capture, NativeTextbox text) : this(capture.Picture, text) { }

    public void DrawReward(Node2D canvas, GroundRupeeReward reward, Rect2 viewport, Vector2 camera)
    {
        if (!reward.TreasureVisible || _rupee is null)
            return;
        var (x, y) = reward.Treasure;
        var place = new Vector2(x >> 8, y >> 8) - camera - Vector2.One * (RupeeRewardCapture.PictureSize / 2);
        var visible = new Rect2(place, _rupee.GetSize()).Intersection(viewport);
        if (visible.HasArea())
            canvas.DrawTextureRectRegion(_rupee, visible, new Rect2(visible.Position - place, visible.Size));
    }

    public void DrawText(Node2D canvas)
    {
        if (text.ImageIndex is not { } index)
            return;
        _pages[index] ??= Texture(text.RenderRgb(index).ToArray(),
            NativeTextbox.Width, NativeTextbox.Height, Image.Format.Rgb8);
        canvas.DrawTexture(_pages[index]!, new Vector2(text.Left, text.Top));
    }

    private static Texture2D Texture(byte[] bytes, int width, int height, Image.Format format)
    {
        using var image = Image.CreateFromData(width, height, false, format, bytes);
        return ImageTexture.CreateFromImage(image);
    }
}
