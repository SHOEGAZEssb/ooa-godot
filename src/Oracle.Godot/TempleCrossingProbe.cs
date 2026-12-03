using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Scripted, visible Seasons $0014 to $0015 crossing with a development marker.</summary>
public partial class TempleCrossingProbe : Node2D
{
    private GroundWalking _walking = null!;
    private RoomCollision _start = null!;
    private RoomCollision _destination = null!;
    private Texture2D _left = null!;
    private Texture2D _right = null!;
    private WalkingPosition _position = new(0x9680, 0x3880);
    private WalkingPosition? _admittedFrom;
    private TempleScrollFrame _frame;
    private int _approachTick;
    private int _scrollTick;
    private bool _check;

    internal void Initialize(GroundWalking walking, RoomCollision start, RoomCollision destination,
        Texture2D left, Texture2D right, bool check)
        => (_walking, _start, _destination, _left, _right, _check) = (walking, start, destination, left, right, check);

    public override void _PhysicsProcess(double delta)
    {
        if (_frame.IsComplete)
            return;
        try
        {
            if (Math.Abs(delta - 1.0 / 60) > 0.000001)
                throw new InvalidOperationException("The crossing requires 60 Hz simulation ticks.");

            if (_admittedFrom is { } origin)
            {
                _frame = TempleScroll.AtTick(origin, ++_scrollTick);
                if (_frame.IsComplete)
                {
                    if (_frame.Position != new WalkingPosition(0x0980, 0x3880) ||
                        !GroundWalking.IsOrdinaryGround(_frame.Position, _destination.Tiles))
                        throw new InvalidOperationException("The crossing did not land on the verified tile in $0015.");

                    GD.Print($"CROSSING_OK Seasons from=$0014 to=$0015 scroll_ticks={_scrollTick} x=${_frame.Position.X:x4} y=${_frame.Position.Y:x4}");
                    if (_check)
                        GetTree().Quit();
                }
            }
            else
            {
                var angle = _walking.AngleFor(DPad.Right);
                var step = _walking.Step(_position, angle, _start.Tiles);
                var boundary = RoomBoundary.Check(Game.Seasons, 0x14, large: false, outdoors: true, step.Position, angle, delay: 0);
                _position = boundary.Position;
                if (++_approachTick == 5 && boundary.Request == ScreenEdge.Right && _position.X == 0x9a80)
                    _admittedFrom = _position;
                else if (_approachTick >= 5 || boundary.Request is not null)
                    throw new InvalidOperationException("The crossing did not reach the right edge on the verified tick.");
            }
            QueueRedraw();
        }
        catch (Exception error) when (error is InvalidOperationException or NotSupportedException or ArgumentOutOfRangeException)
        {
            GD.PushError(error.Message);
            GetTree().Quit(1);
        }
    }

    public override void _Draw()
    {
        const int width = RoomBackground.Width;
        const int height = RoomBackground.Height;
        var scroll = _frame.CameraX;
        if (scroll < width)
            DrawTextureRectRegion(_left, new Rect2(0, 0, width - scroll, height),
                new Rect2(scroll, 0, width - scroll, height));
        if (scroll > 0)
            DrawTextureRectRegion(_right, new Rect2(width - scroll, 0, scroll, height),
                new Rect2(0, 0, scroll, height));

        var position = _scrollTick == 0 ? _position : _frame.Position;
        var pixel = new Vector2((position.X >> 8) - (_frame.IsComplete ? 0 : scroll), position.Y >> 8);
        DrawCircle(pixel, 3, Colors.Black);
        DrawCircle(pixel, 2, Colors.Gold);

        var room = _frame.IsComplete ? "$0015" : "$0014";
        DrawString(ThemeDB.FallbackFont, new Vector2(0, -8), $"Seasons • Temple Remains • {room}", fontSize: 12);
        var label = _frame.IsComplete ? $"Arrived at x=${position.X:x4}, y=${position.Y:x4} in {_scrollTick} ticks."
            : $"East crossing • scroll {_scrollTick}/{TempleScroll.Duration}";
        DrawString(ThemeDB.FallbackFont, new Vector2(0, height + 15), label, fontSize: 10);
    }
}
