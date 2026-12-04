using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D[] _polsPoses = [];
    private bool _observedPolsDefeat;

    private void ObservePolsVoice()
    {
        if (!_observedPolsDefeat && _walk.Enemies is { } enemies && enemies.PolsVoices.Any(pols => pols.Health == 0))
        {
            _observedPolsDefeat = true;
            GD.Print($"LOGICAL_ROOM_POLS_DEFEAT {_game} {_walk.Room.Address} frame={_walk.Frame} health={_walk.Vitality.Health}");
        }
    }

    private void DrawPolsVoice(Vector2 origin, Action<Texture2D, Vector2> draw)
    {
        if (_walk.Scrolling is not null || _walk.Enemies is not { } enemies || _polsPoses.Length == 0)
            return;
        foreach (var actor in enemies.PolsVoices)
        {
            var position = origin + new Vector2(actor.Position.X >> 8, (actor.Position.Y >> 8) + (actor.Z >> 8));
            var art = actor.Visible ? _polsPoses[actor.State == 9 ? 0 : 1]
                : actor.Defeat.Frame is int frame && _smokePoses is { } smoke
                    ? smoke[frame, actor.Defeat.Palette(_walk.Frame - 1)] : null;
            if (art is not null)
                draw(art, position - art.GetSize() / 2);
        }
    }
}
