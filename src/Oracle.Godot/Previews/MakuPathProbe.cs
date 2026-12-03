using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Playable room after the verified Maku Path entrance, clipped to one Game Boy viewport.</summary>
public partial class MakuPathProbe : Node2D
{
    private static readonly (StringName Action, DPad Button)[] Directions =
    [
        ("ui_right", DPad.Right), ("ui_left", DPad.Left),
        ("ui_up", DPad.Up), ("ui_down", DPad.Down),
    ];

    private LogicalRoomWalk _walk = null!;
    private LinkWalkPose _pose = null!;
    private Texture2D[,] _poses = null!;
    private Texture2D _background = null!;
    private int _ticks;
    private RoomCamera _camera;
    private bool _check;
    private bool _cameraMoved;

    internal void Initialize(LogicalRoomWalk walk, LinkWalkSprite sprite, Texture2D background, bool check)
    {
        (_walk, _background, _check) = (walk, background, check);
        _pose = new LinkWalkPose(sprite, direction: 0);
        _camera = RoomCamera.CenterAt(walk.Position, background.GetWidth(), background.GetHeight());
        _poses = new Texture2D[8, sprite.FrameCount];
        for (var sequence = 0; sequence < 8; sequence++)
        for (var frame = 0; frame < sprite.FrameCount; frame++)
        {
            using var image = Image.CreateFromData(LinkWalkSprite.Size, LinkWalkSprite.Size, false, Image.Format.Rgba8,
                sprite.RenderRgba(sequence % 4, frame, pushing: sequence >= 4));
            _poses[sequence, frame] = ImageTexture.CreateFromImage(image);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_check)
        {
            if (Math.Abs(delta - 1.0 / 60) > 0.000001)
            {
                GD.PushError("The Maku Path proof requires 60 Hz simulation ticks.");
                GetTree().Quit(1);
                return;
            }

            var next = _ticks++ switch
            {
                < 54 => DPad.Up,
                < 86 => DPad.Left,
                < 109 => DPad.Right,
                _ => DPad.Up,
            };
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

        var before = _camera;
        _walk.Tick(buttons);
        _camera = _camera.Follow(_walk.Position, _background.GetWidth(), _background.GetHeight());
        _pose.Tick(_walk.PoseAngle, scrolling: false, buttons, _walk.AdjacentWalls);
        if (!_cameraMoved && _camera != before)
        {
            _cameraMoved = true;
            GD.Print($"MAKU_PATH_CAMERA x={_camera.X} y={_camera.Y}");
        }
        QueueRedraw();

        if (!_check || _ticks < 151)
            return;

        if (_walk.Position != new WalkingPosition(0x7000, 0x3600) || _camera != new RoomCamera(32, 0))
        {
            GD.PushError("The Maku Path walk did not finish at its native position and camera.");
            GetTree().Quit(1);
            return;
        }

        GD.Print("MAKU_PATH_OK Ages $0404 ticks=151 position=$70,$36 camera=$20,$00");
        GetTree().Quit();
    }

    public override void _Draw()
    {
        var viewport = new Rect2(0, 0, RoomBackground.Width, RoomBackground.Height);
        var camera = new Vector2(_camera.X, _camera.Y);
        DrawTextureRectRegion(_background, viewport, new Rect2(camera, viewport.Size));
        var player = new Vector2(_walk.Position.X >> 8, _walk.Position.Y >> 8) - camera;
        var sprite = new Rect2(player - Vector2.One * LinkWalkSprite.Anchor, Vector2.One * LinkWalkSprite.Size);
        var visible = sprite.Intersection(viewport);
        if (visible.HasArea())
            DrawTextureRectRegion(_poses[(_pose.Pushing ? 4 : 0) + _pose.Direction, _pose.Frame], visible,
                new Rect2(visible.Position - sprite.Position, visible.Size));

        DrawString(ThemeDB.FallbackFont, new Vector2(0, -8), "Ages • Maku Path • $0404", fontSize: 12);
        DrawString(ThemeDB.FallbackFont, new Vector2(0, 143),
            $"Arrow keys • camera {camera.X:0}, {camera.Y:0}", fontSize: 10);
    }
}
