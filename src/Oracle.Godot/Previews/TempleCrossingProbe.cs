using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Controllable three-room preview and its optional input-driven smoke test.</summary>
public partial class TempleCrossingProbe : Node2D
{
    private static readonly (StringName Action, DPad Button)[] Directions =
    [
        ("ui_right", DPad.Right), ("ui_left", DPad.Left),
        ("ui_up", DPad.Up), ("ui_down", DPad.Down),
    ];

    private TempleRemainsFixture _walk = null!;
    private IReadOnlyDictionary<byte, Texture2D> _backgrounds = null!;
    private LinkWalkPose _pose = null!;
    private Texture2D[,] _poses = null!;
    private Texture2D[] _pitPoses = null!;
    private Texture2D[,] _swordPoses = null!;
    private LinkSwordArtwork _sword = null!;
    private bool _duelFixture;
    private bool _defeatFixture;
    private readonly RoomKillHistory _roomKills = new();
    private int _frameCounter;
    private Texture2D[,] _puffPoses = null!;
    private SwordImpact _lastImpact;
    private int _impactTicks;
    private DarknutCapture _actors = null!;
    private Texture2D[,] _darknutPoses = null!;
    private DarknutPatrol? _darknut;
    private RoomCollision _southCollision = null!;
    private bool _reportedPatrol;
    private bool _replay;
    private bool _check;
    private bool _southReplay;
    private int _ticks;

    internal void Initialize(TempleRemainsFixture walk, IReadOnlyDictionary<byte, Texture2D> backgrounds,
        LinkWalkSprite sprite, LinkSwordArtwork sword, DarknutCapture actors, DeathPuffArtwork puff, RoomCollision southCollision,
        bool replay, bool check, bool southReplay, bool duelFixture, bool defeatFixture)
    {
        (_walk, _backgrounds, _replay, _check, _southReplay) = (walk, backgrounds, replay, check, southReplay);
        _actors = actors;
        _sword = sword;
        _duelFixture = duelFixture;
        _defeatFixture = defeatFixture;
        _puffPoses = new Texture2D[DeathPuffArtwork.FrameCount, 2];
        for (var frame = 0; frame < DeathPuffArtwork.FrameCount; frame++)
        for (var palette = 0; palette < 2; palette++)
            _puffPoses[frame, palette] = PoseTexture(puff.RenderRgba(frame, palette), DeathPuffArtwork.Size);
        if (!InputMap.HasAction("sword_tap"))
        {
            InputMap.AddAction("sword_tap");
            InputMap.ActionAddEvent("sword_tap", new InputEventKey { PhysicalKeycode = Key.Z });
            InputMap.ActionAddEvent("sword_tap", new InputEventJoypadButton { ButtonIndex = JoyButton.A });
        }
        _swordPoses = new Texture2D[4, 4];
        for (var direction = 0; direction < 4; direction++)
        for (var phase = 0; phase < 4; phase++)
            _swordPoses[direction, phase] = PoseTexture(sword.RenderRgba(direction, phase), LinkSwordArtwork.Size);
        _southCollision = southCollision;
        _darknutPoses = new Texture2D[4, 2];
        for (var direction = 0; direction < 4; direction++)
        for (var frame = 0; frame < 2; frame++)
            _darknutPoses[direction, frame] = PoseTexture(actors.RenderRgba(direction, frame), DarknutCapture.Size);
        _pose = new LinkWalkPose(sprite, direction: 1);
        _poses = new Texture2D[8, sprite.FrameCount];
        for (var sequence = 0; sequence < 8; sequence++)
        for (var frame = 0; frame < sprite.FrameCount; frame++)
            _poses[sequence, frame] = PoseTexture(sprite.RenderRgba(sequence % 4, frame, pushing: sequence >= 4));

        _pitPoses = new Texture2D[3];
        for (var frame = 0; frame < _pitPoses.Length; frame++)
            _pitPoses[frame] = PoseTexture(sprite.RenderFallRgba(frame));
    }

    private static Texture2D PoseTexture(byte[] pixels, int size = LinkWalkSprite.Size)
    {
        using var image = Image.CreateFromData(size, size,
            false, Image.Format.Rgba8, pixels);
        return ImageTexture.CreateFromImage(image);
    }

