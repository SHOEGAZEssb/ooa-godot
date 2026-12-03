using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Movement probe assembled from a logical layout, atlas, and metatile properties.</summary>
public partial class LogicalRoomWalkPreview : Node2D
{
    private static readonly (StringName Action, DPad Button)[] Directions =
    [
        ("ui_right", DPad.Right), ("ui_left", DPad.Left), ("ui_up", DPad.Up), ("ui_down", DPad.Down),
    ];

    private Game _game;
    private LayoutAddress _logical;
    private bool _outdoors;
    private GroundWalking _walking = null!;
    private RoomCollision _collision = null!;
    private RoomTerrain _terrain = null!;
    private WalkingPosition _position;
    private RoomCamera _camera;
    private LinkWalkPose _pose = null!;
    private Texture2D[,] _link = null!;
    private Texture2D _background = null!;
    private bool _moved;

    internal void Initialize(Game game, LayoutAddress logical, RoomTilesetSelection selection, RoomLayout layout,
        Texture2D background, MetatileProperties tiles, GroundWalking walking, LinkWalkSprite link)
    {
        if ((selection.Tileset.Flags & 0x20) != 0 || (game == Game.Ages && (selection.Tileset.Flags & 0x40) != 0))
            throw new InvalidOperationException("This ground-walking preview does not run sidescrolling or underwater rooms.");
        var large = logical.Group >= 4;
        if (layout.IsLarge != large)
            throw new InvalidOperationException("This preview requires a layout matching the native logical room size.");
        (_game, _logical, _walking, _background) = (game, logical, walking, background);
        _outdoors = (selection.Tileset.Flags & 1) != 0;
        (_collision, _terrain) = tiles.Compose(layout, large);
        _position = FindStart(layout);
        _camera = RoomCamera.CenterAt(_position, _background.GetWidth(), _background.GetHeight());
        _link = new Texture2D[4, link.FrameCount];
        for (var direction = 0; direction < 4; direction++)
        for (var frame = 0; frame < link.FrameCount; frame++)
        {
            using var image = Image.CreateFromData(LinkWalkSprite.Size, LinkWalkSprite.Size, false,
                Image.Format.Rgba8, link.RenderRgba(direction, frame));
            _link[direction, frame] = ImageTexture.CreateFromImage(image);
        }
        _pose = new LinkWalkPose(link, 2);
        GD.Print($"LOGICAL_ROOM_WALK_OK {game} {logical} x={_position.X:x4} y={_position.Y:x4}");
    }

    private WalkingPosition FindStart(RoomLayout layout)
    {
        var centerX = layout.Width / 2;
        var centerY = layout.Height / 2;
        var best = int.MaxValue;
        var start = default(WalkingPosition);
        for (var y = 1; y < layout.Height - 1; y++)
        for (var x = 1; x < layout.Width - 1; x++)
        {
            var tile = y * 16 + x;
            var distance = Math.Abs(centerX - x) + Math.Abs(centerY - y);
            if (distance >= best || _collision.Tiles[tile] != 0 || _terrain.Types[tile] != 0)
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
        var angle = _walking.AngleFor(buttons);
        var move = _walking.MoveInRoom(_logical.Index, _logical.Group >= 4, _outdoors, _collision.Tiles,
            _position, angle, out var walls, _terrain);
        if (move.Request is null && move.Position != _position)
        {
            _position = move.Position;
            if (!_moved)
            {
                _moved = true;
                GD.Print($"LOGICAL_ROOM_MOVE_OK {_game} {_logical} x={_position.X:x4} y={_position.Y:x4}");
            }
        }
        _pose.Tick(angle, false, buttons, walls);
        _camera = _camera.Follow(_position, _background.GetWidth(), _background.GetHeight());
        QueueRedraw();
    }

    public override void _Draw()
    {
        var view = new Rect2(0, 0, RoomBackground.Width, RoomBackground.Height);
        var camera = new Vector2(_camera.X, _camera.Y);
        DrawTextureRectRegion(_background, view, new Rect2(camera, view.Size));
        var sprite = _link[_pose.Direction, _pose.Frame];
        var at = new Vector2(_position.X >> 8, _position.Y >> 8) - camera - sprite.GetSize() / 2;
        var clip = view.Intersection(new Rect2(at, sprite.GetSize()));
        if (clip.HasArea())
            DrawTextureRectRegion(sprite, clip, new Rect2(clip.Position - at, clip.Size));
        DrawString(ThemeDB.FallbackFont, new Vector2(0, -8), $"{_game} {_logical} • shared room walk", fontSize: 12);
        DrawString(ThemeDB.FallbackFont, new Vector2(0, view.Size.Y + 15), "Arrow keys / D-pad • movement preview", fontSize: 10);
    }
}
