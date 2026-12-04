using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private FlipperArtwork? _flipperArtwork;
    private Texture2D[] _swimPoses = [];
    private FlipperDiveArtwork? _diveArtwork;
    private Texture2D[] _divePoses = [];
    private MermaidArtwork? _mermaidArtwork;
    private Texture2D[] _mermaidPoses = [];

    internal void EnableImportedFlippers(FlipperMotion motion, FlipperArtwork? artwork)
    {
        _walk.EnableFlipperMotion(motion);
        if (artwork is null)
            return;
        _flipperArtwork = artwork;
        _swimPoses = Enumerable.Range(0, artwork.PoseCount)
            .Select(frame => Texture(artwork.Pose(frame), FlipperArtwork.Size)).ToArray();
    }

    internal void EnableDepthTransitions(UnderwaterSurfaceRules rules, MermaidArtwork? artwork)
    {
        _walk.EnableUnderwaterSurfaceRules(rules);
        if (artwork is null)
            return;
        _mermaidArtwork = artwork;
        _mermaidPoses = Enumerable.Range(0, artwork.PoseCount)
            .Select(frame => Texture(artwork.Pose(frame), FlipperArtwork.Size)).ToArray();
    }

    internal void EquipFixtureFlippers(byte? ring = null, bool mermaid = false)
    {
        if (mermaid)
            _walk.GrantMermaidSuit();
        else
            _walk.GrantFlippers();
        if (ring is byte carried)
            _walk.SeedFixtureRing(carried, worn: true);
    }

    internal void EnableImportedDiving(FlipperDiveArtwork artwork)
    {
        _diveArtwork = artwork;
        _divePoses = Enumerable.Range(0, artwork.PoseCount)
            .Select(frame => Texture(artwork.Pose(frame), FlipperArtwork.Size)).ToArray();
    }

    private Texture2D? SwimPose()
    {
        if (_walk.Underwater && _mermaidArtwork is { } mermaid)
            return _mermaidPoses[mermaid.At(_walk.Facing, _walk.PoseAngle < 0x80 ? _walk.Frame : -1)];
        if (_walk.Swimming == FlipperStage.Dry)
            return null;
        if (_diveArtwork is { } diving)
        {
            if (_walk.Submerged)
                return _divePoses[diving.Dive(_walk.Facing, _walk.DiveVisualFrame)];
            if (_walk.SurfacingVisualFrame >= 0)
                return _divePoses[diving.Swim(_walk.Facing, _walk.SurfacingVisualFrame)];
            if (_walk.Facing != 1)
                return _divePoses[diving.Swim(_walk.Facing, _walk.SwimmingVisualFrame)];
        }
        return _walk.Facing == 1 && _flipperArtwork is { } artwork
            ? _swimPoses[artwork.AtUpdate(_walk.SwimmingVisualFrame)] : null;
    }

    private bool DrawUnderwaterSwimmer(Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (!_walk.Submerged || _walk.Scrolling is not null || SwimPose() is not { } bubbles)
            return false;
        draw(bubbles, origin + Point(_walk.Position) - bubbles.GetSize() / 2);
        return true;
    }

    private void DrawSwimSplashes(Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (_diveArtwork is not { } artwork || _walk.Scrolling is not null)
            return;
        foreach (var splash in _walk.SwimSplashes)
        {
            var sprite = _divePoses[artwork.Splash(splash.Frame)];
            draw(sprite, origin + Point(splash.Origin) - sprite.GetSize() / 2);
        }
    }

    private static Vector2 Point(WalkingPosition position) => new(position.X >> 8, position.Y >> 8);
}
