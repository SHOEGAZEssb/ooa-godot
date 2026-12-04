using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D[] _cartPoses = [];

    internal void EnableImportedMinecarts(DungeonStaticObjects placements, MinecartRules rules, ActorMotion actors, Stream? artwork)
    {
        _walk.EnableMinecarts(placements, rules, actors, room => _admit(room.Address)?.Layout);
        if (artwork is null)
            return;
        Span<byte> header = stackalloc byte[6];
        artwork.ReadExactly(header);
        if (!header[..5].SequenceEqual("ORMV\x02"u8) || header[5] != (byte)_game)
            throw new InvalidDataException("Invalid minecart artwork.");
        const int size = 40;
        _cartPoses = new Texture2D[5];
        for (var index = 0; index < _cartPoses.Length; index++)
        {
            var pixels = new byte[size * size * 4];
            artwork.ReadExactly(pixels);
            _cartPoses[index] = Texture(pixels, size);
        }
        if (artwork.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the minecart artwork.");
    }

    private void ObserveMinecart(MinecartPhase before)
    {
        if (_walk.ActiveMinecart is not { } cart || cart.Phase == before)
            return;
        if (cart.Phase == MinecartPhase.Boarding)
            GD.Print($"LOGICAL_ROOM_CART_BOARD {_game} {_walk.Room.Address} frame={_walk.Frame}");
        else if (cart.Phase == MinecartPhase.Riding)
            GD.Print($"LOGICAL_ROOM_CART_RIDE {_game} {_walk.Room.Address} frame={_walk.Frame} facing={cart.Direction}");
        else if (cart.Phase == MinecartPhase.Dismounting)
            GD.Print($"LOGICAL_ROOM_CART_DISMOUNT {_game} {_walk.Room.Address} frame={_walk.Frame}");
    }

    private void DrawParkedMinecarts(Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (_cartPoses.Length == 0 || _walk.Scrolling is not null)
            return;
        foreach (var cart in _walk.Minecarts)
        {
            if (cart.Phase == MinecartPhase.Riding)
                continue;
            var at = origin + new Vector2(cart.Position.X >> 8, cart.Position.Y >> 8);
            draw(_cartPoses[0], at - _cartPoses[0].GetSize() / 2);
        }
    }

    private bool DrawRiddenMinecart(Vector2 at, Action<Texture2D, Vector2> draw)
    {
        if (_cartPoses.Length == 0 || _walk.ActiveMinecart is not { Phase: MinecartPhase.Riding } rider)
            return false;
        var art = _cartPoses[1 + rider.Direction];
        draw(art, at - art.GetSize() / 2);
        return true;
    }
}
