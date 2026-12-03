using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Controllable two-room preview and its optional input-driven smoke test.</summary>
public partial class TempleCrossingProbe : Node2D
{
    private static readonly (StringName Action, DPad Button)[] Directions =
    [
        ("ui_right", DPad.Right), ("ui_left", DPad.Left),
        ("ui_up", DPad.Up), ("ui_down", DPad.Down),
    ];

    private TempleWalk _walk = null!;
    private Texture2D _left = null!;
    private Texture2D _right = null!;
    private LinkWalkPose _pose = null!;
    private Texture2D[,] _poses = null!;
    private Texture2D[] _pitPoses = null!;
    private bool _replay;
    private bool _check;
    private int _ticks;
    private int _entranceFacing = 1;

    internal void Initialize(TempleWalk walk, Texture2D left, Texture2D right, LinkWalkSprite sprite, bool replay, bool check)
    {
        (_walk, _left, _right, _replay, _check) = (walk, left, right, replay, check);
        _pose = new LinkWalkPose(sprite, direction: 1);
        _poses = new Texture2D[8, sprite.FrameCount];
        for (var sequence = 0; sequence < 8; sequence++)
        for (var frame = 0; frame < sprite.FrameCount; frame++)
            _poses[sequence, frame] = PoseTexture(sprite.RenderRgba(sequence % 4, frame, pushing: sequence >= 4));

        _pitPoses = new Texture2D[3];
        for (var frame = 0; frame < _pitPoses.Length; frame++)
            _pitPoses[frame] = PoseTexture(sprite.RenderFallRgba(frame));
    }

    private static Texture2D PoseTexture(byte[] pixels)
    {
        using var image = Image.CreateFromData(LinkWalkSprite.Size, LinkWalkSprite.Size,
            false, Image.Format.Rgba8, pixels);
        return ImageTexture.CreateFromImage(image);
    }

    public override void _PhysicsProcess(double delta)
    {
        if ((_replay && _walk.CompletedCrossings == 2) || (_walk.Pit.Health == 0 && _walk.Pit.Phase == PitPhase.None))
            return;
        if ((_replay && ++_ticks > 104) || Math.Abs(delta - 1.0 / 60) > 0.000001)
        {
            GD.PushError("The timed round trip did not finish in the expected number of 60 Hz ticks.");
            GetTree().Quit(1);
            return;
        }

        if (_replay)
        {
            var next = _walk.Scrolling is not null ? DPad.None
                : _walk.Room == TempleWalk.WestRoom ? DPad.Right : DPad.Left;
            foreach (var (action, button) in Directions)
                if (button == next)
                    Input.ActionPress(action);
                else
                    Input.ActionRelease(action);
        }

        var buttons = DPad.None;
        foreach (var (action, button) in Directions)
            if (Input.IsActionPressed(action))
                buttons |= button;

        var crossings = _walk.CompletedCrossings;
        var previousPitPhase = _walk.Pit.Phase;
        var wasPushing = _pose.Pushing;
        var wasOnStairs = _walk.OnStairs;
        _walk.Tick(buttons);
        if (_walk.Pit.Phase == PitPhase.Recovering)
            _pose.Reset(_entranceFacing);
        else
            _pose.Tick(_walk.PoseAngle, _walk.ControlsLocked, buttons, _walk.AdjacentWalls);
        if (_walk.Pit.Phase != previousPitPhase)
            GD.Print($"TEMPLE_PIT phase={_walk.Pit.Phase} x=${_walk.Position.X:x4} y=${_walk.Position.Y:x4} health={_walk.Pit.Health}");
        if (wasOnStairs != _walk.OnStairs)
            GD.Print($"TEMPLE_STAIRS on={_walk.OnStairs} x=${_walk.Position.X:x4} y=${_walk.Position.Y:x4}");
        if (wasPushing != _pose.Pushing)
            GD.Print($"TEMPLE_PUSH pushing={_pose.Pushing} x=${_walk.Position.X:x4} y=${_walk.Position.Y:x4}");
        if (_walk.CompletedCrossings != crossings)
        {
            _entranceFacing = _pose.Direction;
            GD.Print($"TEMPLE_ARRIVAL room=$00{_walk.Room:x2} crossings={_walk.CompletedCrossings}");
        }
        QueueRedraw();

        if (!_replay || _walk.CompletedCrossings != 2)
            return;

        if (_ticks != 103 || _walk.Room != TempleWalk.WestRoom || _walk.Position != new WalkingPosition(0x9780, 0x3880) ||
            _pose.Direction != 3 || _pose.Frame != 2)
        {
            GD.PushError("The round trip did not finish at the expected arrival position and pose.");
            GetTree().Quit(1);
            return;
        }

        GD.Print($"ROUND_TRIP_OK Seasons $0014 → $0015 → $0014 ticks={_ticks} x=${_walk.Position.X:x4} y=${_walk.Position.Y:x4} link={_pose.Direction}:{_pose.Frame}");
        if (_check)
            GetTree().Quit();
    }

    public override void _Draw()
    {
        const int width = RoomBackground.Width;
        const int height = RoomBackground.Height;
        var scroll = _walk.CameraX;
        if (scroll < width)
            DrawTextureRectRegion(_left, new Rect2(0, 0, width - scroll, height),
                new Rect2(scroll, 0, width - scroll, height));
        if (scroll > 0)
            DrawTextureRectRegion(_right, new Rect2(width - scroll, 0, scroll, height),
                new Rect2(0, 0, scroll, height));

        var pixel = new Vector2(_walk.WorldX - scroll, _walk.Position.Y >> 8);
        var sprite = _walk.Pit.Phase == PitPhase.Falling ? _pitPoses[_walk.Pit.FallFrame]
            : _poses[(_pose.Pushing ? 4 : 0) + _pose.Direction, _pose.Frame];
        var spriteRect = new Rect2(pixel - Vector2.One * LinkWalkSprite.Anchor, sprite.GetSize());
        var visible = spriteRect.Intersection(new Rect2(0, 0, width, height));
        if (_walk.Pit.Phase != PitPhase.Hidden && visible.HasArea())
            DrawTextureRectRegion(sprite, visible, new Rect2(visible.Position - spriteRect.Position, visible.Size));

        var label = _walk.Scrolling is { } direction ? $"Crossing {direction.ToString().ToLowerInvariant()}"
            : _walk.Pit.Phase is PitPhase.BeginFall or PitPhase.Falling ? "Falling into the pit"
            : _walk.Pit.Phase is PitPhase.Hidden or PitPhase.Recovering ? "Returning to the room entrance"
            : _walk.Pit.Health == 0 ? "Out of health • restart this preview"
            : _pose.Pushing ? "Pushing against the wall"
            : _walk.OnStairs ? "Walking on the stairs"
            : _walk.CompletedCrossings == 0 ? "Arrow keys / D-pad • cross the east edge"
            : $"Crossings: {_walk.CompletedCrossings} • x=${_walk.Position.X:x4}, y=${_walk.Position.Y:x4}";
        DrawString(ThemeDB.FallbackFont, new Vector2(0, -8), $"Seasons • Temple Remains • $00{_walk.Room:x2}", fontSize: 12);
        DrawString(ThemeDB.FallbackFont, new Vector2(0, height + 15), label, fontSize: 10);
    }
}
