namespace Oracles;

internal static class SeasonsValidationRoomEntry
{
    // Stage normal re-entry with the scenario's existing season, defeat history and
    // top-left starting tile. Interactive map travel has its own input regression.
    internal static void DebugTravel(this SeasonsGameplaySession session, int group, int room)
    {
        session.LoadRoom(room, session.Memory.ReadField("wRoomStateModifier") & 3, group: group);
        for (int y = 8; y < session.Room.Height; y += 16)
        for (int x = 8; x < session.Room.Width; x += 16)
        {
            Vector2 point = new(x, y);
            if (session.Collision.Collides(point)) continue;
            session.Link.WarpTo(point);
            session.Link.Face(Vector2I.Down);
            session.Transitions.ResetCamera();
            return;
        }
        throw new InvalidOperationException($"Fixture room ${group:x2}:${room:x2} has no starting tile.");
    }
}