    public override void _PhysicsProcess(double delta)
    {
        if ((_replay && _walk.CompletedCrossings == 2) || (_walk.Vitality.Health == 0 && _walk.Pit.Phase == PitPhase.None))
            return;
        var expectedTicks = _southReplay ? 209 : 103;
        if ((_replay && ++_ticks > expectedTicks) || Math.Abs(delta - 1.0 / 60) > 0.000001)
        {
            GD.PushError("The timed round trip did not finish in the expected number of 60 Hz ticks.");
            GetTree().Quit(1);
            return;
        }

        if (_replay)
        {
            var next = (_walk.Scrolling.HasValue, _southReplay, _walk.Room) switch
            {
                (true, _, _) => DPad.None,
                (false, true, TempleRemainsFixture.WestRoom) => _ticks <= 46 ? DPad.Left : DPad.Down,
                (false, true, _) => DPad.Up,
                (false, false, TempleRemainsFixture.WestRoom) => DPad.Right,
                _ => DPad.Left,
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

        var crossings = _walk.CompletedCrossings;
        var wasScrolling = _walk.Scrolling.HasValue;
        var previousPitPhase = _walk.Pit.Phase;
        var wasPushing = _pose.Pushing;
        var wasOnStairs = _walk.OnStairs;
        var wasSwinging = _walk.Sword.Active;
        _walk.Tick(buttons, Input.IsActionPressed("sword_tap"));
        if (!wasSwinging && _walk.Sword.Active)
            GD.Print($"TEMPLE_SWING facing={_walk.Facing} x=${_walk.Position.X:x4} y=${_walk.Position.Y:x4}");
        if (_walk.Pit.Phase == PitPhase.Recovering)
            _pose.Reset(_walk.Facing);
        else
            _pose.Tick(_walk.PoseAngle, _walk.ControlsLocked, _walk.Sword.Active ? DPad.None : buttons, _walk.AdjacentWalls);
        _pose.SetFacing(_walk.Facing);
        if (!wasScrolling && _walk.Scrolling is { } departure)
            GD.Print($"TEMPLE_DEPART room=$00{_walk.Room:x2} edge={departure}");
        if (_walk.Pit.Phase != previousPitPhase)
            GD.Print($"TEMPLE_PIT phase={_walk.Pit.Phase} x=${_walk.Position.X:x4} y=${_walk.Position.Y:x4} health={_walk.Vitality.Health}");
        if (wasOnStairs != _walk.OnStairs)
            GD.Print($"TEMPLE_STAIRS on={_walk.OnStairs} x=${_walk.Position.X:x4} y=${_walk.Position.Y:x4}");
        if (wasPushing != _pose.Pushing)
            GD.Print($"TEMPLE_PUSH pushing={_pose.Pushing} x=${_walk.Position.X:x4} y=${_walk.Position.Y:x4}");
        if (_walk.CompletedCrossings != crossings)
        {
            GD.Print($"TEMPLE_ARRIVAL room=$00{_walk.Room:x2} crossings={_walk.CompletedCrossings}");
        }
        _walk.UpdateWeapon();
        _frameCounter++;
        TickRoomActor();
        if (_impactTicks > 0)
            _impactTicks--;
        var impact = _darknut is null ? SwordImpact.None : _walk.ResolveSword(_sword, _darknut);
        if (impact != SwordImpact.None)
        {
            _lastImpact = _impactTicks > 0 ? _lastImpact | impact : impact;
            _impactTicks = 32;
            GD.Print($"TEMPLE_DUEL impact={impact} enemyHealth={_darknut?.Health}");
        }
        if (!_duelFixture && _darknut is not null && _walk.ApplyEnemyContact(_darknut, impact) is { } hit)
            GD.Print($"TEMPLE_HIT source={hit} health={_walk.Vitality.Health} angle={_walk.Vitality.KnockbackAngle}");
        QueueRedraw();

        if (!_replay || _walk.CompletedCrossings != 2)
            return;

        var expectedPosition = _southReplay ? new WalkingPosition(0x6880, 0x7600) : new WalkingPosition(0x9780, 0x3880);
        if (_ticks != expectedTicks || _walk.Room != TempleRemainsFixture.WestRoom || _walk.Position != expectedPosition ||
            (_southReplay ? _pose.Direction != 0 : _pose.Direction != 3 || _pose.Frame != 2))
        {
            GD.PushError("The round trip did not finish at the expected arrival position and pose.");
            GetTree().Quit(1);
            return;
        }

        var middleRoom = _southReplay ? TempleRemainsFixture.SouthRoom : TempleRemainsFixture.EastRoom;
        GD.Print($"ROUND_TRIP_OK Seasons $0014 → $00{middleRoom:x2} → $0014 ticks={_ticks} x=${_walk.Position.X:x4} y=${_walk.Position.Y:x4} link={_pose.Direction}:{_pose.Frame}");
        if (_check)
            GetTree().Quit();
    }

    private void TickRoomActor()
    {
        if (!_walk.Scrolling.HasValue)
            _roomKills.Visit(_walk.Room);

        if (_actors.VisibleIn(_walk.Room, Season.Spring, _walk.Scrolling.HasValue) is not { } actor)
        {
            _darknut = null;
            return;
        }

        if (_darknut is null)
        {
            if (_roomKills.WasKilled(_walk.Room, actor.Placement))
                return;
            if (_duelFixture)
                actor = actor with { X = 0x40 };
            _darknut = _defeatFixture ? _actors.CreateDefeatFixture(actor, _southCollision)
                : _actors.CreatePatrol(actor, _southCollision, seed: _duelFixture ? (ushort)8 : (ushort)0x1234);
            _reportedPatrol = false;
            GD.Print($"TEMPLE_ACTOR room=$00{_walk.Room:x2} id=${actor.Id:x2} slot={actor.Slot} x=${actor.X:x2} y=${actor.Y:x2}");
        }

        var before = _darknut.Position;
        if (_duelFixture && _darknut.State != 0)
            _darknut.TickRecoil();
        else
            _darknut.Tick(_walk.Position);
        if (_darknut.PuffAge == 0)
        {
            _roomKills.RecordKill(_walk.Room, actor.Placement);
            GD.Print($"TEMPLE_DEFEAT x=${_darknut.Position.X:x4} y=${_darknut.Position.Y:x4}");
        }
        if (!_reportedPatrol && before != _darknut.Position)
        {
            _reportedPatrol = true;
            GD.Print($"TEMPLE_PATROL x=${_darknut.Position.X:x4} y=${_darknut.Position.Y:x4}");
        }
    }

    public override void _Draw()
    {
        const int width = RoomBackground.Width;
        const int height = RoomBackground.Height;
        var camera = new Vector2(_walk.CameraX, _walk.CameraY);
        var viewport = new Rect2(0, 0, width, height);
        foreach (var (room, texture) in _backgrounds)
        {
            var (x, y) = TempleRemainsFixture.Origin(room);
            var roomRect = new Rect2(new Vector2(x, y) - camera, viewport.Size);
            var clipped = viewport.Intersection(roomRect);
            if (clipped.HasArea())
                DrawTextureRectRegion(texture, clipped, new Rect2(clipped.Position - roomRect.Position, clipped.Size));
        }

        if (_darknut is { } enemy && (!enemy.Removed || enemy.PuffFrame.HasValue))
        {
            var (x, y) = TempleRemainsFixture.Origin(_walk.Room);
            var (enemyX, enemyY) = enemy.Position;
            var texture = enemy.PuffFrame is { } frame ? _puffPoses[frame, enemy.PuffPalette(_frameCounter)]
                : _darknutPoses[enemy.Direction, enemy.Frame];
            DrawClippedSprite(texture, new Vector2(x + (enemyX >> 8), y + (enemyY >> 8)) - camera,
                DarknutCapture.Anchor, viewport);
        }

        var pixel = new Vector2(_walk.WorldX, _walk.WorldY) - camera;
        var sprite = _walk.Pit.Phase == PitPhase.Falling ? _pitPoses[_walk.Pit.FallFrame]
            : _poses[(_pose.Pushing ? 4 : 0) + _pose.Direction, _pose.Frame];
        if (_walk.Sword.Active)
            DrawClippedSprite(_swordPoses[_walk.Facing, _walk.Sword.Phase], pixel, LinkSwordArtwork.Anchor, viewport);
        else if (_walk.Pit.Phase != PitPhase.Hidden)
            DrawClippedSprite(sprite, pixel, LinkWalkSprite.Anchor, viewport);

        var label = _walk.Scrolling is { } direction ? $"Crossing {direction.ToString().ToLowerInvariant()}"
            : _walk.Pit.Phase is PitPhase.BeginFall or PitPhase.Falling ? "Falling into the pit"
            : _walk.Pit.Phase is PitPhase.Hidden or PitPhase.Recovering ? "Returning to the room entrance"
            : _walk.Vitality.Health == 0 ? "Out of health • restart this preview"
            : _darknut is { Removed: true } ? "Darknut defeated"
            : _impactTicks > 0 && _lastImpact == (SwordImpact.Hit | SwordImpact.Clash) ? "Link landed a hit, then swords clashed"
            : _impactTicks > 0 && (_lastImpact & SwordImpact.Hit) != 0 ? "Link landed a sword hit"
            : _impactTicks > 0 && (_lastImpact & SwordImpact.Clash) != 0 ? "Swords clashed"
            : _walk.Vitality.Knockback > 0 ? "Hit by the Darknut"
            : _walk.Sword.Active ? "Level-one sword swing"
            : _pose.Pushing ? "Pushing against the wall"
            : _walk.OnStairs ? "Walking on the stairs"
            : _darknut is { State: 9 or 10 } ? "Darknut • pursuing Link"
            : _darknut is not null ? "Darknut • patrolling"
            : _walk.CompletedCrossings == 0 ? "Arrow keys / D-pad • Z to swing"
            : $"Crossings: {_walk.CompletedCrossings} • x=${_walk.Position.X:x4}, y=${_walk.Position.Y:x4}";
        DrawString(ThemeDB.FallbackFont, new Vector2(0, -8), $"Seasons • Temple Remains • $00{_walk.Room:x2}", fontSize: 12);
        DrawString(ThemeDB.FallbackFont, new Vector2(0, height + 15), label, fontSize: 10);
        var healthLabel = $"Link health {_walk.Vitality.Health}/12";
        if (_darknut is { } darknut)
            healthLabel += $"   Darknut health {darknut.Health}";
        DrawString(ThemeDB.FallbackFont, new Vector2(0, height + 29), healthLabel, fontSize: 9);
    }

    private void DrawClippedSprite(Texture2D sprite, Vector2 pixel, int anchor, Rect2 viewport)
    {
        var spriteRect = new Rect2(pixel - Vector2.One * anchor, sprite.GetSize());
        var visible = spriteRect.Intersection(viewport);
        if (visible.HasArea())
            DrawTextureRectRegion(sprite, visible, new Rect2(visible.Position - spriteRect.Position, visible.Size));
    }
}
