using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Replays the dry approach to a room edge; no destination is loaded.</summary>
public partial class BoundaryProbe : Node2D
{
    private GroundWalking _walking = null!;
    private RoomCollision _collision = null!;
    private WalkingPosition _position;
    private Game _game;
    private RoomEntry _entry;
    private int _ticks;
    private bool _check;
    private ScreenEdge? _request;

    internal void Initialize(Game game, RoomEntry entry, GroundWalking walking, RoomCollision collision, bool check)
    {
        (_game, _entry, _walking, _collision, _check) = (game, entry, walking, collision, check);
        _position = new WalkingPosition(0x9680, (ushort)(game == Game.Ages ? 0x2c80 : 0x3880));
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_request is not null)
            return;
        try
        {
            if (Math.Abs(delta - 1.0 / 60) > 0.000001)
                throw new InvalidOperationException("The boundary probe requires 60 Hz simulation ticks.");

            var angle = _walking.AngleFor(DPad.Right);
            var walk = _walking.Step(_position, angle, _collision.Tiles);
            if (!GroundWalking.IsOrdinaryGround(walk.Position, _collision.Tiles))
                throw new InvalidOperationException("The preview path reached special terrain.");

            var frame = RoomBoundary.Check(_game, _entry.Layout.Index, large: false,
                outdoors: (_entry.Tileset.Flags & 1) != 0, walk.Position, angle, delay: 0);
            (_position, _request) = (frame.Position, frame.Request);
            _ticks++;
            QueueRedraw();

            if (_ticks < 5 && _request is null)
                return;
            if (_ticks != 5 || _request != ScreenEdge.Right || _position.X != 0x9a80)
                throw new InvalidOperationException("The room-edge approach did not request Right on tick 5.");

            GD.Print($"BOUNDARY_OK {_game} ticks={_ticks} x=${_position.X:x4} y=${_position.Y:x4} request={_request}");
            if (_check)
                GetTree().Quit();
        }
        catch (Exception error) when (error is InvalidOperationException or NotSupportedException or ArgumentOutOfRangeException)
        {
            GD.PushError(error.Message);
            GetTree().Quit(1);
        }
    }

    public override void _Draw()
    {
        DrawLine(new Vector2(154, 0), new Vector2(154, RoomBackground.Height), Colors.Aqua);
        var pixel = new Vector2(_position.X >> 8, _position.Y >> 8);
        DrawCircle(pixel, 3, Colors.Black);
        DrawCircle(pixel, 2, Colors.Gold);
        var text = _request is null ? "Approaching right edge" : $"Tick {_ticks}: {_request} requested; destination not loaded";
        DrawString(ThemeDB.FallbackFont, new Vector2(0, RoomBackground.Height + 15), text, fontSize: 10);
    }
}
