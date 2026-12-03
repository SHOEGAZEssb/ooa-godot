using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Playable rescued Maku Tree passage and an input-driven round-trip check.</summary>
public partial class MakuCrossingProbe : Node2D
{
    private static readonly (StringName Action, DPad Button)[] Directions =
    [
        ("ui_right", DPad.Right), ("ui_left", DPad.Left),
        ("ui_up", DPad.Up), ("ui_down", DPad.Down),
    ];

    private MakuWalk _walk = null!;
    private LinkWalkPose _pose = null!;
    private Texture2D[,] _poses = null!;
    private Texture2D _tree = null!;
    private Texture2D _lynna = null!;
    private Texture2D _path = null!;
    private MakuTreeArtwork.MakuTreeActor _actor = null!;
    private MakuAdvice? _advice;
    private Texture2D?[]? _textImages;
    private Texture2D[] _expressions = null!;
    private bool _sawFlowerEntering;
    private bool _sawFlowerUnloaded;
    private bool _check;
    private bool _checkDoorway;
    private int _ticks;
    private int _frameCounter;

    internal void Initialize(MakuWalk walk, LinkWalkSprite sprite, Texture2D tree, Texture2D lynna, Texture2D path,
        MakuTreeArtwork art, MakuAdvice? advice, bool check, bool checkDoorway)
    {
        (_walk, _tree, _lynna, _path, _check, _checkDoorway) = (walk, tree, lynna, path, check, checkDoorway);
        _advice = advice;
        if (advice is not null)
        {
            _textImages = new Texture2D?[advice.ImageCount];
            Bind("advice_talk", Key.Z, JoyButton.A);
            Bind("advice_back", Key.X, JoyButton.B);
        }
        _actor = art.CreateActor();
        _actor.Tick(walk.Room);
        _expressions = new Texture2D[art.PoseCount];
        for (var index = 0; index < _expressions.Length; index++)
        {
            using var image = Image.CreateFromData(MakuTreeArtwork.Width, MakuTreeArtwork.Height, false,
                Image.Format.Rgba8, art.RenderRgba(index).ToArray());
            _expressions[index] = ImageTexture.CreateFromImage(image);
        }
        _pose = new LinkWalkPose(sprite, walk.Facing);
        _poses = new Texture2D[8, sprite.FrameCount];
        for (var sequence = 0; sequence < 8; sequence++)
        for (var frame = 0; frame < sprite.FrameCount; frame++)
        {
            using var image = Image.CreateFromData(LinkWalkSprite.Size, LinkWalkSprite.Size, false, Image.Format.Rgba8,
                sprite.RenderRgba(sequence % 4, frame, pushing: sequence >= 4));
            _poses[sequence, frame] = ImageTexture.CreateFromImage(image);
        }
    }

