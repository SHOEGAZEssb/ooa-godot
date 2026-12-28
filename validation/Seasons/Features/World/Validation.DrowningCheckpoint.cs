namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsDrowningCheckpoint() => WithGameplayCheckpoint(OracleGame.Seasons,
        (root, batched) => CheckSeasonsDrowning(new(root), root._seasonsGameplay!, batched));

    private static void CheckSeasonsDrowning(ApplicationValidationFixture app, SeasonsGameplaySession session, bool batched)
    {
        Vector2? dry = null;
        // use a native $d4 shoreline and walk across it, rather than inserting
        // Link into water or changing the room's collision bytes.
        for (int room = 0; room < 256 && dry is null; room++)
        {
            session.LoadRoom(room, 0, spawn: false);
            for (int y = 24; y < 104 && dry is null; y += 16)
            for (int x = 40; x < 136; x += 16)
            {
                Vector2 water = new(x, y), start = water - new Vector2(16, 5);
                if (session.Room.GetMetatile(water) != 0xd4 ||
                    session.Link.World.GetActiveTerrain(start).Terrain.Hazard != HazardType.None ||
                    session.Collision.Collides(start)) continue;
                bool clear = true;
                for (int step = 0; step <= 16; step++)
                    clear &= !session.Collision.Collides(start + Vector2.Right * step);
                if (clear) { dry = start; break; }
            }
        }
        FailIf(dry is null, "Seasons must have a native, reachable $d4 shoreline for the drowning handoff regression.");
        var audit = session.Sound.AttachPlayRequestAudit();
        for (int repeat = 0; repeat < 2; repeat++)
        {
            session.Link.WarpTo(dry!.Value);
            int health = session.Inventory.HealthQuarters;
            audit.Clear();
            EnterWater();
            var splash = session.Entities.Entities<SplashEffect>().Single();
            FailIf(!splash.Initialized || splash.IsLava ||
                audit.RequestsFor(SoundId.SndSplash) != 1 || audit.RequestsFor(SoundId.SndDamageLink) != 1,
                "Seasons real water entry must allocate and dispatch its shared splash and both native cues once.");
            app.Step(40, Vector2.Zero, batched: batched);
            FailIf(session.Link.IsDrowning || session.Inventory.HealthQuarters != health - 2 ||
                session.Entities.Entities<SplashEffect>().Count != 0 || !splash.Finished ||
                audit.RequestsFor(SoundId.SndSplash) != 1 ||
                session.Link.World.GetActiveTerrain(session.Link.Position).Terrain.Hazard != HazardType.None,
                "Seasons drowning must retire its splash, apply one half-heart and return to dry ground before re-entry.");
        }
        session.Link.WarpTo(dry!.Value);
        audit.Clear();
        EnterWater();
        var cancelled = session.Entities.Entities<SplashEffect>().Single();
        session.DebugTravel(0, 0xb6);
        app.Step(1, Vector2.Zero, batched: batched);
        FailIf(session.Link.IsDrowning || session.Entities.Entities<SplashEffect>().Count != 0 ||
            session.Entities.Entities<SplashEffect>().Contains(cancelled) || audit.RequestsFor(SoundId.SndSplash) != 1,
            "Replacing the Seasons room must cancel the old hazard/effect owner without replaying its cue.");

        void EnterWater()
        {
            for (int update = 0; update < 24 && !session.Link.IsDrowning; update++)
                app.Step(1, Vector2.Right, batched: batched);
            FailIf(!session.Link.IsDrowning, $"Seasons native shoreline in room $00:{session.RoomId:x2} was not reachable from dry {dry}.");
        }
    }
}
