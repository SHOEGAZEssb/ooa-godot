namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsAncientRuinsVireRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.DebugTravel(4, 0xc8);
            var owner = s.Entities;
            var slot = owner.EnemySlots.OccupiedSlots().Single(x => x.Entity.Node is VireCharacter);
            var actor = (VireCharacter)slot.Entity.Node;
            s.Link.WarpTo(new(120, 88));
            // Avoid Link contact affecting the declared actor comparison. The
            // actual enemy and part walks, including the native intro, remain live.
            typeof(Player).GetField("_enemyInvincibilityFrames", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic)!.SetValue(s.Link, 100000f);
            var native = SharedNativeEnemyReference(s.Rooms, s.Link, EnemyId.Vire);
            native.LoadDungeon(6);
            native[0xcc49] = 4; native[0xcc4c] = 0xc8; native[0xcd00] = 1;
            native.SetNativeByte(0xcc0c, ValidationRom.LoadCleanUs(OracleGame.Seasons).Span[0xfe103 + 0x3a * 8]);
            native.ParseObjectAddress(0x77b8);
            var seed = owner.Random.CaptureState();
            native[0xff94] = seed.Rng1; native[0xff95] = seed.Rng2;
            int at = 0xd080 + slot.Index * 256;
            FailIf(native[at + 1] != EnemyId.Vire || actor.Record.Id != EnemyId.Vire || !actor.MainForm,
                "Ancient Ruins room $4:c8 must allocate the native Vire main form.");
            var states = new HashSet<int>();
            bool textSeen = false;
            for (int tick = 0; tick < 480; tick++)
            {
                // Declare the end of the doorway movement in both systems.
                if (tick == 6) { s.Memory.SetField("wcc93", 0); native[0xccad] = 0; }
                native[0xffa8] = (byte)(-(int)owner.ToScreen(Vector2.Zero).Y);
                native[0xffaa] = (byte)(-(int)owner.ToScreen(Vector2.Zero).X);
                native[0xffae] = native[0xd00b] = (byte)s.Link.Position.Y;
                native[0xffaf] = native[0xd00d] = (byte)s.Link.Position.X;
                // The frontend publishes the playtime byte before the object walk.
                app.Step(1, Vector2.Zero, batched: batched);
                native.AdvanceEnemies(owner.FrameCounter);
                native.AdvanceParts();
                native.AdvanceInteractions(owner.FrameCounter);
                var xy = new Vector2(native.Word(at + 12), native.Word(at + 10)) / 256;
                FailIf(actor.State != native[at + 4] || actor.Substate != native[at + 5] || actor.Counter1 != native[at + 6] ||
                    actor.Counter2 != native[at + 7] || actor.Position != xy || actor.ZFixed != unchecked((short)native.Word(at + 14)) ||
                    actor.Speed != native[at + 16] || actor.Angle != native[at + 9] || actor.Health != native[at + 0x29] ||
                    actor.Visible != ((native[at + 0x1a] & 0x80) != 0) || actor.CollisionEnabled != ((native[at + 0x24] & 0x80) != 0),
                    $"Seasons Vire update {tick}: state {actor.State}/{native[at+4]}, substate {actor.Substate}/{native[at+5]}, counter {actor.Counter1}/{native[at+6]}, XY {actor.Position}/{xy}, health {actor.Health}/{native[at+0x29]}.");
                FailIf(owner.Random.CaptureState().Rng1 != native[0xff94] || owner.Random.CaptureState().Rng2 != native[0xff95],
                    $"Seasons Vire RNG diverged at native update {tick}.");
                states.Add(actor.State);
                if (s.Dialogue.IsOpen)
                {
                    FailIf(native[0xcba0] == 0 || s.Dialogue.SourceTextId != native.Word(0xcba2) - 0x400,
                        "Seasons Vire must use the original dialogue ID and timing.");
                    textSeen = true;
                    s.Dialogue.Close(); native[0xcba0] = 0;
                }
            }
            FailIf(!textSeen || !states.Contains(9) || !states.Any(state => state is >= 10 and <= 14),
                "Vire's source intro must reach active battle and at least one attack behavior.");
        });
    }
}
