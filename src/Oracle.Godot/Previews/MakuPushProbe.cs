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

    private StairPuzzleWalk _walk = null!;
    private int _drawDestination;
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
    private int _frame;
    private SideRoomRewardRoute? _route;
    private RewardRoomArtwork? _rewardArt;
    private static readonly DPad[] RewardReplay = Expand(
        (DPad.Down, 113), (DPad.Right, 64), (DPad.Up, 48), (DPad.Right, 20),
        (DPad.None, 224),
        (DPad.Left, 20), (DPad.Down, 48), (DPad.Left, 64), (DPad.Up, 116), (DPad.None, 18));
    private bool _checkRoute;

    private static DPad[] Expand(params (DPad Buttons, int Ticks)[] input)
        => input.SelectMany(part => Enumerable.Repeat(part.Buttons, part.Ticks)).ToArray();

    internal void Connect(SideRoomRewardRoute route, RupeeRewardCapture item, bool checkRoute)
    {
        _route = route;
        _checkRoute = checkRoute;
        _rewardArt = new RewardRoomArtwork(item, route.Reward.Text);
        MakuRupeeProbe.Bind(MakuRupeeProbe.Confirm, Key.Z);
        MakuRupeeProbe.Bind(MakuRupeeProbe.Back, Key.X);
    }

    internal void Initialize(StairPuzzleWalk walk, int drawDestination, MakuPushCapture capture, LinkWalkSprite link,
        Texture2D puzzle, Texture2D entrance, bool check, bool pitStart)
    {
        (_walk, _capture, _puzzle, _entrance) = (walk, capture, puzzle, entrance);
        _drawDestination = drawDestination;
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

            var afterDescent = _tick - _replay.Length - 2;
            var keys = _tick < _replay.Length ? _replay[_tick].Keys
                : _checkRoute && (uint)afterDescent < RewardReplay.Length ? RewardReplay[afterDescent] : DPad.None;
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
        _frame++;
        if (_route is { } route)
        {
            var wasOpen = route.Reward.Text.IsOpen;
            var oldReturns = route.ReturnedToPuzzle;
            route.Tick(buttons, Input.IsActionJustPressed(MakuRupeeProbe.Confirm) ||
                Input.IsActionJustPressed(MakuRupeeProbe.Back) || (_checkRoute && route.Reward.Text.AwaitsInput),
                Directions.Any(pair => Input.IsActionJustPressed(pair.Action)), _frame);
            _walk = route.Puzzle;
            if (!wasOpen && route.Reward.Text.IsOpen)
                GD.Print($"MAKU_ROUTE reward={route.Reward.Walk.Reward.Rupees} flags=${route.Reward.Walk.Reward.RoomFlags:X2}");
            if (oldReturns != route.ReturnedToPuzzle)
                GD.Print($"MAKU_ROUTE returned room=$0409 x=${_walk.Position.X:X4} y=${_walk.Position.Y:X4}");
        }
        else
            _walk.Tick(buttons);
        if (_walk.Pit.Phase != previousPitPhase)
            GD.Print($"MAKU_PIT phase={_walk.Pit.Phase} x=${_walk.Position.X:X4} y=${_walk.Position.Y:X4} health={_walk.Vitality.Health}");
        if (_route?.InRewardRoom == true)
        {
            var chamber = _route.Reward.Walk;
            var leaving = _route.WalkOffUpdates != 0;
            _pose.Tick(leaving ? (byte)0 : chamber.Angle, scrolling: _route.Reward.Text.IsOpen);
            _pose.SetFacing(leaving ? 0 : chamber.Movement.Facing);
        }
        else
        {
            _pose.Tick(_walk.Angle, scrolling: false, buttons, _walk.InRewardRoom ? (byte)0 : _walk.AdjacentWalls);
            _pose.SetFacing(_walk.Facing);
        }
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
            if (!_checkRoute)
                GetTree().Quit();
        }

        if (!_checkRoute || _route is null)
            return;
        var rewardTick = _tick - _replay.Length - 2;
        if (rewardTick == 245 && (!_route.Reward.Text.IsOpen || _route.Reward.Walk.Reward.RoomFlags != 0x20 ||
            _route.Position != new WalkingPosition(0x7c00, 0x4900)))
        {
            Fail("The connected pickup did not start native dialogue.");
            return;
        }
        if (rewardTick != RewardReplay.Length)
            return;
        if (_route.ReturnedToPuzzle != 1 || _route.Position != new WalkingPosition(0xa800, 0x1800) ||
            _route.Reward.Walk.Reward.Rupees != 30 || _route.Reward.TextTicks != 224 || _route.Puzzle.StairMetatile != 0x45)
        {
            Fail("The reward room did not return to the open stair with the original amount and dialogue duration.");
            return;
        }
        GD.Print($"MAKU_ROUTE_OK Ages $0409 → $0605 → $0409 ticks={_tick} wallet=30");
        GetTree().Quit();
    }

    private void Fail(string message)
    {
        GD.PushError(message);
        GetTree().Quit(1);
    }

    public override void _Draw()
    {
        var viewport = new Rect2(0, 0, RoomBackground.Width, RoomBackground.Height);
        var chamber = _route?.InRewardRoom == true ? _route.Reward.Walk : null;
        var view = chamber?.Camera ?? _walk.Camera;
        var camera = new Vector2(view.X, view.Y);
        DrawTextureRectRegion(_walk.InRewardRoom ? _entrance : _puzzle, viewport, new Rect2(camera, viewport.Size));
        if (!_walk.InRewardRoom)
        {
            if (_walk.SourceFloored)
                DrawPatch(0, _walk.SourceTile);
            if (_walk.BlockPlaced)
                DrawPatch(1, _drawDestination);
            if (_walk.StairsVisible)
                DrawPatch(2, _walk.StairTile);
            if (_walk.BlockPosition is { } block)
                DrawSprite(_actors[0], block, MakuPushCapture.ActorSize / 2);
            if (_walk.PuffFrame is { } puff)
                DrawSprite(_actors[1 + puff], _walk.StairPosition, MakuPushCapture.ActorSize / 2);
        }
        if (chamber is not null)
            _rewardArt!.DrawReward(this, chamber.Reward, viewport, camera);
        if (_walk.Pit.Phase != PitPhase.Hidden)
        {
            var link = _walk.Pit.Phase == PitPhase.Falling ? _pitPoses[_walk.Pit.FallFrame]
                : _link[(_pose.Pushing ? 4 : 0) + _pose.Direction, _pose.Frame];
            DrawSprite(link, _route?.Position ?? _walk.Position, LinkWalkSprite.Anchor);
        }

        var label = _walk.InRewardRoom ? "Ages • Reward chamber entrance • $0605" : "Ages • Maku Road • $0409";
        if (chamber is not null)
            _rewardArt!.DrawText(this);
        var hint = chamber is not null
            ? (_route!.Reward.Text.IsOpen ? (_route.Reward.Text.AwaitsInput ? "Z / X to continue" : "")
                : $"Arrows to climb and walk • {chamber.Reward.Rupees} Rupees")
            : _walk.InRewardRoom ? "Descended to the original landing"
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
