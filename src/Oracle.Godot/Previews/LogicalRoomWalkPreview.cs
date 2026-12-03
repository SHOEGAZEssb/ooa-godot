using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

internal sealed record LogicalRoomVisual(LogicalRoomGround Ground, RoomLayout Layout, Texture2D Background);

/// <summary>Movement and scroll probe assembled from logical layouts, atlases, and metatile properties.</summary>
public partial class LogicalRoomWalkPreview : Node2D
{
    private static readonly (StringName Action, DPad Button)[] Directions =
    [
        ("ui_right", DPad.Right), ("ui_left", DPad.Left), ("ui_up", DPad.Up), ("ui_down", DPad.Down),
    ];

    private Game _game;
    private LogicalRoomWalk _walk = null!;
    private Func<LayoutAddress, LogicalRoomVisual?> _admit = null!;
    private RoomCamera _camera;
    private LinkWalkPose _pose = null!;
    private Texture2D[,] _link = null!;
    private bool _moved;
    private readonly OracleRandom _roomRandom = new(0x715a);
    private Texture2D[] _keesePoses = [];


    internal void Initialize(Game game, LogicalRoomVisual initial, Func<LayoutAddress, LogicalRoomVisual?> admit,
        GroundWalking walking, OverworldEdges edges, WarpCatalog warps, LinkWalkSprite link, byte? spawnTile)
    {
        (_game, _admit) = (game, admit);
        var position = spawnTile is byte tile ? PositionAt(initial, tile) : FindStart(initial);
        _walk = new(walking, edges, warps, address => admit(address)?.Ground, initial.Ground, position);
        _camera = RoomCamera.CenterAt(position, initial.Background.GetWidth(), initial.Background.GetHeight());
        _link = new Texture2D[4, link.FrameCount];
        for (var direction = 0; direction < 4; direction++)
        for (var frame = 0; frame < link.FrameCount; frame++)
        {
            using var image = Image.CreateFromData(LinkWalkSprite.Size, LinkWalkSprite.Size, false,
                Image.Format.Rgba8, link.RenderRgba(direction, frame));
            _link[direction, frame] = ImageTexture.CreateFromImage(image);
        }
        _pose = new LinkWalkPose(link, 2);
        GD.Print($"LOGICAL_ROOM_WALK_OK {game} {initial.Ground.Address} x={position.X:x4} y={position.Y:x4}");
    }

    internal void EnableImportedActors(RoomObjectCatalog objects, ActorMotion motion, byte[][] poses, BodyContact body, byte mode)
    {
        _keesePoses = poses.Select(pixels =>
        {
            using var image = Image.CreateFromData(KeeseArtwork.Size, KeeseArtwork.Size, false, Image.Format.Rgba8, pixels);
            return (Texture2D)ImageTexture.CreateFromImage(image);
        }).ToArray();
        _walk.EnableEnemies((room, incoming) =>
        {
            var enemies = RoomEnemyActors.Admit(room.Address, objects.Select(room.Address.Group, room.Address.Index, mode),
                motion, room.Collision, _roomRandom, incoming);
            if (enemies.Keese is { } flock)
                GD.Print($"LOGICAL_ROOM_KEESE {_game} {room.Address} count={flock.Actors.Count}");
            return enemies;
        }, body, ScreenEdge.Up); // preview starts as if arriving from the south
    }

    private static WalkingPosition PositionAt(LogicalRoomVisual room, byte tile)
    {
        if ((tile & 15) >= room.Layout.Width || (tile >> 4) >= room.Layout.Height ||
            room.Ground.Collision.Tiles[tile] != 0 || room.Ground.Terrain.Types[tile] != 0)
            throw new ArgumentException("The selected start tile must be ordinary walkable ground.");
        return new((ushort)(((tile & 15) * 16 + 8) << 8), (ushort)(((tile >> 4) * 16 + 8) << 8));
    }

    private static WalkingPosition FindStart(LogicalRoomVisual room)
    {
        var centerX = room.Layout.Width / 2;
        var centerY = room.Layout.Height / 2;
        var best = int.MaxValue;
        var start = default(WalkingPosition);
        for (var y = 1; y < room.Layout.Height - 1; y++)
        for (var x = 1; x < room.Layout.Width - 1; x++)
        {
            var tile = y * 16 + x;
            var distance = Math.Abs(centerX - x) + Math.Abs(centerY - y);
            if (distance >= best || room.Ground.Collision.Tiles[tile] != 0 || room.Ground.Terrain.Types[tile] != 0)
                continue;
            best = distance;
            start = new((ushort)((x * 16 + 8) << 8), (ushort)((y * 16 + 8) << 8));
        }
        return best == int.MaxValue ? throw new InvalidOperationException("No ordinary ground for a preview spawn was found.") : start;
    }

