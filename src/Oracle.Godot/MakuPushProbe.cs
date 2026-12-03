using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Playable source-room push puzzle and the native side-view entrance it opens.</summary>
public partial class MakuPushProbe : Node2D
{
    private static readonly (StringName Action, DPad Button)[] Directions =
    [
        ("ui_right", DPad.Right), ("ui_left", DPad.Left),
        ("ui_up", DPad.Up), ("ui_down", DPad.Down),
    ];

    private MakuPushWalk _walk = null!;
    private MakuPushCapture _capture = null!;
    private LinkWalkPose _pose = null!;
    private Texture2D _puzzle = null!;
    private Texture2D _entrance = null!;
    private Texture2D[] _patches = null!;
    private Texture2D[] _actors = null!;
    private Texture2D[,] _link = null!;
    private Texture2D[] _pitPoses = null!;
    private bool _pitStart;
    private MakuPushSample[]? _replay;
    private int _tick;

    internal void Initialize(MakuPushWalk walk, MakuPushCapture capture, LinkWalkSprite link,
        Texture2D puzzle, Texture2D entrance, bool check, bool pitStart)
    {
        (_walk, _capture, _puzzle, _entrance) = (walk, capture, puzzle, entrance);
        _pitStart = pitStart;
        _pitPoses = Enumerable.Range(0, 3)
            .Select(frame => Texture(link.RenderFallRgba(frame), LinkWalkSprite.Size, Image.Format.Rgba8)).ToArray();
        _replay = check ? capture.Traces[0] : null;
        _pose = new LinkWalkPose(link, direction: 1);
        _patches = capture.PatchesRgb.Select(bytes => Texture(bytes, MakuPushCapture.PatchSize, Image.Format.Rgb8)).ToArray();
        _actors = capture.ActorsRgba.Select(bytes => Texture(bytes, MakuPushCapture.ActorSize, Image.Format.Rgba8)).ToArray();
        _link = new Texture2D[8, link.FrameCount];
        for (var sequence = 0; sequence < 8; sequence++)
        for (var frame = 0; frame < link.FrameCount; frame++)
            _link[sequence, frame] = Texture(link.RenderRgba(sequence % 4, frame, pushing: sequence >= 4),
                LinkWalkSprite.Size, Image.Format.Rgba8);
    }

