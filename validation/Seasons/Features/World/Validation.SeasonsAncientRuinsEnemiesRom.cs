namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsAncientRuinsCircularBladeTrapsRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.DebugTravel(4, 0xbd);
            s.Link.BeginCutsceneControl();
            s.Entities.DisableLinkCollisionsAndMenu();
            var slots = s.Entities.EnemySlots.OccupiedSlots().Where(slot => slot.Entity.Node is BladeTrapCharacter).ToArray();
            FailIf(slots.Length != 2, "Ancient Ruins room bd must load both circular blade traps.");
            var native = SharedNativeEnemyReference(s.Rooms, s.Link, EnemyId.BladeTrap);
            var seed = s.Entities.Random.CaptureState();
            native[0xff94] = seed.Rng1;
            native[0xff95] = seed.Rng2;
            native.ParseObjectAddress(0x775f);
            for (int tick = 0; tick < 160; tick++)
            {
                app.Step(1, Vector2.Zero, batched: batched);
                native.AdvanceEnemies(s.FrameCounter);
                foreach (var slot in slots)
                {
                    var trap = (BladeTrapCharacter)slot.Entity.Node;
                    int at = 0xd080 + slot.Index * 256;
                    var xy = new Vector2(native.Word(at + 12), native.Word(at + 10)) / 256;
                    FailIf(trap.Record.SubId != native[at + 2] || trap.Position != xy || trap.Angle != native[at + 9],
                        $"D6 circular blade {trap.Record.SubId:x2}, update {tick}: XY {trap.Position}/{xy}, angle {trap.Angle}/{native[at+9]}.");
                }
            }
        });
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsAncientRuinsDarknutAdmissionRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            foreach (var (room, address) in new[] { (0xc4, 0x779b), (0xd1, 0x780a) })
            {
                s.DebugTravel(4, room);
                var actual = s.Entities.EnemySlots.OccupiedSlots()
                    .Where(slot => slot.Entity.Node is SwordEnemyCharacter { IsDarknut: true }).ToArray();
                var native = SharedNativeEnemyReference(s.Rooms, s.Link, EnemyId.SwordDarknut);
                native.ParseObjectAddress(address);
                FailIf(actual.Length != 2, $"D6 room {room:x2}: both original sword-Darknut placements require shared runtime owners.");
                foreach (var slot in actual)
                {
                    var actor = (SwordEnemyCharacter)slot.Entity.Node;
                    int at = 0xd080 + slot.Index * 256;
                    FailIf(native[at+1] != EnemyId.SwordDarknut || actor.Record.SubId != native[at+2] ||
                        actor.Position.Floor() != new Vector2(native[at+13], native[at+11]),
                        $"D6 room {room:x2}, slot {slot.Index}: native Darknut subtype or placement differs.");
                }
            }
        });
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsAncientRuinsCrystalTrapRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Save.SetRoomFlag(4, 0xc5, OracleSaveData.RoomFlagItem, false);
            s.DebugTravel(4, 0xc5);
            s.Link.WarpTo(new(56, 88));
            s.Memory.SetField("wDisabledObjects", 4);
            var native = SharedNativeEnemyReference(s.Rooms, s.Link, 0x32);
            native.LoadDungeon(6);
            native[0xcc49] = 4;
            native[0xcc4c] = 0xc5;
            native.SetNativeByte(s.Memory.FieldAddress("wScrollMode"), 1);
            // The room's first source record is the actual script; exclude
            // unrelated random Keese placement from this interaction fixture.
            byte[] placedScript = ValidationRom.LoadCleanUs(OracleGame.Seasons).Span
                .Slice(0x11 * 0x4000 + 0x37a2, 5).ToArray();
            native.ParseObjectStream([.. placedScript, 0xff]);
            // The real treasure interaction must be allocated and collected
            // on the ordinary path before the source script opens the crystals.
            for (int tick = 0; tick < 100 && !s.Save.HasRoomFlag(4, 0xc5, OracleSaveData.RoomFlagItem); tick++)
            {
                if (tick == 6) s.Link.WarpTo(new(56, 56));
                app.Step(1, Vector2.Zero, batched: batched);
                native[0xd00b] = (byte)s.Link.Position.Y;
                native[0xd00d] = (byte)s.Link.Position.X;
                native.AdvanceInteractions(s.FrameCounter);
            }
            FailIf(!s.Save.HasRoomFlag(4, 0xc5, OracleSaveData.RoomFlagItem),
                "The source rupee must be collectable before the trap begins.");
            // Align the fixture at the actual item-flag producer. The native
            // script, wall controller, phase interval, collision and clamp
            // remain executed by original banked code, not mocked.
            native.SetNativeByte(0xc9c5, (byte)(native.ReadNativeByte(0xc9c5) | OracleSaveData.RoomFlagItem));
            s.Link.WarpTo(new(112, 88));
            int previous = 0;
            for (int tick = 0; tick < 420; tick++)
            {
                native[0xd00b] = (byte)s.Link.Position.Y;
                native[0xd00d] = (byte)s.Link.Position.X;
                app.Step(1, Vector2.Zero, batched: batched);
                native.AdvanceInteractions(s.FrameCounter);
                int clonePhase = s.Memory.ReadWramByte(0xcfd0), nativePhase = native.ReadNativeByte(0xcfd0);
                if (clonePhase != nativePhase)
                    FailIf(true, $"Crystal trap update {tick}: phase {clonePhase}/{nativePhase}.");
                if (clonePhase == previous) continue;
                previous = clonePhase;
                int row = (clonePhase + 1) / 2;
                foreach (int y in new[] { row, 10 - row })
                for (int x = 0; x < s.Room.WidthInTiles; x++)
                {
                    byte packed = (byte)(y * 16 + x);
                    FailIf(s.Room.ReadNativeCollisionByte(packed, s.Memory) != native.ReadNativeByte(0xce00 + packed),
                        $"Crystal trap phase {clonePhase}, collision {packed:x2} differs.");
                }
            }
            FailIf(previous < 2, $"The native crystal trap must progress through two shrinking-wall phases; got {previous}. scroll={s.Memory.ReadField("wScrollMode")}, traps={s.Entities.InteractionSlots.OccupiedSlots().Count(slot => slot.Entity is AncientRuinsCrystalTrap)}.");
        });
    }
}