    public override void _PhysicsProcess(double delta)
    {
        var buttons = DPad.None;
        foreach (var (action, mask) in Directions)
            if (Input.IsActionPressed(action))
                buttons |= mask;
        var room = _walk.Room.Address;
        var position = _walk.Position;
        var health = _walk.Vitality.Health;
        var incoming = _walk.Scrolling;
        var alreadyScrolling = incoming is not null;
        _walk.Tick(buttons);
        if (!alreadyScrolling && _walk.Scrolling is { } direction)
            GD.Print($"LOGICAL_ROOM_SCROLL {_game} {room} → {_walk.Destination} {direction}");
        if (room != _walk.Room.Address)
        {
            GD.Print($"LOGICAL_ROOM_ARRIVED {_game} {_walk.Room.Address} x={_walk.Position.X:x4} y={_walk.Position.Y:x4}");

        }
        if (_walk.Vitality.Health != health)
            GD.Print($"LOGICAL_ROOM_CONTACT {_game} health={_walk.Vitality.Health} recoil={_walk.Vitality.Knockback}");
        if (!_moved && _walk.Position != position)
        {
            _moved = true;
            GD.Print($"LOGICAL_ROOM_MOVE_OK {_game} {_walk.Room.Address} x={_walk.Position.X:x4} y={_walk.Position.Y:x4}");
        }

        _pose.Tick(_walk.PoseAngle, alreadyScrolling, buttons, _walk.AdjacentWalls);
        if (_walk.Scrolling is null && _admit(_walk.Room.Address) is { } current)
            _camera = _camera.Follow(_walk.Position, current.Background.GetWidth(), current.Background.GetHeight());
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_walk is null || _admit(_walk.Room.Address) is not { } current)
            return;
        var view = new Rect2(0, 0, RoomBackground.Width, RoomBackground.Height);
        var camera = new Vector2(_camera.X, _camera.Y);
        var sourceOrigin = Vector2.Zero;
        if (_walk.Scrolling is { } scroll && _walk.Destination is { } destination && _admit(destination) is { } target)
        {
            var offset = scroll switch
            {
                ScreenEdge.Up => new Vector2(0, -RoomBackground.Height),
                ScreenEdge.Right => new Vector2(RoomBackground.Width, 0),
                ScreenEdge.Down => new Vector2(0, RoomBackground.Height),
                ScreenEdge.Left => new Vector2(-RoomBackground.Width, 0),
                _ => Vector2.Zero,
            };
            sourceOrigin = new(-Math.Min(0, offset.X), -Math.Min(0, offset.Y));
            camera = new(_walk.ScrollFrame.CameraX, _walk.ScrollFrame.CameraY);
            DrawClipped(target.Background, sourceOrigin + offset - camera);
        }

        DrawClipped(current.Background, sourceOrigin - camera);
        if (_walk.Scrolling is null && _walk.Enemies?.Keese is { } flock)
            foreach (var actor in flock.Actors)
                if (actor.Visible)
                {
                    var pixel = new Vector2(actor.Position.X >> 8, actor.Position.Y >> 8) - camera;
                    var bat = _keesePoses[actor.Pose];
                    DrawClipped(bat, pixel - bat.GetSize() / 2);
                }

        var sprite = _link[_pose.Direction, _pose.Frame];
        var (x, y) = SmallRoomScroll.PixelPosition(_walk.Position, _walk.Scrolling);
        var position = new Vector2(x, y);
        DrawClipped(sprite, sourceOrigin + position - camera - sprite.GetSize() / 2);
        DrawString(ThemeDB.FallbackFont, new Vector2(0, -8), $"{_game} {_walk.Room.Address} • shared room walk", fontSize: 12);
        var label = _walk.Enemies?.Keese is not null ? $"Arrow keys / D-pad • health {_walk.Vitality.Health}/12" : "Arrow keys / D-pad • movement preview";
        DrawString(ThemeDB.FallbackFont, new Vector2(0, view.Size.Y + 15), label, fontSize: 10);

        void DrawClipped(Texture2D texture, Vector2 at)
        {
            var clip = view.Intersection(new Rect2(at, texture.GetSize()));
            if (clip.HasArea())
                DrawTextureRectRegion(texture, clip, new Rect2(clip.Position - at, clip.Size));
        }
    }
}