    private static Texture2D Texture(byte[] bytes, int size, Image.Format format)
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
                Fail("The Maku Road push proof requires 60 Hz simulation ticks.");
                return;
            }

            var keys = _tick < _replay.Length ? _replay[_tick].Keys : DPad.None;
            foreach (var (action, button) in Directions)
                if ((keys & button) != 0)
                    Input.ActionPress(action);
                else
                    Input.ActionRelease(action);
        }

        var buttons = DPad.None;
        foreach (var (action, button) in Directions)
            if (Input.IsActionPressed(action))
                buttons |= button;

        var wasMoving = _walk.BlockPosition is not null;
        var hadStairs = _walk.StairsVisible;
        var hadArrived = _walk.InRewardRoom;
        var previousPitPhase = _walk.Pit.Phase;
        _walk.Tick(buttons);
        if (_walk.Pit.Phase != previousPitPhase)
            GD.Print($"MAKU_PIT phase={_walk.Pit.Phase} x=${_walk.Position.X:X4} y=${_walk.Position.Y:X4} health={_walk.Vitality.Health}");
        _pose.Tick(_walk.Angle, scrolling: false, buttons, _walk.InRewardRoom ? (byte)0 : _walk.AdjacentWalls);
        _pose.SetFacing(_walk.Facing);
        if (!wasMoving && _walk.BlockPosition is not null)
            GD.Print("MAKU_PUSH sliding");
        if (!hadStairs && _walk.StairsVisible)
            GD.Print($"MAKU_PUSH stairs tile=${_walk.StairMetatile:X2} flag=${_walk.RoomFlags:X2}");
        if (!hadArrived && _walk.InRewardRoom)
            GD.Print($"MAKU_PUSH arrived room=${_walk.Room:X4} x=${_walk.Position.X >> 8:X2} y=${_walk.Position.Y >> 8:X2}");
        QueueRedraw();

        if (_replay is null)
            return;

        if (_tick < _replay.Length)
        {
            var sample = _replay[_tick++];
            if (sample.Link != _walk.Position || sample.Block != _walk.BlockPosition ||
                sample.RoomFlags != _walk.RoomFlags || sample.EnemyGate != _walk.EnemyGate ||
                sample.Puff != (_walk.PuffFrame is not null) || sample.Stair != _walk.StairMetatile ||
                sample.DescentRequested != _walk.DescentRequested)
                Fail($"The original push and stair trace differed at tick {_tick - 1}.");
            return;
        }

        if (++_tick == _replay.Length + 2)
        {
            if (_walk.Room != _capture.ArrivalRoom || _walk.Position != _capture.ArrivalPosition ||
                _walk.Facing != _capture.ArrivalFacing)
            {
                Fail("The original stairs did not land at the verified reward-room entrance.");
                return;
            }
            GD.Print($"MAKU_PUSH_OK Ages $0409 → $0605 ticks={_tick}");
            GetTree().Quit();
        }
    }

    private void Fail(string message)
    {
        GD.PushError(message);
        GetTree().Quit(1);
    }

    public override void _Draw()
    {
        var viewport = new Rect2(0, 0, RoomBackground.Width, RoomBackground.Height);
        var camera = new Vector2(_walk.Camera.X, _walk.Camera.Y);
        DrawTextureRectRegion(_walk.InRewardRoom ? _entrance : _puzzle, viewport, new Rect2(camera, viewport.Size));
        if (!_walk.InRewardRoom)
        {
            if (_walk.SourceFloored)
                DrawPatch(0, MakuPushWalk.SourceTile);
            if (_walk.BlockPlaced)
                DrawPatch(1, MakuPushWalk.DestinationTile);
            if (_walk.StairsVisible)
                DrawPatch(2, MakuPushWalk.StairTile);
            if (_walk.BlockPosition is { } block)
                DrawSprite(_actors[0], block, MakuPushCapture.ActorSize / 2);
            if (_walk.PuffFrame is { } puff)
                DrawSprite(_actors[1 + puff], new(0xa800, 0x1800), MakuPushCapture.ActorSize / 2);
        }
        if (_walk.Pit.Phase != PitPhase.Hidden)
        {
            var link = _walk.Pit.Phase == PitPhase.Falling ? _pitPoses[_walk.Pit.FallFrame]
                : _link[(_pose.Pushing ? 4 : 0) + _pose.Direction, _pose.Frame];
            DrawSprite(link, _walk.Position, LinkWalkSprite.Anchor);
        }

        var label = _walk.InRewardRoom ? "Ages • Reward chamber entrance • $0605" : "Ages • Maku Road • $0409";
        var hint = _walk.InRewardRoom ? "Descended to the original landing"
            : _walk.Pit.ControlsLocked ? $"Ordinary pit • {_walk.Pit.Phase} • health {_walk.Vitality.Health}/12"
            : _pitStart ? $"Ordinary pits • health {_walk.Vitality.Health}/12"
            : _walk.StairsVisible ? "Stairs open • walk north onto them"
            : _walk.SourceFloored ? "Block moved • wait for the stairs"
            : "Hold Right against the block";
        DrawString(ThemeDB.FallbackFont, new Vector2(0, -8), label, fontSize: 10);
        DrawString(ThemeDB.FallbackFont, new Vector2(0, 143), hint, fontSize: 10);

        void DrawPatch(int frame, int tile)
            => DrawClipped(_patches[frame], new Vector2((tile & 15) * 16, (tile >> 4) * 16) - camera);

        void DrawSprite(Texture2D texture, WalkingPosition position, int anchor)
            => DrawClipped(texture, new Vector2(position.X >> 8, position.Y >> 8) - camera - Vector2.One * anchor);

        void DrawClipped(Texture2D texture, Vector2 topLeft)
        {
            var visible = new Rect2(topLeft, texture.GetSize()).Intersection(viewport);
            if (visible.HasArea())
                DrawTextureRectRegion(texture, visible, new Rect2(visible.Position - topLeft, visible.Size));
        }
    }
}
