using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private sealed record SpriteVisit(Vector2 Offset, Texture2D[] Poses, RoomSpriteAnimation Animation);

    private readonly Dictionary<LayoutAddress, SpriteVisit?> _roomSprites = [];
    private SpriteVisit? _roomSprite;
    private Func<LayoutAddress, RoomSpriteArtwork?>? _loadRoomSprite;
    private LayoutAddress? _spriteRoom;

    internal void EnableRoomSprite(Func<LayoutAddress, RoomSpriteArtwork?> load)
    {
        _loadRoomSprite = load;
        TickRoomSprite();
    }

    private void TickRoomSprite()
    {
        if (_loadRoomSprite is not { } load)
            return;
        var address = _walk.Room.Address;
        if (_spriteRoom != address)
        {
            _roomSprite?.Animation.Tick(admitted: false);
            if (!_roomSprites.TryGetValue(address, out _roomSprite))
            {
                _roomSprite = load(address) is { } art
                    ? new(new(art.Left, art.Top), art.Poses.Select(pixels => Texture(art, pixels)).ToArray(), art.CreateAnimation())
                    : null;
                _roomSprites.Add(address, _roomSprite);
            }
            _spriteRoom = address;
            GD.Print($"LOGICAL_ROOM_SPRITE {address} visible={_roomSprite is not null}");
        }

        _roomSprite?.Animation.Tick(admitted: true);

        static Texture2D Texture(RoomSpriteArtwork art, byte[] pixels)
        {
            using var image = Image.CreateFromData(art.Width, art.Height, false, Image.Format.Rgba8, pixels);
            return ImageTexture.CreateFromImage(image);
        }
    }
}
