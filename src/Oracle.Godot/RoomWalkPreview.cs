using Godot;
using Oracle.Core;
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Oracle.Desktop;

/// <summary>Development marker for the ordinary-ground walking slice.</summary>
public partial class RoomWalkPreview : Node2D
{
    private static readonly (StringName Action, DPad Button)[] Directions =
    [
        ("ui_right", DPad.Right), ("ui_left", DPad.Left),
        ("ui_up", DPad.Up), ("ui_down", DPad.Down),
    ];

    private GroundWalking _walking = null!;
    private RoomCollision _room = null!;
    private WalkingPosition _position;
    private Game _game;
    private int _ticks;
    private IncrementalHash? _trace;

    internal void Initialize(Game game, GroundWalking walking, RoomCollision room, bool check)
    {
        (_game, _walking, _room) = (game, walking, room);
        _position = new WalkingPosition(0x7080, (ushort)(game == Game.Ages ? 0x5080 : 0x3880));
        if (check)
            _trace = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_trace is not null)
        {
            if (Math.Abs(delta - 1.0 / 60) > 0.000001)
            {
                GD.PushError("Room walking proof requires 60 Hz simulation ticks.");
                GetTree().Quit(1);
                return;
            }

            var isAges = _game == Game.Ages;
            var scripted = _ticks switch
            {
                < 24 => isAges ? DPad.Right : DPad.Down,
                24 => DPad.None,
                25 => DPad.Left | DPad.Right,
                < 31 => isAges ? DPad.Left : DPad.Up,
                _ => isAges ? DPad.Up | DPad.Right : DPad.Down | DPad.Left,
            };
            foreach (var (action, button) in Directions)
                if ((scripted & button) != 0)
                    Input.ActionPress(action);
                else
                    Input.ActionRelease(action);
        }

        var buttons = DPad.None;
        foreach (var (action, button) in Directions)
            if (Input.IsActionPressed(action))
                buttons |= button;

        var angle = _walking.AngleFor(buttons);
        if (_trace is null && (angle & 0x80) != 0)
            return;

        try
        {
            var frame = _walking.Step(_position, angle, _room.Tiles);
            // The preview stops before entering unimplemented special terrain.
            // The scripted proof doesn't add this guard to the native comparison.
            if (_trace is null)
                _walking.ScanWalls(frame.Position, _room.Tiles);
            _position = frame.Position;
            QueueRedraw();

            if (_trace is not null)
                CheckFrame(frame);
        }
        catch (Exception error) when (error is NotSupportedException or ArgumentOutOfRangeException)
        {
            if (_trace is not null)
            {
                GD.PushError(error.Message);
                GetTree().Quit(1);
            }
        }
    }

    public override void _Draw()
    {
        var pixel = new Vector2(_position.X >> 8, _position.Y >> 8);
        DrawCircle(pixel, 3, Colors.Black);
        DrawCircle(pixel, 2, Colors.Gold);
    }

    public override void _ExitTree() => _trace?.Dispose();

    private void CheckFrame(WalkingFrame frame)
    {
        Span<byte> bytes = stackalloc byte[6];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, frame.Position.Y);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes[2..], frame.Position.X);
        bytes[4] = frame.MovedAxes;
        bytes[5] = frame.AdjacentWalls;
        var trace = _trace!;
        trace.AppendData(bytes);
        if (++_ticks != 37)
            return;

        var digest = Convert.ToHexString(trace.GetHashAndReset());
        var expected = _game == Game.Ages
            ? "71311EDF615C42CA0D23D822F3DD404569451B9538A5979EF725A18D355E9381"
            : "0E7DD374553A1258C7BC7427304FEBA0117081E06E8835F4688CAF44F48F1273";
        if (digest != expected)
        {
            GD.PushError($"Room walking did not match the ROM trace: {digest}.");
            GetTree().Quit(1);
            return;
        }

        GD.Print($"ROOM_WALK_OK {_game} ticks={_ticks} x=${_position.X:x4} y=${_position.Y:x4}");
        GetTree().Quit();
    }
}
