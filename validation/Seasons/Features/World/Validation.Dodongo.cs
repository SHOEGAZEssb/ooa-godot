namespace Oracles;

public sealed partial class ValidationRoot
{
    private async System.Threading.Tasks.Task ValidateSeasonsDodongoDefeat()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.Inventory.GrantDungeonBossKey(2);
            s.Inventory.GiveTreasure(TreasureId.Essence, 0);
            s.Inventory.GiveTreasure(TreasureId.Bombs, 0x10);
            s.Inventory.GiveTreasure(TreasureId.Bracelet, 1);
            s.DebugTravel(4, 0x28);
            s.Link.WarpTo(new(216, 120));
            for (int tick = 0; tick < 140 && s.RoomId == 0x28; tick++) app.Step(1, Vector2.Right);
            FailIf(s.RoomId != 0x29, $"Boss key must admit Link from $4:28. Link {s.Link.Position}, door {s.Room.Layout[0x7e]:x2}.");
            var boss = s.Entities.Entities<DodongoCharacter>().Single();
            for (int tick = 0; tick < 240 && (s.Scrolling || boss.State < 9); tick++) app.Step(1, Vector2.Right);
            FailIf(boss.State < 9 || s.Memory.ReadField("wcc93") != 0, $"West shutter must release Dodongo. State {boss.State}, Link {s.Link.Position}.");
            void Press(Vector2 direction) => app.Step(1, direction, held: ["attack"], pressed: ["attack"]);
            for (int lives = 4; lives > 0; lives--)
            {
                s.Inventory.RefillHealth();
                s.Inventory.EquipA(TreasureId.Bombs);
                s.Link.WarpTo(new(120, 40));
                for (int tick = 0; tick < 3000 && boss.State != 11; tick++)
                {
                    if (s.Inventory.HealthQuarters <= 8) s.Inventory.RefillHealth();
                    if (boss.State == 10 && boss.Counter == 1)
                        s.Link.WarpTo(boss.Position.Floor() + OracleObjectMath.StrictCardinalVector(boss.Angle) * 24);
                    app.Step(1, Vector2.Zero);
                }
                FailIf(boss.State != 11, $"Dodongo must open its mouth before throw {5 - lives}.");
                var forward = OracleObjectMath.StrictCardinalVector(boss.Angle);
                s.Link.WarpTo(boss.Position.Floor() + forward * 27);
                s.Link.Face((Vector2I)(-forward));
                Press(Vector2.Zero);
                app.Step(22, Vector2.Zero);
                if (lives == 4) await CaptureSeasonsOpeningScreen("snakes-remains-dodongo", root.GetViewport());
                FailIf(!s.Link.IsCarryingObject, $"Bomb lift {lives}, Link {s.Link.Position}, boss {boss.Position}, bombs {s.Inventory.Bombs}, active {s.Entities.ActiveBombCount}, disabled {s.DisabledObjects:x2}, tile {s.Room.GetMetatile(s.Link.Position):x2}, HP {s.Inventory.HealthQuarters}, inventory A {s.Inventory.EquippedA}.");
                Press(-forward);
                for (int tick = 0; tick < 36 && boss.State != 13; tick++) app.Step(1, Vector2.Zero);
                FailIf(boss.State != 13, $"Dodongo must eat the thrown bomb: lives {lives}, state {boss.State}, Link {s.Link.Position}, boss {boss.Position}, direction {boss.Direction}.");
                s.Inventory.EquipA(TreasureId.Bracelet);
                s.Link.WarpTo(boss.Position.Floor() + forward * 14);
                s.Link.Face((Vector2I)(-forward));
                app.Step(1, Vector2.Zero);
                Press(Vector2.Zero);
                app.Step(24, Vector2.Zero);
                FailIf(!s.Link.IsCarryingObject || boss.State != 2, $"Bracelet must lift swallowed Dodongo. State {boss.State}, Link {s.Link.Position}, boss {boss.Position}.");
                ThrowDodongoOnSpikes(s, app, boss, lives);
            }
            for (int tick = 0; tick < 600 && !s.Save.HasRoomFlag(4, 0x29, 0x80); tick++) app.Step(1, Vector2.Zero);
            app.Step(90, Vector2.Zero);
            FailIf(!s.Save.HasRoomFlag(4, 0x29, 0x80) || s.Entities.RoomEnemyCount != 0 || s.Entities.Entities<DodongoCharacter>().Count != 0,
                "Four spike throws must retire Dodongo and open the reward shutters.");
            var heart = s.Entities.Entities<GroundTreasurePickup>().Single();
            FailIf(heart.Position != new Vector2(120, 136), $"Dungeon 2 heart spawned at {heart.Position}.");
            s.Link.WarpTo(new(120, 148));
            app.Step(16, Vector2.Up);
            FailIf(!s.Save.HasRoomFlag(4, 0x29, OracleSaveData.RoomFlagItem), "Picking up the D2 Heart Container must persist its item flag.");
            LeaveSnakesRemainsAfterDodongo(s, app);
        }
        finally { root.Free(); }
    }

    private static void ThrowDodongoOnSpikes(SeasonsGameplaySession s, ApplicationValidationFixture app, DodongoCharacter boss, int lives)
    {
        FailIf(!TryThrowDodongoOnSpikes(s, app, boss, lives),
            $"Spike throw {5 - lives}: lives {boss.Lives}, state {boss.State}.{boss.Substate}, Link {s.Link.Position}, boss {boss.Position}, z {boss.ZFixed}.");
    }

    private static bool TryThrowDodongoOnSpikes(SeasonsGameplaySession s, ApplicationValidationFixture app, DodongoCharacter boss, int lives)
    {
        // stand alongside the central spike rectangle, then throw toward its interior.
        Vector2 link = s.Link.Position;
        Vector2 edge = new(Math.Clamp(link.X, 88, 152), Math.Clamp(link.Y, 72, 100));
        Vector2 toSpikes = edge - link;
        Vector2 launch = Math.Abs(toSpikes.X) > Math.Abs(toSpikes.Y) ? new(Math.Sign(toSpikes.X), 0) : new(0, Math.Sign(toSpikes.Y));
        Vector2 stand = edge - launch * 22;
        for (int tick = 0; tick < 180 && boss.Substate == 1 && s.Link.Position.DistanceTo(stand) > 2; tick++)
        {
            Vector2 delta = stand - s.Link.Position;
            app.Step(1, Math.Abs(delta.X) > 1 ? new(Math.Sign(delta.X), 0) : new(0, Math.Sign(delta.Y)));
        }
        app.Step(1, launch, ["attack"], ["attack"]);
        for (int tick = 0; tick < 120 && boss.Lives == lives; tick++) app.Step(1, Vector2.Zero);
        return boss.Lives == lives - 1;
    }

    private static void LeaveSnakesRemainsAfterDodongo(SeasonsGameplaySession s, ApplicationValidationFixture app)
    {
        if (s.Dialogue.IsOpen) s.Dialogue.Close();
        app.Step(110, Vector2.Zero);
        void WalkToX(int x)
        {
            for (int tick = 0; tick < 240 && Math.Abs(s.Link.Position.X - x) > 1; tick++)
                app.Step(1, s.Link.Position.X < x ? Vector2.Right : Vector2.Left);
            FailIf(Math.Abs(s.Link.Position.X - x) > 1, $"Unable to walk to x={x} in $4:{s.RoomId:x2} from {s.Link.Position}.");
        }
        WalkToX(184);
        for (int tick = 0; tick < 160 && s.RoomId == 0x29; tick++) app.Step(1, Vector2.Down);
        FailIf(s.RoomId != 0x2c, "Dodongo's south shutter must open into the Gift of Time chamber.");
        for (int tick = 0; tick < 180 && s.Scrolling; tick++) app.Step(1, Vector2.Zero);
        for (int tick = 0; tick < 190 && s.Link.Position.Y < 136; tick++) app.Step(1, Vector2.Down);
        WalkToX(104);
        for (int tick = 0; tick < 200 && !s.Dialogue.IsOpen; tick++) app.Step(1, Vector2.Up);
        FailIf(s.Dialogue.SourceTextId != 0x000f || s.Inventory.Essences != 3, "The physical boss exit must lead to the Gift of Time.");
        s.Sound.AttachPlayRequestAudit();
        s.Sound.ClearPlayRequestAudit();
        s.Dialogue.Close();
        for (int tick = 0; tick < 1500 && !s.Dialogue.IsOpen; tick++) app.Step(1, Vector2.Zero);
        FailIf(s.Rooms.ActiveGroup != 0 || s.RoomId != 0x8d || s.Dialogue.SourceTextId != 0x1707,
            "The Gift of Time must return Link to the Snake’s Remains exterior for Maku's advice.");
        FailIf(s.Sound.NativeRoomMusic != SoundId.MusOverworld || s.Sound.ActiveMusic != SoundId.MusMakuTree ||
            s.Sound.PlayRequestsFor(SoundId.MusOverworld) != 0,
            $"During TX_1707, $0:8d must select the overworld theme without playing it. Room music=${s.Sound.NativeRoomMusic:x2}, playing=${s.Sound.ActiveMusic:x2}.");
        s.Dialogue.Close();
        for (int tick = 0; tick < 180 && s.DisabledObjects != 0; tick++) app.Step(1, Vector2.Zero);
        FailIf(s.DisabledObjects != 0 || s.Sound.ActiveMusic != SoundId.MusOverworld ||
            s.Sound.NativeActiveMusic != SoundId.MusOverworld || s.Sound.PlayRequestsFor(SoundId.MusOverworld) != 1,
            "Maku's resetmusic must request the $0:8d overworld theme once before returning control to Link.");
    }

    private static void CheckDodongoSpikeImpact(SeasonsGameplaySession session, ApplicationValidationFixture app,
        DodongoCharacter boss, BraceletRom native, int at)
    {
        // Stage the native ITEM C -> ENEMY handoff at the first ground
        // contact: a thrown Dodongo is above a real spike tile, and its own
        // reserved ITEM $16 has published collision $94 (JUST_HIT).
        Vector2 spike = Enumerable.Range(1, session.Room.HeightInTiles - 2)
            .SelectMany(y => Enumerable.Range(1, session.Room.WidthInTiles - 2)
                .Select(x => new Vector2(x * 16 + 8, y * 16 + 8)))
            .First(point => session.Room.GetMetatile(point) == 0x60);
        Vector2 contact = spike - Vector2.Down * 5 + Vector2.Right * 0.25f;
        boss.Position = contact;
        boss.BeginGrab();
        boss.Release(8);
        boss.CopyHeld(contact, 0);
        boss.DeferNativeHitStatus();
        native[at + 4] = 2; native[at + 5] = 2; native[at + 9] = 8;
        native.Word(at + 0x0c, (int)(contact.X * 256));
        native.Word(at + 0x0a, (int)(contact.Y * 256));
        native.Word(at + 0x0e, 0);
        native[at + 0x2a] = 0x94;
        var seed = session.Entities.Random.CaptureState();
        native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
        int lives = boss.Lives;
        for (int visit = 1; visit <= 160; visit++)
        {
            app.Step(1, Vector2.Zero);
            native.AdvanceEnemies(session.Entities.FrameCounter);
            native.AdvanceParts();
            Vector2 expectedPosition = new(native.Word(at + 0x0c) / 256f, native.Word(at + 0x0a) / 256f);
            var actualRng = session.Entities.Random.CaptureState();
            FailIf(boss.State != native[at + 4] || boss.Substate != native[at + 5] ||
                boss.Counter != native[at + 6] || boss.Counter2 != native[at + 7] || boss.Lives != native[at + 0x33] ||
                boss.InvincibilityCounter != unchecked((sbyte)native[at + 0x2b]) || boss.Position != expectedPosition ||
                actualRng.Rng1 != native[0xff94] || actualRng.Rng2 != native[0xff95],
                $"Dodongo spike visit {visit}: state {boss.State}.{boss.Substate}/{native[at+4]}.{native[at+5]}, " +
                $"counter {boss.Counter},{boss.Counter2}/{native[at+6]},{native[at+7]}, " +
                $"invincibility {boss.InvincibilityCounter}/{native[at+0x2b]}, XY {boss.Position}/{expectedPosition}.");
            if (visit == 1)
                FailIf(boss.Lives != lives - 1 || boss.State != 12 || boss.InvincibilityCounter != 47,
                    "JUST_HIT must not skip the first spike contact; native updateEnemies decrements the newly set invincibility.");
            if (boss.State == 10) return;
        }
        throw new InvalidOperationException("Dodongo must recover from the spike impact and consume the next native walking RNG.");
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsDodongoAttacksRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.DebugTravel(4, 0x29);
            var entities = session.Entities;
            var boss = entities.Entities<DodongoCharacter>().Single();
            session.Link.WarpTo(new(120, 144));
            session.Link.BeginCutsceneControl();
            int at = 0xd080 + entities.EnemySlots.OccupiedSlots().Single(slot => slot.Entity.Node == boss).Index * 256;
            var native = SharedNativeEnemyReference(session.Rooms, session.Link, SeasonsEnemyId.Dodongo);
            native.LoadDungeon(2);
            native[at] = 0x11;
            native[at + 1] = SeasonsEnemyId.Dodongo;
            native[at + 11] = (byte)boss.Position.Y;
            native[at + 13] = (byte)boss.Position.X;
            native.SetNativeByte(session.Memory.FieldAddress("wScrollMode"), 1);
            native.SetNativeByte(session.Memory.FieldAddress("wNumEnemies"), 1);
            FailIf(boss.Health != native[at + 0x29] || boss.Visible || !boss.InitializationPending,
                "Dodongo allocation must remain hidden with zero health until the native state-zero dispatch.");
            bool mouth = false, charge = false, shot = false;
            var visits = new HashSet<int>();
            for (int tick = 0; tick < 2400; tick++)
            {
                // this isolated ENEMY/PART comparison starts inside the room. Supply the
                // shutter-close signal normally produced by entering from $4:28.
                if (tick == 1) session.Memory.SetField("wcc93", 0);
                if (boss.State == 10 && boss.Counter == 1)
                    session.Link.WarpTo(boss.Position.Floor() + OracleObjectMath.StrictCardinalVector(boss.Angle) * 24);
                var rng = entities.Random.CaptureState();
                visits.Add(boss.State);
                native[0xff94] = rng.Rng1;
                native[0xff95] = rng.Rng2;
                native[0xd00b] = native[0xffae] = native[0xffb0] = (byte)session.Link.Position.Y;
                native[0xd00d] = native[0xffaf] = native[0xffb1] = (byte)session.Link.Position.X;
                var camera = -entities.ToScreen(Vector2.Zero);
                native[0xffa8] = (byte)camera.Y;
                native[0xffaa] = (byte)camera.X;
                native.SetNativeByte(session.Memory.FieldAddress("wcc93"), session.Memory.ReadField("wcc93"));
                app.Step(1, Vector2.Zero);
                native.AdvanceEnemies(entities.FrameCounter);
                native.AdvanceParts();
                var pos = new Vector2(native[at + 13] + native[at + 12] / 256f, native[at + 11] + native[at + 10] / 256f);
                FailIf(boss.State != native[at + 4] || boss.Counter != native[at + 6] || boss.Counter2 != native[at + 7] ||
                    boss.Angle != native[at + 9] || boss.Direction != native[at + 8] || boss.Lives != native[at + 0x33] || boss.Position != pos ||
                    boss.Health != native[at + 0x29],
                    $"Dodongo update {tick}: state {boss.State}/{native[at + 4]}, counters {boss.Counter},{boss.Counter2}/{native[at + 6]},{native[at + 7]}, angle {boss.Angle}/{native[at + 9]}, direction {boss.Direction}/{native[at + 8]}, lives {boss.Lives}/{native[at + 0x33]}, position {boss.Position}/{pos}.");
                var shots = entities.PartSlots.OccupiedSlots().Where(entry => entry.Entity.Node is DodongoFireballRoomEntity).ToArray();
                // the isolated native dispatch omits the bush interaction's PART slots.
                // Compare every fireball's position and lifetime independently of that allocation offset.
                var retailShots = Enumerable.Range(0, 16).Select(i => 0xd0c0 + i * 256)
                    .Where(p => native[p] != 0 && native[p + 1] == 0x41).ToArray();
                FailIf(shots.Length != retailShots.Length,
                    $"Dodongo update {tick}: projectile count {shots.Length}/{retailShots.Length}, camera {camera}, boss {boss.Position}, link {session.Link.Position}.");
                var observed = shots.Select(entry => entry.Entity.Node.Position.Floor()).OrderBy(v => v.X).ThenBy(v => v.Y);
                var expected = retailShots.Select(p => new Vector2(native[p + 13], native[p + 11])).OrderBy(v => v.X).ThenBy(v => v.Y);
                FailIf(!observed.SequenceEqual(expected), $"PART $41 update {tick}: positions {string.Join(',', observed)} vs {string.Join(',', expected)}.");
                mouth |= boss.State == 11;
                charge |= boss.State == 10 && boss.Counter2 == 45;
                shot |= shots.Length != 0;
                if (mouth && charge && shot && shots.Length == 0 && boss.State == 9)
                {
                    CheckDodongoSpikeImpact(session, app, boss, native, at);
                    return;
                }
            }
            throw new InvalidOperationException($"Dodongo encounter must cover both attacks and fireball retirement: mouth={mouth}, charge={charge}, projectile={shot}, states {string.Join(',', visits)}, boss {boss.Position}, Link {session.Link.Position}, door {session.Memory.ReadField("wcc93"):x2}, tile {session.Room.GetMetatile(boss.Position):x2}.");
        }
        finally { root.Free(); }
    }
}
