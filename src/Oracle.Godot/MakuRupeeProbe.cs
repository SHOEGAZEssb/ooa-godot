using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Playable, grounded pickup proof for the source room script in Ages $0405.</summary>
public partial class MakuRupeeProbe : Node2D
{
    private MakuRupeeWalk _walk = null!;
    private LinkWalkPose _pose = null!;
    private NativeTextbox _text = null!;
    private Texture2D _background = null!;
    private Texture2D _rupee = null!;
    private Texture2D[,] _link = null!;
    private Texture2D?[] _pages = null!;
    private IReadOnlyList<RupeeRewardSample>? _native;
    private static readonly StringName Confirm = "maku_reward_confirm";
    private static readonly StringName Back = "maku_reward_back";
    private static readonly StringName ReloadRoom = "maku_reward_reload";
    private bool _fromStair;
    private int _frame;
    private int _pickupTick;
    private int _modalTick;
    private int _reloadTick;

    internal void Initialize(MakuRupeeWalk walk, LinkWalkSprite link, RupeeRewardCapture capture,
        NativeTextbox text, Texture2D background, bool check, bool fromStair)
    {
        (_walk, _text, _background) = (walk, text, background);
        _fromStair = fromStair;
        _native = check ? capture.Trace : null;
        _pose = new LinkWalkPose(link, direction: walk.Movement.Facing);
        _link = new Texture2D[4, link.FrameCount];
        for (var direction = 0; direction < 4; direction++)
        for (var frame = 0; frame < link.FrameCount; frame++)
            _link[direction, frame] = Texture(link.RenderRgba(direction, frame),
                LinkWalkSprite.Size, LinkWalkSprite.Size, Image.Format.Rgba8);
        _rupee = Texture(capture.Picture, RupeeRewardCapture.PictureSize, RupeeRewardCapture.PictureSize, Image.Format.Rgba8);
        _pages = new Texture2D?[text.ImageCount];
        Bind(Confirm, Key.Z);
        Bind(Back, Key.X);
        Bind(ReloadRoom, Key.R);
    }

    private static Texture2D Texture(byte[] bytes, int width, int height, Image.Format format)
    {
        using var image = Image.CreateFromData(width, height, false, format, bytes);
        return ImageTexture.CreateFromImage(image);
    }

    private static void Bind(StringName action, Key key)
    {
        if (InputMap.HasAction(action))
            return;
        InputMap.AddAction(action);
        InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_native is not null && Math.Abs(delta - 1.0 / 60) > 0.000001)
        {
            Fail("The Rupee proof requires 60 Hz simulation ticks.");
            return;
        }

        _frame++;
        var replay = _native is not null && _pickupTick < _native.Count;
        if (replay)
        {
            var keys = (DPad)_native![_pickupTick].Keys;
            Held("ui_right", (keys & DPad.Right) != 0);
            Held("ui_left", (keys & DPad.Left) != 0);
        }

        if (_native is null && !_text.IsOpen && Input.IsActionJustPressed(ReloadRoom))
            Reload();

        var buttons = DPad.None;
        if (Input.IsActionPressed("ui_right"))
            buttons |= DPad.Right;
        if (Input.IsActionPressed("ui_left"))
            buttons |= DPad.Left;

        if (_fromStair && Input.IsActionPressed("ui_up"))
            buttons |= DPad.Up;
        if (_fromStair && Input.IsActionPressed("ui_down"))
            buttons |= DPad.Down;

        var wasOpen = _text.IsOpen;
        var wasClimbing = _walk.Movement.Climbing;
        _walk.Tick(buttons);
        if (_fromStair && wasClimbing != _walk.Movement.Climbing && _walk.Movement.Climbing)
            GD.Print($"SIDE_VIEW climbing x=${_walk.Position.X:X4} y=${_walk.Position.Y:X4}");
        var reward = _walk.Reward;
        _pose.Tick(_walk.Angle, scrolling: wasOpen);
        _pose.SetFacing(_walk.Movement.Facing);
        if (!wasOpen && reward.TextRequested)
        {
            _text.Open();
            GD.Print($"MAKU_RUPEE collected amount={reward.Rupees} flag=${reward.RoomFlags:X2}");
        }
        else if (wasOpen)
        {
            var ready = _text.AwaitsInput;
            var confirm = Input.IsActionJustPressed(Confirm) || Input.IsActionJustPressed(Back);
            var directional = Input.IsActionJustPressed("ui_right") || Input.IsActionJustPressed("ui_left") ||
                              Input.IsActionJustPressed("ui_up") || Input.IsActionJustPressed("ui_down");
            _text.Tick(confirm || (_native is not null && ready), directional, _frame);
            _modalTick++;
            if (!ready && _text.AwaitsInput)
                GD.Print($"MAKU_RUPEE waiting tick={_modalTick}");
            if (!_text.IsOpen)
            {
                reward.CloseText();
                GD.Print($"MAKU_RUPEE closed ticks={_modalTick}");
            }
        }
        QueueRedraw();

