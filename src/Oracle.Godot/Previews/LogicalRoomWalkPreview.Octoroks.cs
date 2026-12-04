using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private Texture2D[] _redOctorokPoses = [];
    private Texture2D? _octorokStoneArt;

    private void LoadGroundOctorokArt(GroundOctorokArtwork art)
    {
        _redOctorokPoses = Enumerable.Range(0, 8)
            .Select(index => Texture(art.Pose(index / 2, index % 2), GroundOctorokArtwork.Size)).ToArray();
        _octorokStoneArt = Texture(art.Stone, GroundOctorokArtwork.Size);
    }

    private void ObserveOctorokStones()
    {
        if (_walk.Enemies is not { } enemies || !enemies.Octoroks.Any(actor => actor.StoneRequested))
            return;
        foreach (var stone in enemies.OctorokStones.Where(stone => stone.State == 1))
            GD.Print($"LOGICAL_ROOM_OCTOROK_STONE {_game} {_walk.Room.Address} frame={_walk.Frame} " +
                $"slot={stone.Slot} x={stone.Position.X:x4} y={stone.Position.Y:x4}");
    }

    private void DrawGroundOctoroks(RoomEnemyActors enemies, Vector2 origin, bool combatEffects, Action<Texture2D, Vector2> draw)
    {
        if (_octorokStoneArt is not { } art)
            return;
        foreach (var actor in enemies.Octoroks)
            if (actor.Visible && (actor.Protection == 0 || (_walk.Frame & 2) == 0))
            {
                var pose = _redOctorokPoses[actor.Facing * 2 + actor.Pose];
                draw(pose, origin + Point(actor.Position) - pose.GetSize() / 2);
            }
        if (combatEffects)
            foreach (var stone in enemies.OctorokStones)
                draw(art, origin + Point(stone.Position) + new Vector2(0, stone.Z >> 8) - art.GetSize() / 2);

        static Vector2 Point(WalkingPosition at) => new(at.X >> 8, at.Y >> 8);
    }
}
