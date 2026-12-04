using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D? _blueBladeTrapArt;
    private bool _observedBladeCharge;

    private void ObserveBladeTraps()
    {
        if (_walk.Enemies is not { } enemies || _observedBladeCharge ||
            enemies.BladeTraps.FirstOrDefault(trap => trap.State == 10) is not { } charging)
            return;
        _observedBladeCharge = true;
        GD.Print($"LOGICAL_ROOM_BLADE_CHARGE {_game} {_walk.Room.Address} frame={_walk.Frame} " +
            $"x={charging.Position.X:x4} y={charging.Position.Y:x4}");
    }

    private void DrawBladeTraps(Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (_walk.Scrolling is not null || _walk.Enemies is not { } enemies || _blueBladeTrapArt is not { } art)
            return;
        foreach (var trap in enemies.BladeTraps)
            if (trap.Visible)
                draw(art, origin + new Vector2(trap.Position.X >> 8, trap.Position.Y >> 8) - art.GetSize() / 2);
    }
}
