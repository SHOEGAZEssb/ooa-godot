namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsAncientRuinsManhandlaRom()
    {
        WithGameplayCheckpoint(OracleGame.Seasons, (root, batched) =>
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.DebugTravel(4, 0xd5);
            s.Link.WarpTo(new(120, 144));
            s.Link.BeginCutsceneControl();
            var world = s.Entities;
            world.DisableLinkCollisionsAndMenu();
            var native = SharedNativeEnemyReference(s.Rooms, s.Link, SeasonsEnemyId.Manhandla);
            native.LoadDungeon(6);
            native[0xcc49] = 4;
            native[0xcc4c] = 0xd5;
            native[0xcd00] = 1;
            native.ParseObjectAddress(0x782d); // group4Mapd5ObjectData (before-event pointer).
            var seed = world.Random.CaptureState();
            native[0xff94] = seed.Rng1;
            native[0xff95] = seed.Rng2;
            native.SetNativeByte(s.Memory.FieldAddress("wNumEnemies"), 1);
            var activeStates = new HashSet<int>();
            for (int tick = 0; tick < 480; tick++)
            {
                if (tick == 6) { s.Memory.SetField("wcc93", 0); native[0xccad] = 0; }
                native[0xffa8] = (byte)(-(int)world.ToScreen(Vector2.Zero).Y);
                native[0xffaa] = (byte)(-(int)world.ToScreen(Vector2.Zero).X);
                native[0xffae] = native[0xd00b] = (byte)s.Link.Position.Y;
                native[0xffaf] = native[0xd00d] = (byte)s.Link.Position.X;
                app.Step(1, Vector2.Zero, batched: batched);
                native.AdvanceEnemies(world.FrameCounter);
                native.AdvanceParts();
                var actors = world.EnemySlots.OccupiedSlots().Where(slot => slot.Entity.Node is ManhandlaCharacter).ToArray();
                var nativeChildren = Enumerable.Range(0, 16).Where(slot => native[0xd080 + slot * 256] != 0 &&
                    native[0xd081 + slot * 256] == SeasonsEnemyId.Manhandla && native[0xd082 + slot * 256] != 0).ToArray();
                FailIf(actors.Length != nativeChildren.Length ||
                    world.RoomEnemyCount != native.ReadNativeByte(s.Memory.FieldAddress("wNumEnemies")),
                    $"Manhandla update {tick}: child allocation {actors.Length}/{nativeChildren.Length}, count {world.RoomEnemyCount}.");
                foreach (var slot in actors)
                {
                    int at = 0xd080 + slot.Index * 256;
                    var actor = (ManhandlaCharacter)slot.Entity.Node;
                    var xy = new Vector2(native.Word(at + 12), native.Word(at + 10)) / 256;
                    FailIf(actor.SubId != native[at + 2] || actor.State != native[at + 4] ||
                        actor.Counter != native[at + 6] || actor.Position != xy || actor.Health != native[at + 0x29] ||
                        actor.NativeCollisionEnabled != ((native[at + 0x24] & 0x80) != 0) ||
                        actor.Mode != native[at + 0x25] || actor.Visible != ((native[at + 0x1a] & 0x80) != 0),
                        $"Manhandla update {tick}, slot {slot.Index}, subid {actor.SubId}/{native[at+2]}: state {actor.State}/{native[at+4]}, counter {actor.Counter}/{native[at+6]}, XY {actor.Position}/{xy}, HP {actor.Health}/{native[at+0x29]}, mode {actor.Mode:x2}/{native[at+0x25]:x2}.");
                    if (actor.IsBody) activeStates.Add(actor.State);
                }
                var rng = world.Random.CaptureState();
                FailIf(rng.Rng1 != native[0xff94] || rng.Rng2 != native[0xff95],
                    $"Manhandla native RNG diverged at {tick}: {rng.Rng1:x2}{rng.Rng2:x2}/{native[0xff94]:x2}{native[0xff95]:x2}.");
            }
            FailIf(!activeStates.Contains(9) || !activeStates.Contains(10),
                "Manhandla must allocate its six children and execute roaming and waiting states.");
        });
    }
}
