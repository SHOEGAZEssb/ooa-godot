namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsAncientRuinsAllRooms() => ValidateSeasonsDungeonRoomAdmission(6);

    [Godot.IgnoreMember]
    private void ValidateSeasonsExplorersCryptAllRooms() => ValidateSeasonsDungeonRoomAdmission(7);

    [Godot.IgnoreMember]
    private void ValidateSeasonsSwordShieldMazeAllRooms() => ValidateSeasonsDungeonRoomAdmission(8);

    [Godot.IgnoreMember]
    private void ValidateSeasonsDungeonRoomAdmission(int dungeonIndex)
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            var dungeon = s.Rooms.DungeonMaps.GetDungeon(dungeonIndex);
            var rooms = dungeon.Cells.Select(cell => (dungeon.Group, cell.Room)).Distinct().OrderBy(cell => cell.Room).ToList();
            // include underground destinations not present in the map layout.
            for (int group = 4; group <= 7; group++)
                for (int room = 0; room < 256; room++)
                    if (s.Rooms.HasRoom(group, room) && s.Rooms.GetDungeonIndex(group, room) == dungeonIndex && !rooms.Contains((group, room)))
                        rooms.Add((group, room));
            s.Inventory.GiveTreasure(TreasureId.Boomerang, 2);
            s.Inventory.EquipA(TreasureId.Boomerang);
            if (dungeonIndex >= 7)
            {
                s.Inventory.GiveTreasure(TreasureId.Sword, 2);
                s.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
                s.Inventory.GiveTreasure(TreasureId.Slingshot, 1);
                s.Inventory.GiveTreasure(TreasureId.EmberSeeds, 0x20);
                s.Inventory.EquipB(TreasureId.Sword);
            }
            var errors = new List<string>();
            foreach (var (group, room) in rooms)
            {
                try
                {
                    s.Inventory.RefillHealth();
                    s.DebugTravel(group, room);
                    app.Step(12, Vector2.Zero);
                }
                catch (Exception error) { errors.Add($"${group:x1}:${room:x2}: {error.Message}"); }
            }
            FailIf(errors.Count != 0, $"Dungeon {dungeonIndex} room admission: {rooms.Count - errors.Count}/{rooms.Count} passed. {string.Join("; ", errors)}");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsAncientRuinsBoss()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GiveTreasure(TreasureId.Boomerang, 2);
            s.Inventory.EquipA(TreasureId.Boomerang);
            s.Inventory.GiveTreasure(TreasureId.Sword, 1);
            s.Inventory.EquipB(TreasureId.Sword);
            s.Inventory.GrantDungeonBossKey(6);
            for (int i = 0; i < 5; i++) s.Inventory.GiveTreasure(TreasureId.Essence, i);
            s.DebugTravel(4, 0xd6);
            s.Link.WarpTo(new(120, 40));
            for (int tick = 0; tick < 180 && s.RoomId == 0xd6; tick++) app.Step(1, Vector2.Up);
            FailIf(s.RoomId != 0xd5, $"D6 boss door blocked at {s.Link.Position}.");
            for (int tick = 0; tick < 180 && s.Scrolling; tick++) app.Step(1, Vector2.Up);
            app.Step(36, Vector2.Up);
            var body = s.Entities.Entities<ManhandlaCharacter>().Single(e => e.IsBody);
            bool held = false;
            int throws = 0, swordSwings = 0, openVisits = 0, flyingVisits = 0;
            for (int tick = 0; tick < 16000 && !body.IsDead; tick++)
            {
                s.Inventory.RefillHealth();
                var actors = s.Entities.Entities<ManhandlaCharacter>();
                var core = actors.FirstOrDefault(e => e.SubId == ManhandlaCharacter.Core && e.Visible);
                var head = actors.Where(e => e.SubId >= 3 && e.Health > 0 && e.Mode == 0x62).MinBy(e => e.Position.DistanceSquaredTo(s.Link.Position));
                if (head != null) openVisits++;
                var target = core ?? head ?? body;
                if (body.RemainingHeads > 0 && head == null)
                {
                    // put Link in the field of view of a surviving head; wait for its opening.
                    var waiting = actors.FirstOrDefault(e => e.SubId >= 3 && e.Health > 0);
                    if (waiting != null) target = waiting;
                }
                if (!s.Entities.BoomerangParent.Active && !held)
                {
                    var direction = target.SubId switch { 3 => Vector2.Up, 4 => Vector2.Right, 5 => Vector2.Left, 6 => Vector2.Up, _ => Vector2.Down };
                    var location = (target.Position + direction * (core != null ? 12 : 20)).Clamp(new Vector2(24, 24), new Vector2(216, 152));
                    s.Link.WarpTo(location);
                    var delta = target.Position - location;
                    var face = Math.Abs(delta.X) > Math.Abs(delta.Y) ? new Vector2I(Math.Sign(delta.X), 0) : new Vector2I(0, Math.Sign(delta.Y));
                    if (face == Vector2I.Zero) face = Vector2I.Up;
                    s.Link.Face(face);
                    if (core != null)
                    {
                        app.Step(1, Vector2.Zero, ["item"], ["item"]);
                        app.Step(10, Vector2.Zero);
                        swordSwings++;
                        continue;
                    }
                    if (head != null || body.RemainingHeads == 0)
                    {
                        app.Step(1, Vector2.Zero, ["attack"], ["attack"]);
                        throws++;
                        held = true;
                        continue;
                    }
                }
                // The normal controllable boomerang and ordinary item collision path own damage.
                Vector2 steer = Vector2.Zero;
                if (s.Entities.Entities<BoomerangItem>().FirstOrDefault() is { } flying)
                {
                    flyingVisits++;
                    Vector2 delta = target.Position - flying.Position;
                    steer = new Vector2(Math.Sign(delta.X), Math.Sign(delta.Y));
                }
                app.Step(1, steer, held && s.Entities.BoomerangParent.Active ? ["attack"] : []);
                held = held && s.Entities.BoomerangParent.Active;
            }
            s.Link.WarpTo(new(56, 88));
            app.Step(420, Vector2.Zero);
            FailIf(s.Entities.RoomEnemyCount != 0 || !s.Save.HasRoomFlag(4, 0xd5, 0x80) ||
                s.Entities.Entities<GroundTreasurePickup>().Count != 1,
                $"Manhandla did not leave its heart: state {body.State}, heads {body.RemainingHeads}, enemies {s.Entities.RoomEnemyCount}, throws {throws}, flying visits {flyingVisits}, open visits {openVisits}, sword swings {swordSwings}.");
            s.Link.WarpTo(new(120, 100));
            app.Step(16, Vector2.Up);
            FailIf(!s.Save.HasRoomFlag(4, 0xd5, 0x20), "D6 heart was not collected.");
            if (s.Dialogue.IsOpen) s.Dialogue.Close();
            app.Step(120, Vector2.Zero);
            for (int tick = 0; tick < 200 && s.RoomId != 0x98; tick++) app.Step(1, Vector2.Up);
            for (int tick = 0; tick < 100 && s.Transitions.IsTransitioning; tick++) app.Step(1, Vector2.Zero);
            FailIf(s.RoomId != 0x98 || s.Rooms.CurrentDungeonIndex != 6 || s.Transitions.IsTransitioning,
                $"D6 boss staircase failed at ${s.Rooms.ActiveGroup:x1}:{s.RoomId:x2} {s.Link.Position}.");
            var essence = s.Entities.Entities<DungeonEssence>().Single();
            FailIf(essence.EssenceIndex != 5 || essence.TextId != 0x0013,
                "D6's source Essence chamber must bind Blowing Wind, TX_0013.");
            // The stairs place Link in the south-west of this small room, while
            // the pedestal is at x=$50, y=$2c. Approach by the clear south floor.
            for (int tick = 0; tick < 100 && Math.Abs(s.Link.Position.X - 80) > 1; tick++)
                app.Step(1, s.Link.Position.X < 80 ? Vector2.Right : Vector2.Left);
            for (int tick = 0; tick < 220 && !s.Dialogue.IsOpen; tick++) app.Step(1, Vector2.Up);
            FailIf(s.RoomId != 0x98 || s.Inventory.Essences != 0x3f || !s.Dialogue.IsOpen || s.Dialogue.SourceTextId != 0x0013,
                $"D6 essence from boss failed at ${s.Rooms.ActiveGroup:x1}:{s.RoomId:x2} {s.Link.Position}, Essences={s.Inventory.Essences:x2}, TX_{s.Dialogue.SourceTextId:x4}.");
            s.Dialogue.Close();
            for (int tick = 0; tick < 800 && (s.Rooms.ActiveGroup != 0 || s.RoomId != 0x00 || s.Transitions.IsTransitioning); tick++)
                app.Step(1, Vector2.Zero);
            FailIf(s.Rooms.ActiveGroup != 0 || s.RoomId != 0 || s.Transitions.IsTransitioning || s.Inventory.Essences != 0x3f,
                "Blowing Wind must complete the original shared exit warp to $0:00.");
        }
        finally { root.Free(); }
    }
}
