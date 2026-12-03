using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Headless Godot physics-tick smoke check of the ROM-derived wall fixture.</summary>
public partial class WalkingProbe : Node
{
    private readonly byte[] _collisions = new byte[192];
    private WalkingPosition _position = new(0x3b80, 0x2fc0);
    private GroundWalking? _walking;
    private Game _game;
    private int _ticks;

    internal void Initialize(Game game, GroundWalking walking)
    {
        _game = game;
        _walking = walking;
        _collisions[0x24] = _collisions[0x34] = 15;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_walking is null || Math.Abs(delta - 1.0 / 60) > 0.000001)
        {
            GD.PushError("Walking probe requires one 60 Hz simulation tick at a time.");
            GetTree().Quit(1);
            return;
        }

        // Match the native reference: right into a wall, idle, left, then northeast.
        var angle = _ticks switch { < 8 => 8, 8 => 255, < 12 => 24, _ => 4 };
        var frame = _walking.Step(_position, (byte)angle, _collisions);
        _position = frame.Position;
        _ticks++;
        if (_ticks == 2 && (_position.X != 0x3c80 || frame.AdjacentWalls != 3 || frame.MovedAxes != 0))
        {
            GD.PushError("The second tick did not stop at the reference wall.");
            GetTree().Quit(1);
            return;
        }

        if (_ticks != 16)
            return;

        if (_position != new WalkingPosition(0x3c54, 0x2cec))
        {
            GD.PushError("Walking probe ended at a different fixed-point position from the ROM.");
            GetTree().Quit(1);
            return;
        }

        GD.Print($"WALK_OK {_game} ticks={_ticks} x=${_position.X:x4} y=${_position.Y:x4}");
        GetTree().Quit();
    }
}
