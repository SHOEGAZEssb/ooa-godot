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
    private bool _showProbes;
    private IncrementalHash? _trace;

    internal void Initialize(Game game, GroundWalking walking, RoomCollision room, bool check, bool showProbes)
    {
        (_game, _walking, _room, _showProbes) = (game, walking, room, showProbes);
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
            // Only the center tile determines whether the preview enters a terrain state.
            // The scripted proof doesn't add this guard to the native comparison.
            if (_trace is null)
            {
                if (!GroundWalking.IsOrdinaryGround(frame.Position, _room.Tiles))
                    return;

                _walking.ScanWalls(frame.Position, _room.Tiles);
            }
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
        if (_showProbes)
            DrawTerrainProbes();

        var pixel = new Vector2(_position.X >> 8, _position.Y >> 8);
        DrawCircle(pixel, 3, Colors.Black);
        DrawCircle(pixel, 2, Colors.Gold);
    }

    private void DrawTerrainProbes()
    {
        for (var tileY = 0; tileY < RoomBackground.Height / 16; tileY++)
        for (var tileX = 0; tileX < RoomBackground.Width / 16; tileX++)
        {
            var collision = _room.Tiles[tileY * 16 + tileX];
            if (collision < 16)
                continue;

            var origin = new Vector2(tileX * 16, tileY * 16);
            DrawRect(new Rect2(origin, new Vector2(16, 16)), Colors.Aqua, filled: false);
            for (var y = 0; y < 16; y += 2)
            for (var x = 0; x < 16; x += 2)
                if (_walking.BlocksProbe(collision, x, y))
                    DrawRect(new Rect2(origin + new Vector2(x, y), new Vector2(2, 2)), new Color(1, 0.4f, 0.3f, 0.6f));

            DrawString(ThemeDB.FallbackFont, origin + new Vector2(2, 11),
                collision.ToString("X2"), fontSize: 8);
        }

        DrawString(ThemeDB.FallbackFont, new Vector2(0, RoomBackground.Height + 15),
            "Special tiles (hex); coral = blocked probe", fontSize: 10);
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
