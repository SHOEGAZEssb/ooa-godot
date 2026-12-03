using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Keyboard-playable, explicitly equipped prototype for the native stone lift.</summary>
public partial class MakuBraceletProbe : Node2D
{
    private static readonly (StringName Action, DPad Button)[] Directions =
    [
        ("ui_right", DPad.Right), ("ui_left", DPad.Left),
        ("ui_up", DPad.Up), ("ui_down", DPad.Down),
    ];

    private MakuBraceletLift _lift = null!;
    private LinkWalkPose _pose = null!;
    private Texture2D[,] _walk = null!;
    private Texture2D[] _bracelet = null!;
    private Texture2D _background = null!;
    private Texture2D _floor = null!;
    private BraceletSample[]? _replay;
    private int _tick;

    internal void Initialize(MakuBraceletLift lift, LinkWalkSprite link,
        MakuBraceletCapture capture, Texture2D background, bool check)
    {
        (_lift, _background) = (lift, background);
        _replay = check ? capture.Traces[0] : null;
        _pose = new LinkWalkPose(link, direction: 0);
        if (link.FrameCount != MakuBraceletCapture.CarryFrames)
            throw new InvalidDataException("Carried stone poses require the original Ages walking clock.");
        _walk = new Texture2D[8, link.FrameCount];
        for (var sequence = 0; sequence < 8; sequence++)
        for (var frame = 0; frame < link.FrameCount; frame++)
            _walk[sequence, frame] = Texture(link.RenderRgba(sequence % 4, frame, pushing: sequence >= 4),
                LinkWalkSprite.Size, Image.Format.Rgba8);
        _bracelet = capture.PosesRgba.Select(bytes => Texture(bytes, MakuBraceletCapture.PoseSize, Image.Format.Rgba8)).ToArray();
        _floor = Texture(capture.FloorRgb, MakuBraceletCapture.FloorSize, Image.Format.Rgb8);
    }

    private static ImageTexture Texture(byte[] bytes, int size, Image.Format format)
    {
        using var image = Image.CreateFromData(size, size, false, format, bytes);
        return ImageTexture.CreateFromImage(image);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_replay is not null)
        {
            if (Math.Abs(delta - 1.0 / 60) > 0.000001)
            {
                GD.PushError("The bracelet proof requires 60 Hz simulation ticks.");
                GetTree().Quit(1);
                return;
            }

            var keys = _replay[_tick].Keys;
            foreach (var (action, button) in Directions)
                SetAction(action, (keys & (byte)button) != 0);
            SetAction("oracle_a", (keys & 1) != 0);
        }

        var buttons = DPad.None;
        foreach (var (action, button) in Directions)
            if (Input.IsActionPressed(action))
                buttons |= button;

        var oldStage = _lift.Stage;
        _lift.Tick(buttons, Input.IsActionPressed("oracle_a"));
        _pose.Tick(_lift.Angle, scrolling: false, buttons, _lift.AdjacentWalls);
        _pose.SetFacing(_lift.Facing);
        if (oldStage != _lift.Stage)
            GD.Print($"MAKU_BRACELET stage={_lift.Stage} tile=${_lift.CurrentTile:X2} collision=${_lift.StoneCollision:X2}");
        QueueRedraw();

        if (_replay is null)
            return;

        var expected = _replay[_tick];
        if (_lift.Stage != expected.Stage || _lift.CurrentTile != expected.Tile ||
            _lift.StoneCollision != expected.Collision ||
            _lift.Position != new WalkingPosition((ushort)(expected.X << 8), (ushort)(expected.Y << 8)) ||
            _lift.StoneHeight != expected.StoneHeight)
        {
            GD.PushError($"Ages bracelet deviated from its native input trace at tick {_tick}.");
            GetTree().Quit(1);
            return;
        }

        if (++_tick == _replay.Length)
        {
            GD.Print($"MAKU_BRACELET_OK Ages $0403 ticks={_tick}");
            GetTree().Quit();
        }
    }

    private static void SetAction(StringName action, bool pressed)
    {
        if (pressed)
            Input.ActionPress(action);
        else
            Input.ActionRelease(action);
    }

    public override void _Draw()
    {
        var viewport = new Rect2(0, 0, RoomBackground.Width, RoomBackground.Height);
        var camera = new Vector2(_lift.Camera.X, _lift.Camera.Y);
        DrawTextureRectRegion(_background, viewport, new Rect2(camera, viewport.Size));
        if (_lift.StoneRemoved)
            DrawClipped(_floor, new Vector2(MakuBraceletLift.StoneX, MakuBraceletLift.StoneY) - camera, viewport);

        var player = new Vector2(_lift.Position.X >> 8, _lift.Position.Y >> 8) - camera;
        if (_lift.Stage == BraceletStage.Free)
            DrawClipped(_walk[(_pose.Pushing ? 4 : 0) + _pose.Direction, _pose.Frame],
                player - Vector2.One * LinkWalkSprite.Anchor, viewport);
        else
        {
            var frame = _lift.Stage == BraceletStage.Carrying
                ? MakuBraceletCapture.LiftFrames + _pose.Direction * MakuBraceletCapture.CarryFrames + _pose.Frame
                : _lift.LiftPose;
            DrawClipped(_bracelet[frame], player - Vector2.One * MakuBraceletCapture.Anchor, viewport);
        }

        DrawString(ThemeDB.FallbackFont, new Vector2(0, -8), "Ages • Maku Road • $0403", fontSize: 12);
        var hint = _lift.Stage switch
        {
            BraceletStage.Free => "Hold Z facing the stone",
            BraceletStage.Grabbing => "Keep holding Z and pull down",
            BraceletStage.Lifting => "Lifting the stone…",
            BraceletStage.Carrying => "Stone lifted • arrows to carry",
            _ => "",
        };
        DrawString(ThemeDB.FallbackFont, new Vector2(0, 143), hint, fontSize: 10);
    }

    private void DrawClipped(Texture2D texture, Vector2 topLeft, Rect2 viewport)
    {
        var visible = new Rect2(topLeft, texture.GetSize()).Intersection(viewport);
        if (visible.HasArea())
            DrawTextureRectRegion(texture, visible, new Rect2(visible.Position - topLeft, visible.Size));
    }
}
