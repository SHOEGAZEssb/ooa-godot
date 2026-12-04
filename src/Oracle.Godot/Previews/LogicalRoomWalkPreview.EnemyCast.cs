using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    // Use the same body renderer on either side of the scrolling seam.
    private void DrawEnemyBodies(RoomEnemyActors? enemies, Vector2 origin, bool combatEffects, Action<Texture2D, Vector2> draw)
    {
        if (enemies?.Keese is { } flock)
            foreach (var actor in flock.Actors)
            {
                var pixel = origin + new Vector2(actor.Position.X >> 8, actor.Position.Y >> 8);
                if (actor.Visible)
                {
                    var bat = _keesePoses[actor.Pose];
                    draw(bat, pixel - bat.GetSize() / 2);
                }
                else if (combatEffects && actor.Defeat.Frame is int frame && _smokePoses is { } smoke)
                {
                    var puff = smoke[frame, actor.Defeat.Palette(_walk.Frame - 1)];
                    draw(puff, pixel - puff.GetSize() / 2);
                }
            }

        if (enemies?.Stalfos is { } group)
            foreach (var actor in group.Actors)
            {
                var pixel = origin + new Vector2(actor.Position.X >> 8, actor.Position.Y >> 8);
                if (actor.Visible)
                {
                    var pose = _stalfosPoses[actor.Pose];
                    draw(pose, pixel - pose.GetSize() / 2);
                }
                else if (combatEffects && actor.Defeat.Frame is int frame && _smokePoses is { } smoke)
                {
                    var puff = smoke[frame, actor.Defeat.Palette(_walk.Frame - 1)];
                    draw(puff, pixel - puff.GetSize() / 2);
                }
            }

        if (enemies is { } roomEnemies)
            foreach (var darknut in roomEnemies.Darknuts)
            {
                var pixel = origin + new Vector2(darknut.Position.X >> 8, darknut.Position.Y >> 8);
                if (!darknut.Removed && _darknutPoses.TryGetValue(darknut.Subtype, out var variants))
                {
                    var posed = variants[darknut.Direction, darknut.Frame];
                    draw(posed, pixel - posed.GetSize() / 2);
                }
                else if (combatEffects && darknut.PuffFrame is int puffFrame && _smokePoses is { } smoke)
                {
                    var puff = smoke[puffFrame, darknut.PuffPalette(_walk.Frame - 1)];
                    draw(puff, pixel - puff.GetSize() / 2);
                }
            }

        if (enemies is { } swordRoom)
            foreach (var actor in swordRoom.SwordMoblins)
            {
                var pixel = origin + new Vector2(actor.Position.X >> 8, actor.Position.Y >> 8);
                if (actor.Visible && _swordMoblinPoses.TryGetValue(actor.Subtype, out var variants))
                {
                    var texture = variants[actor.Direction * 2 + actor.Frame];
                    draw(texture, pixel - texture.GetSize() / 2);
                }
                else if (combatEffects && actor.Defeat.Frame is { } frame && _smokePoses is { } smoke)
                {
                    var texture = smoke[frame, actor.Defeat.Palette(_walk.Frame - 1)];
                    draw(texture, pixel - texture.GetSize() / 2);
                }
            }

        foreach (var archer in (enemies?.Archers ?? []).Concat(combatEffects ? _walk.EncounterArchers : []))
        {
            var pixel = origin + new Vector2(archer.Position.X >> 8, archer.Position.Y >> 8);
            if (archer.Visible && _archerPoses.Length != 0)
            {
                var texture = _archerPoses[archer.Facing * 2 + archer.Pose];
                draw(texture, pixel - texture.GetSize() / 2);
            }
            else if (combatEffects && archer.Defeat.Frame is { } frame && _smokePoses is { } smoke)
            {
                var texture = smoke[frame, archer.Defeat.Palette(_walk.Frame - 1)];
                draw(texture, pixel - texture.GetSize() / 2);
            }
        }
        if (combatEffects && _arrowPoses.Length != 0)
            foreach (var arrow in (enemies?.Arrows ?? []).Concat(_walk.EncounterArrows))
            {
                var texture = _arrowPoses[arrow.Pose];
                var pixel = origin + new Vector2(arrow.Position.X >> 8, (arrow.Position.Y >> 8) + (arrow.Z >> 8));
                draw(texture, pixel - texture.GetSize() / 2);
            }
    }

    private void DrawEnemyGround(RoomEnemyActors? enemies, Vector2 origin, bool aboveLink, bool combatEffects,
        Action<Texture2D, Vector2> draw)
    {
        if (enemies is null)
            return;
        DrawGels();
        DrawTektites();
        if (!aboveLink)
        {
            DrawMoldorms();
            DrawGroundOctoroks(enemies, origin, combatEffects, draw);
            DrawBladeTraps(enemies, origin, draw);
            DrawBeetles(enemies, origin, draw);
            DrawPolsVoice(enemies, origin, combatEffects, draw);
        }

        void DrawMoldorms()
        {
            if (_moldormPoses.Length == 0)
                return;
            foreach (var actor in enemies.Moldorms)
            {
                if (actor.Visible)
                {
                    DrawPart(actor.TailPosition(1), _moldormPoses[9]);
                    DrawPart(actor.TailPosition(0), _moldormPoses[8]);
                    DrawPart(actor.Position, _moldormPoses[actor.Pose]);
                }
                else if (combatEffects && actor.Defeat.Frame is int frame && _smokePoses is { } smoke)
                    DrawPart(actor.Position, smoke[frame, actor.Defeat.Palette(_walk.Frame - 1)]);
            }

            void DrawPart(WalkingPosition at, Texture2D texture)
            {
                var point = origin + new Vector2(at.X >> 8, at.Y >> 8);
                draw(texture, point - texture.GetSize() / 2);
            }
        }

        void DrawTektites()
        {
            if (_tektitePoses.Length == 0)
                return;
            foreach (var actor in enemies.Tektites)
            {
                var point = origin + new Vector2(actor.Position.X >> 8, (actor.Position.Y >> 8) + (actor.Z >> 8));
                if (actor.Visible && aboveLink == (actor.Z < 0))
                {
                    var texture = _tektitePoses[actor.Subtype * 2 + (actor.ExtendedPose ? 1 : 0)];
                    draw(texture, point - texture.GetSize() / 2);
                }
                else if (combatEffects && !aboveLink && actor.Defeat.Frame is int frame && _smokePoses is { } smoke)
                {
                    var puff = smoke[frame, actor.Defeat.Palette(_walk.Frame - 1)];
                    draw(puff, point - puff.GetSize() / 2);
                }
            }
        }

        void DrawGels()
        {
            if (_gelPoses.Length == 0 || enemies.Gels is not { } group)
                return;
            foreach (var gel in group.Actors)
            {
                var pixel = origin + new Vector2(gel.Position.X >> 8, (gel.Position.Y >> 8) + (gel.Z >> 8));
                if (gel.Visible && aboveLink == gel.DrawAboveLink)
                {
                    var texture = _gelPoses[gel.Pose];
                    draw(texture, pixel - texture.GetSize() / 2);
                }
                else if (combatEffects && !aboveLink && gel.Defeat.Frame is int frame && _smokePoses is { } smoke)
                {
                    var puff = smoke[frame, gel.Defeat.Palette(_walk.Frame)];
                    draw(puff, pixel - puff.GetSize() / 2);
                }
            }
        }
    }
}