    private static void Bind(StringName action, Key key, JoyButton button)
    {
        if (InputMap.HasAction(action))
            return;

        InputMap.AddAction(action);
        InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
        InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = button });
    }

    public override void _PhysicsProcess(double delta)
    {
        _frameCounter++;
        var expectedTicks = _checkDoorway ? 321 : 116;
        if (_check && (++_ticks > expectedTicks || Math.Abs(delta - 1.0 / 60) > 0.000001))
        {
            GD.PushError($"The Ages route did not finish in {expectedTicks} ticks at 60 Hz.");
            GetTree().Quit(1);
            return;
        }

        if (_check)
        {
            var next = (_walk.Phase, _walk.Room) switch
            {
                (not MakuWarpPhase.Walking, _) => DPad.None,
                (_, MakuWalk.TreeRoom or MakuWalk.PathRoom) => DPad.Down,
                _ when _checkDoorway && _ticks <= 154 => DPad.Down,
                _ when _checkDoorway && _ticks <= 210 => DPad.Left,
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

        if (_advice is { } advice)
        {
            var a = Input.IsActionJustPressed("advice_talk");
            var b = Input.IsActionJustPressed("advice_back");
            if (advice.IsOpen)
            {
                var directionPressed = Directions.Any(direction => Input.IsActionJustPressed(direction.Action));
                var wasWaiting = advice.AwaitsInput;
                advice.Tick(a || b, directionPressed, _frameCounter);
                if (!wasWaiting && advice.AwaitsInput)
                    GD.Print("MAKU_ADVICE waiting");
                if (!advice.IsOpen)
                    GD.Print("MAKU_ADVICE closed");
                _actor.Tick(_walk.Room);
                QueueRedraw();
                return;
            }

            if (advice.TryOpen(_walk.Room, _walk.Phase, _walk.Position, _walk.Facing, a))
            {
                GD.Print($"MAKU_ADVICE opened map=${advice.MapAdvice:x2} x=${_walk.Position.X:x4} y=${_walk.Position.Y:x4}");
                _actor.Tick(_walk.Room);
                QueueRedraw();
                return;
            }
        }

        var previousPhase = _walk.Phase;
        var previousRoom = _walk.Room;
        var wasVisible = _actor.IsVisible;
        _walk.Tick(buttons);
        _actor.Tick(_walk.Room);
        if (_actor.IsVisible != wasVisible)
        {
            _sawFlowerEntering |= _actor.IsVisible && _walk.Phase == MakuWarpPhase.Entering && _actor.Pose == 0;
            _sawFlowerUnloaded |= !_actor.IsVisible;
            GD.Print($"MAKU_FLOWER visible={_actor.IsVisible} phase={_walk.Phase} room=$00{_walk.Room:x2}");
        }
        var group = _walk.Room == MakuWalk.PathRoom ? 4 : 0;
        if (previousRoom != _walk.Room || previousPhase != _walk.Phase && _walk.Phase != MakuWarpPhase.Entering)
            GD.Print($"MAKU_WARP phase={_walk.Phase} room=${group:x2}{_walk.Room:x2} x=${_walk.Position.X:x4} y=${_walk.Position.Y:x4}");
        _pose.Tick(_walk.Angle, scrolling: false, _walk.Phase == MakuWarpPhase.Walking ? buttons : DPad.None, _walk.AdjacentWalls);
        _pose.SetFacing(_walk.Facing);
        QueueRedraw();

        if (!_check || _walk.CompletedWarps != (_checkDoorway ? 3 : 2))
            return;

        if (_checkDoorway)
        {
            if (_ticks == expectedTicks && _walk.Room == MakuWalk.TownRoom &&
                _walk.Position == new WalkingPosition(0x1800, 0x2800) && _walk.Facing == 2 &&
                _walk.Camera == default)
            {
                GD.Print($"MAKU_DOORWAY_OK Ages $0038 → $0048 → $0404 → $0048 ticks={_ticks} respawn=$18,$28");
                GetTree().Quit();
                return;
            }
            GD.PushError($"The doorway route finished at tick {_ticks} room={_walk.Room:x2} x={_walk.Position.X:x4} y={_walk.Position.Y:x4}.");
            GetTree().Quit(1);
            return;
        }

        if (_ticks != 116 || _walk.Room != MakuWalk.TreeRoom || _walk.Respawn != new WalkingPosition(0x5000, 0x6500) ||
            !_sawFlowerEntering || !_sawFlowerUnloaded || !_actor.IsVisible)
        {
            GD.PushError("The Ages round trip did not match the arrival or Maku flower lifecycle.");
            GetTree().Quit(1);
            return;
        }
        GD.Print($"MAKU_ROUND_TRIP_OK Ages $0038 → $0048 → $0038 ticks={_ticks} respawn=$50,$65");
        GetTree().Quit();
    }

    public override void _Draw()
    {
        const int width = RoomBackground.Width;
        const int height = RoomBackground.Height;
        var tree = _walk.Room == MakuWalk.TreeRoom;
        var path = _walk.Room == MakuWalk.PathRoom;
        var viewport = new Rect2(0, 0, width, height);
        var camera = new Vector2(_walk.Camera.X, _walk.Camera.Y);
        DrawTextureRectRegion(tree ? _tree : path ? _path : _lynna, viewport, new Rect2(camera, viewport.Size));
        if (_actor.Pose is { } expression)
            DrawTexture(_expressions[expression], new Vector2(MakuTreeArtwork.Left, MakuTreeArtwork.Top));
        var y = _walk.Position.Y >> 8;
        if (y >= 0xf0)
            y -= 256;
        var pixel = new Vector2(_walk.Position.X >> 8, y) - camera;
        var area = new Rect2(pixel - Vector2.One * LinkWalkSprite.Anchor, Vector2.One * LinkWalkSprite.Size);
        var visible = area.Intersection(viewport);
        if (visible.HasArea())
            DrawTextureRectRegion(_poses[(_pose.Pushing ? 4 : 0) + _pose.Direction, _pose.Frame], visible,
                new Rect2(visible.Position - area.Position, visible.Size));
        if (_advice?.ImageIndex is { } textIndex)
            DrawTexture(TextImage(textIndex), new Vector2(MakuAdvice.Left, MakuAdvice.Top));
        var title = tree ? "Maku Tree" : path ? "Maku Path" : "Lynna City";
        DrawString(ThemeDB.FallbackFont, new Vector2(0, -8), $"Ages • {title} • ${(path ? 4 : 0):x2}{_walk.Room:x2}", fontSize: 12);
        var label = _advice is { IsOpen: true } ?
            (_advice.AwaitsInput ? "Maku advice • Z / X to continue" : "Maku advice") : _walk.Phase switch
        {
            MakuWarpPhase.Leaving => "Leaving the room",
            MakuWarpPhase.Entering => $"Entering {title}",
            _ when tree && _advice is not null => "Z to talk • South to Lynna City",
            _ when tree => "Walk south to Lynna City",
            _ when path => "Walk south to return to Lynna City",
            _ => "North: Maku Tree • West door: Maku Path",
        };
        DrawString(ThemeDB.FallbackFont, new Vector2(0, height + 15), label, fontSize: 10);
    }

    private Texture2D TextImage(int index)
    {
        if (_textImages![index] is { } texture)
            return texture;

        using var image = Image.CreateFromData(MakuAdvice.Width, MakuAdvice.Height, false, Image.Format.Rgb8,
            _advice!.RenderRgb(index).ToArray());
        return _textImages[index] = ImageTexture.CreateFromImage(image);
    }
}