        if (_native is null)
            return;
        if (replay)
        {
            var sample = _native[_pickupTick];
            var bcd = (byte)(((reward.Rupees / 10) << 4) | (reward.Rupees % 10));
            if (sample.Position != _walk.Position || sample.ProducerActive != reward.ProducerActive ||
                sample.TreasureState != reward.TreasureState || sample.RupeesBcd != bcd ||
                sample.RoomFlags != reward.RoomFlags || sample.TextActive != reward.TextRequested)
            {
                Fail($"The native Rupee trace differed at tick {_pickupTick}.");
                return;
            }
            if (++_pickupTick == _native.Count)
            {
                Held("ui_right", false);
                Held("ui_left", false);
            }
            return;
        }

        if (_text.IsOpen)
            return;
        if (_reloadTick == 0)
        {
            if (_modalTick != 224 || reward.TextRequested || reward.Rupees != 30)
            {
                Fail("The original Rupee textbox did not close at its native update.");
                return;
            }
            Reload();
            _reloadTick = 1;
            return;
        }
        if (reward.TreasureVisible || reward.TextRequested || reward.Rupees != 30 || reward.RoomFlags != 0x30)
        {
            Fail("Reloading the source room spawned a second Rupee reward or reset its state.");
            return;
        }
        if (++_reloadTick == 5)
        {
            GD.Print("MAKU_RUPEE_OK Ages $0405 pickup=24 textbox=224 wallet=30 reloaded=no-duplicate");
            GetTree().Quit();
        }
    }

    private void Fail(string message)
    {
        GD.PushError(message);
        GetTree().Quit(1);
    }

    private void Reload()
    {
        _walk.Reload();
        _pose.Reset(direction: _walk.Movement.Facing);
        _modalTick = 0;
        GD.Print($"MAKU_RUPEE reloaded wallet={_walk.Reward.Rupees}");
    }

    private static void Held(StringName action, bool value)
    {
        if (value)
            Input.ActionPress(action);
        else
            Input.ActionRelease(action);
    }

    public override void _Draw()
    {
        var viewport = new Rect2(0, 0, RoomBackground.Width, RoomBackground.Height);
        var camera = new Vector2(_walk.Camera.X, _walk.Camera.Y);
        DrawTextureRectRegion(_background, viewport, new Rect2(camera, viewport.Size));
        if (_walk.Reward.TreasureVisible)
            DrawSprite(_rupee, _walk.Reward.Treasure, RupeeRewardCapture.PictureSize / 2);
        DrawSprite(_link[_pose.Direction, _pose.Frame], _walk.Position, LinkWalkSprite.Anchor);

        if (_text.ImageIndex is { } image)
        {
            _pages[image] ??= Texture(_text.RenderRgb(image).ToArray(),
                NativeTextbox.Width, NativeTextbox.Height, Image.Format.Rgb8);
            DrawTexture(_pages[image]!, new Vector2(_text.Left, _text.Top));
        }

        var room = _fromStair ? "$0605" : "$0405";
        DrawString(ThemeDB.FallbackFont, new Vector2(0, -8), $"Ages • Maku Road Rupee room • {room}", fontSize: 10);
        var hint = _text.IsOpen ? (_text.AwaitsInput ? "Z / X to continue" : "")
            : _fromStair && _walk.Movement.Climbing ? "Climbing • Up / Down"
            : _fromStair ? "Arrows to walk and climb • R to reload" : "Left / right to walk • R to reload";
        DrawString(ThemeDB.FallbackFont, new Vector2(0, 143), hint, fontSize: 10);
        DrawString(ThemeDB.FallbackFont, new Vector2(0, 157), $"Wallet: {_walk.Reward.Rupees} Rupees", fontSize: 10);

        void DrawSprite(Texture2D texture, WalkingPosition position, int anchor)
        {
            var place = new Vector2(position.X >> 8, position.Y >> 8) - camera - Vector2.One * anchor;
            var visible = new Rect2(place, texture.GetSize()).Intersection(viewport);
            if (visible.HasArea())
                DrawTextureRectRegion(texture, visible, new Rect2(visible.Position - place, visible.Size));
        }
    }
}
