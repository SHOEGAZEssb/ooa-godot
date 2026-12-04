using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D[] _boomerangPoses = [];

    internal void EnableImportedBoomerang(BoomerangRules rules, ActorMotion actors, ProjectileTerrainRules terrain,
        BoomerangArtwork? artwork)
    {
        _walk.EnableBoomerang(rules, actors, terrain, room => _admit(room.Address) is { } visual
            ? new(visual.Layout, visual.CollisionIndex) : null);
        if (artwork is not null)
            _boomerangPoses = Enumerable.Range(0, artwork.Frames)
                .Select(frame => Texture(artwork.Pose(frame), BoomerangArtwork.Size)).ToArray();
    }

    internal void EquipFixtureBoomerang() => _walk.Inventory.Grant(InventoryItem.Boomerang, 1);

    private void ObserveBoomerang(byte oldState)
    {
        if (_walk.Boomerang is not { } item || oldState == item.State)
            return;
        var marker = item.State switch { 1 => "THROW", 2 => "RETURN", 4 => "CATCH", _ => null };
        if (marker is not null)
            GD.Print($"LOGICAL_ROOM_BOOMERANG_{marker} {_game} {_walk.Room.Address} angle={item.Angle:x2} frame={_walk.Frame}");
    }

    private void DrawBoomerang(Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (_walk.Scrolling is not null || _walk.Boomerang is not { Visible: true } item || _boomerangPoses.Length == 0)
            return;
        var art = _boomerangPoses[item.AnimationTick % _boomerangPoses.Length];
        var point = origin + new Vector2(item.Position.X >> 8, item.Position.Y >> 8);
        draw(art, point - art.GetSize() / 2);
    }
}
