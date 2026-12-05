using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D? _picture;
    private ColorRect? _sceneWhiteFade;
    private (StageBackdrop Artwork, ushort Palette, ushort Plane)? _stageTextureCue;
    private ImageTexture? _stageBackdropTexture;
    private byte[]? _stageBackdropPixels;
    private (SceneLightningArtwork Artwork, Texture2D[] Poses)? _lightning;
    private readonly Dictionary<StageActor, Texture2D[]> _stageClips = [];

    internal void EnableRoomPresentation(RoomPresentation presentation, IReadOnlyDictionary<ushort, NativeTextbox> text, SceneLightningArtwork? lightning, IReadOnlyList<StageBackdrop> backdrops)
    {
        var pixels = new byte[presentation.Width * StartupClip.Height * 3];
        presentation.CopyRgb(pixels);
        using var image = Image.CreateFromData(presentation.Width, StartupClip.Height, false, Image.Format.Rgb8, pixels);
        _picture = ImageTexture.CreateFromImage(image);
        _walk.EnableRoomPresentation(presentation, text, lightning, backdrops);
        _sceneWhiteFade = new ColorRect
        {
            Position = new(0, -ProloguePresentation.HudHeight),
            Size = new(StartupClip.Width, StartupClip.Height),
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
        };
        AddChild(_sceneWhiteFade);
        if (lightning is not null)
            _lightning = (lightning, lightning.Frames.Select(pose =>
            {
                using var buffer = Image.CreateFromData(lightning.Width, lightning.Height, false, Image.Format.Rgba8, pose);
                return (Texture2D)ImageTexture.CreateFromImage(buffer);
            }).ToArray());
        foreach (var actor in presentation.Actors)
            _stageClips.Add(actor, actor.Frames.Select(pose =>
            {
                using var buffer = Image.CreateFromData(actor.Size, actor.Size, false, Image.Format.Rgba8, pose);
                return (Texture2D)ImageTexture.CreateFromImage(buffer);
            }).ToArray());
    }

    private void DrawStageActors(IReadOnlyList<RoomActorPose> actors, bool behindLink, Vector2 origin, Action<Texture2D, Vector2> draw,
        StageBackdropCue? camera = null)
    {
        var ordered = actors.Any(pose => pose.Visible && pose.OamOrder != StageActor.UnknownOamOrder);
        var includesPlayer = actors.Any(pose => pose.Actor.Anchor == StageActor.Player);
        var drawTogether = ordered && (includesPlayer || camera is not null);
        if (drawTogether && behindLink)
            return;
        var poses = ordered ? RoomActorPose.BackToFront(actors) : actors;
        foreach (var pose in poses)
        {
            if (!pose.Visible)
                continue;
            var actor = pose.Actor;
            var x = pose.Position.X >> 8;
            var y = pose.Position.Y >> 8;
            var drawsBehind = actor.Anchor != StageActor.Player && y <= (_walk.Position.Y >> 8);
            if (!drawTogether && drawsBehind != behindLink)
                continue;
            var texture = _stageClips[actor][pose.Index];
            if (camera is { } view)
            {
                x = Relative(x, view.ScrollX, actor.Size);
                y = Relative(y, view.ScrollY, actor.Size);
            }
            draw(texture, origin + new Vector2(x, y) - texture.GetSize() / 2);
        }

        static int Relative(int coordinate, int scroll, int size)
        {
            var position = (coordinate - scroll) & 255;
            return position + size / 2 >= 256 ? position - 256 : position;
        }
    }

    private void DrawSceneLightning(Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (_lightning is not { } sprites)
            return;
        foreach (var strike in _walk.SceneLightning)
            if (strike.Frame is { } pose)
                draw(sprites.Poses[pose], origin + new Vector2(strike.Origin.X - sprites.Artwork.AnchorX,
                    strike.Origin.Y - sprites.Artwork.AnchorY));
    }

    private void UpdateRoomPresentationFade()
    {
        if (_sceneWhiteFade is not { } fade)
            return;
        // The Game Boy saturates RGB channels independently when fading to white.
        var intensity = Math.Max(_walk.PanoramaFrame?.White ?? 0, _walk.StageWhite);
        fade.Visible = intensity > 0;
        if (fade.Visible)
            fade.Color = new(1, 1, 1, MathF.Round(intensity * 31) / 31f);
    }

    private bool DrawRoomPresentation()
    {
        var screen = new Rect2(0, -ProloguePresentation.HudHeight, StartupClip.Width, StartupClip.Height);
        if (_walk.StageBackdropFrame is { } stage)
        {
            DrawStageBackdrop(screen, stage);
            // Once the native HUD has refreshed, draw its live inventory and
            // OBJ icons rather than the backdrop's background tiles alone.
            if (_walk.StageUsesLiveStatusBar)
                DrawStartupPresentation(screen.Position);
            var actors = _walk.PresentationActors.ToArray();
            DrawStageActors(actors, true, screen.Position, DrawInStage, stage.Cue);
            DrawStageActors(actors, false, screen.Position, DrawInStage, stage.Cue);
            if (_walk.PresentationTextVisible && _walk.PresentationText is { ImageIndex: int index } text)
            {
                var fieldY = _walk.PresentationTextUsesField ? ProloguePresentation.HudHeight : 0;
                DrawInStage(TextboxTexture(text, index), screen.Position + new Vector2(text.Left, text.Top + fieldY));
            }
        }
        else if (_walk.PanoramaFrame is { } shot && _picture is { } art)
        {
            if (shot.ShowIllustration)
                DrawTextureRectRegion(art, screen, new Rect2(shot.X, 0, StartupClip.Width, StartupClip.Height));
        }
        else if (_walk.StageWhite == 0)
            return false;

        return true;

        void DrawInStage(Texture2D texture, Vector2 at)
        {
            var visible = screen.Intersection(new Rect2(at, texture.GetSize()));
            if (visible.HasArea())
                DrawTextureRectRegion(texture, visible, new Rect2(visible.Position - at, visible.Size));
        }
    }

    private void DrawStageBackdrop(Rect2 screen, StageBackdropFrame stage)
    {
        var (art, cue) = stage;
        var key = (art, cue.Palette, cue.Plane);
        if (_stageTextureCue != key)
        {
            var pixels = _stageBackdropPixels ??= new byte[art.Width * art.Height * 3];
            art.CopyRgb(cue, pixels);
            using var image = Image.CreateFromData(art.Width, art.Height, false, Image.Format.Rgb8, pixels);
            if (_stageBackdropTexture is null)
                _stageBackdropTexture = ImageTexture.CreateFromImage(image);
            else
                _stageBackdropTexture.Update(image);
            _stageTextureCue = key;
        }

        // The native tile plane repeats if its 8-bit scroll position wraps.
        for (var y = 0; y <= 1; y++)
        {
            for (var x = 0; x <= 1; x++)
            {
                var origin = screen.Position + new Vector2(x * art.Width - cue.ScrollX, y * art.Height - cue.ScrollY);
                var visible = screen.Intersection(new Rect2(origin, _stageBackdropTexture!.GetSize()));
                if (visible.HasArea())
                    DrawTextureRectRegion(_stageBackdropTexture!, visible, new Rect2(visible.Position - origin, visible.Size));
            }
        }
    }
}
