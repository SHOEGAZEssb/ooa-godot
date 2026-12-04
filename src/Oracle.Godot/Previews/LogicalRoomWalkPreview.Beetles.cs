using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D[] _beetlePoses = [];
    private bool _observedBeetleFlip;

    private void ObserveBeetles()
    {
        if (!_observedBeetleFlip && _walk.Enemies is { } enemies && enemies.Beetles.Any(beetle => beetle.Flipped))
        {
            _observedBeetleFlip = true;
            GD.Print($"LOGICAL_ROOM_BEETLE_FLIP {_game} {_walk.Room.Address} frame={_walk.Frame} health={_walk.Vitality.Health}");
        }
    }

    private void DrawBeetles(Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (_walk.Scrolling is not null || _walk.Enemies is not { } enemies || _beetlePoses.Length == 0)
            return;
        foreach (var actor in enemies.Beetles)
            if (actor.Visible)
            {
                var art = _beetlePoses[(actor.Flipped ? 2 : 0) + actor.Pose];
                var position = new Vector2(actor.Position.X >> 8, (actor.Position.Y >> 8) + (actor.Z >> 8));
                draw(art, origin + position - art.GetSize() / 2);
            }
    }
}
