using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

internal enum MakuReplay : byte { None, Tree, Doorway, Dungeon }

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
    private Texture2D _upperPath = null!;
    private MakuTreeArtwork.MakuTreeActor _actor = null!;
    private MakuAdvice? _advice;
    private NativeTextbox _dungeonTitle = null!;
    private readonly Dictionary<(NativeTextbox, int), Texture2D> _textImages = new();
    private NativeTextbox? OpenTextbox => _dungeonTitle.IsOpen ? _dungeonTitle
        : _advice?.Box is { IsOpen: true } advice ? advice : null;
    private Texture2D[] _expressions = null!;
    private bool _sawFlowerEntering;
    private bool _sawFlowerUnloaded;
    private MakuReplay _replay;
    private int _ticks;
    private int _frameCounter;

    internal void Initialize(MakuWalk walk, LinkWalkSprite sprite, Texture2D tree, Texture2D lynna, Texture2D path, Texture2D upperPath,
        MakuTreeArtwork art, MakuAdvice? advice, NativeTextbox dungeonTitle, MakuReplay replay)
    {
        (_walk, _tree, _lynna, _path, _upperPath, _replay) = (walk, tree, lynna, path, upperPath, replay);
        _advice = advice;
        _dungeonTitle = dungeonTitle;
        Bind("advice_talk", Key.Z, JoyButton.A);
        Bind("advice_back", Key.X, JoyButton.B);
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
        var a = Input.IsActionJustPressed("advice_talk");
        var b = Input.IsActionJustPressed("advice_back");
        if (OpenTextbox is { } activeText)
        {
            var directionPressed = Directions.Any(direction => Input.IsActionJustPressed(direction.Action));
            var wasWaiting = activeText.AwaitsInput;
            var automatedPress = _replay != MakuReplay.None && wasWaiting;
            var log = ReferenceEquals(activeText, _dungeonTitle) ? "MAKU_TITLE" : "MAKU_ADVICE";
            activeText.Tick(a || b || automatedPress, directionPressed, _frameCounter);
            if (!wasWaiting && activeText.AwaitsInput)
                GD.Print($"{log} waiting");
            if (!activeText.IsOpen)
                GD.Print($"{log} closed");
            _actor.Tick(_walk.Room);
            QueueRedraw();
            return;
        }

        var expectedTicks = _replay switch { MakuReplay.Tree => 116, MakuReplay.Doorway => 321, _ => 518 };
        var checking = _replay != MakuReplay.None;
        if (checking && (++_ticks > expectedTicks || Math.Abs(delta - 1.0 / 60) > 0.000001))
        {
            GD.PushError($"The Ages route did not finish in {expectedTicks} ticks at 60 Hz.");
            GetTree().Quit(1);
            return;
        }

        if (checking)
        {
            var next = (_walk.Phase, _walk.Room) switch
            {
                (not MakuWarpPhase.Walking, _) => DPad.None,
                (_, MakuWalk.PathRoom) when _replay == MakuReplay.Dungeon => DPad.Up,
                (_, MakuWalk.TreeRoom or MakuWalk.PathRoom or MakuWalk.NorthPathRoom) => DPad.Down,
                _ when _replay != MakuReplay.Tree && _ticks <= 154 => DPad.Down,
                _ when _replay != MakuReplay.Tree && _ticks <= 210 => DPad.Left,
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

        if (_advice is { } advice && advice.TryOpen(_walk.Room, _walk.Phase, _walk.Position, _walk.Facing, a))
        {
            GD.Print($"MAKU_ADVICE opened map=${advice.MapAdvice:x2} x=${_walk.Position.X:x4} y=${_walk.Position.Y:x4}");
            _actor.Tick(_walk.Room);
            QueueRedraw();
            return;
        }

        var previousPhase = _walk.Phase;
        var previousRoom = _walk.Room;
        var previousDungeonEntries = _walk.DungeonEntries;
        var wasVisible = _actor.IsVisible;
        _walk.Tick(buttons);
        if (_walk.DungeonEntries != previousDungeonEntries)
        {
            _dungeonTitle.Open();
            GD.Print($"MAKU_TITLE opened x=${_walk.Position.X:x4} y=${_walk.Position.Y:x4}");
        }
        _actor.Tick(_walk.Room);
        if (_actor.IsVisible != wasVisible)
        {
            _sawFlowerEntering |= _actor.IsVisible && _walk.Phase == MakuWarpPhase.Entering && _actor.Pose == 0;
            _sawFlowerUnloaded |= !_actor.IsVisible;
            GD.Print($"MAKU_FLOWER visible={_actor.IsVisible} phase={_walk.Phase} room=$00{_walk.Room:x2}");
        }
        var group = MakuWalk.IsPathRoom(_walk.Room) ? 4 : 0;
        if (previousRoom != _walk.Room || previousPhase != _walk.Phase && _walk.Phase != MakuWarpPhase.Entering)
            GD.Print($"MAKU_WARP phase={_walk.Phase} room=${group:x2}{_walk.Room:x2} x=${_walk.Position.X:x4} y=${_walk.Position.Y:x4}");
        _pose.Tick(_walk.Angle, scrolling: _walk.Phase == MakuWarpPhase.Scrolling, _walk.Phase == MakuWarpPhase.Walking ? buttons : DPad.None, _walk.AdjacentWalls);
        _pose.SetFacing(_walk.Facing);
        QueueRedraw();

        if (!checking)
            return;

        if (_replay == MakuReplay.Dungeon)
        {
            if (_walk.CompletedScrolls != 2)
                return;
            if (_ticks != expectedTicks || _walk.Room != MakuWalk.PathRoom ||
                _walk.Position != new WalkingPosition(0x7800, 0x0900) || _walk.Camera != new RoomCamera(40, 0))
            {
                GD.PushError($"The large-room round trip ended at an unexpected time, room, or position: {_ticks}.");
                GetTree().Quit(1);
                return;
            }
            GD.Print($"MAKU_DUNGEON_OK Ages $0404 → $0403 → $0404 ticks={_ticks} respawn=$78,$09");
            GetTree().Quit();
            return;
        }

        if (_walk.CompletedWarps != (_replay == MakuReplay.Doorway ? 3 : 2))
            return;

        if (_replay == MakuReplay.Doorway)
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
        var path = MakuWalk.IsPathRoom(_walk.Room);
        var viewport = new Rect2(0, 0, width, height);
        var camera = new Vector2(_walk.Camera.X, _walk.Camera.Y);
        DrawRoom(_walk.Room, Vector2.Zero, viewport, camera);
        if (_walk.ScrollingTo is { } destination)
            DrawRoom(destination, new Vector2(0, destination == MakuWalk.NorthPathRoom ? -MakuPathWalk.Height : MakuPathWalk.Height),
                viewport, camera);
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
        var text = OpenTextbox;
        if (text?.ImageIndex is { } textIndex)
            DrawTexture(TextImage(text, textIndex), new Vector2(text.Left, text.Top));
        var title = tree ? "Maku Tree" : path ? "Maku Path" : "Lynna City";
        DrawString(ThemeDB.FallbackFont, new Vector2(0, -8), $"Ages • {title} • ${(path ? 4 : 0):x2}{_walk.Room:x2}", fontSize: 12);
        var label = text is not null ?
            (text.AwaitsInput ? "Z / X to continue" : " ") : _walk.Phase switch
        {
            MakuWarpPhase.Leaving => "Leaving the room",
            MakuWarpPhase.Entering => $"Entering {title}",
            MakuWarpPhase.Scrolling => "Crossing the dungeon room",
            _ when tree && _advice is not null => "Z to talk • South to Lynna City",
            _ when tree => "Walk south to Lynna City",
            _ when _walk.Room == MakuWalk.NorthPathRoom => "South: Maku Path entrance",
            _ when path => "North: next room • South: Lynna City",
            _ => "North: Maku Tree • West door: Maku Path",
        };
        DrawString(ThemeDB.FallbackFont, new Vector2(0, height + 15), label, fontSize: 10);
    }

    private void DrawRoom(byte room, Vector2 origin, Rect2 viewport, Vector2 camera)
    {
        var texture = room switch
        {
            MakuWalk.TreeRoom => _tree,
            MakuWalk.PathRoom => _path,
            MakuWalk.NorthPathRoom => _upperPath,
            _ => _lynna,
        };
        var roomRect = new Rect2(origin - camera, texture.GetSize());
        var visible = roomRect.Intersection(viewport);
        if (visible.HasArea())
            DrawTextureRectRegion(texture, visible, new Rect2(visible.Position - roomRect.Position, visible.Size));
    }

    private Texture2D TextImage(NativeTextbox box, int index)
    {
        if (_textImages.TryGetValue((box, index), out var texture))
            return texture;

        using var image = Image.CreateFromData(NativeTextbox.Width, NativeTextbox.Height, false, Image.Format.Rgb8,
            box.RenderRgb(index).ToArray());
        var created = ImageTexture.CreateFromImage(image);
        _textImages.Add((box, index), created);
        return created;
    }
}
