namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsTickTockEntranceRom()
    {
        const byte room = 0xd7, target = 0x14, soil = 0x04, leaves = 0xc8, stairs = 0xe7;
        const int marked = 0xccc5, entered = 0xcca8, slot = 2, interaction = 0xd240;
        foreach (bool autumn in new[] { false, true })
        {
            var root = StartSeasonsAfterImpa(autumn);
            try
            {
                var s = root._seasonsGameplay!;
                var app = new ApplicationValidationFixture(root);
                var point = PackedPosition(target);
                s.Inventory.GiveTreasure(TreasureId.Shovel, 0);
                s.Inventory.EquipA(TreasureId.Shovel);
                s.Inventory.EquipB(0);
                if (autumn) s.LoadRoom(room, 2);
                else
                {
                    s.LoadRoom(0xd8, 0, spawn: false);
                    s.Link.WarpTo(new(6, 104));
                    s.Link.Face(Vector2I.Left);
                    app.Step(1, Vector2.Left);
                    FailIf(!s.Transitions.ScrollActive || s.Room.Id != room, "Expected to walk west from $0:$d8 to $0:$d7.");
                }

                var actor = s.Entities.EntityAdapters<SeasonsTickTockEntrance>().Single();
                var rom = new BraceletRom(s.Room, s.Link.Position, ObjectDirection.Right, 0xff, game: OracleGame.Seasons);
                rom.LoadSave(s.Save);
                rom.SetNativeByte(0xcc49, 0);
                rom.SetNativeByte(0xcc4c, room);
                rom.SetNativeByte(entered, 0xff);
                rom[0xcd00] = (byte)(autumn ? 1 : 8);
                rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(0, room));
                FailIf(s.Entities.InteractionSlots.Resolve(slot) != actor || !actor.NativeInitializationPending ||
                    rom[interaction + 1] != 0x6b || rom[interaction + 2] != 0x1b ||
                    s.Room.GetMetatile(point) != (autumn ? leaves : soil) || s.Memory.ReadField("wccaa") != 0xff,
                    "Seasons $0:$d7 must allocate $6b:$1b before checking the tile at $14.");
                void CompareActor()
                {
                    bool occupied = rom[interaction] != 0;
                    FailIf(actor.Finished != !occupied ||
                        (s.Entities.InteractionSlots.Resolve(slot) == actor) != occupied ||
                        !actor.Finished && actor.NativeInitializationPending != (rom[interaction + 4] == 0) ||
                        s.Memory.ReadField("wccaa") != rom.ReadNativeByte(marked),
                        $"Tick Tock $6b:$1b state ${rom[interaction + 4]:x2}, marker ${s.Memory.ReadField("wccaa"):x2}/${rom.ReadNativeByte(marked):x2}.");
                }
                app.Step(autumn ? 3 : s.Transitions.ScrollTotalFrames, Vector2.Zero, afterUpdate: () =>
                {
                    rom.AdvanceInteractions(s.FrameCounter);
                    CompareActor();
                });
                FailIf(s.Scrolling || actor.NativeInitializationPending != autumn ||
                    rom.ReadNativeByte(marked) != (autumn ? 0xff : target),
                    "The entrance should mark exposed soil during entry and wait for autumn leaves to clear.");

                // Stand on the dig tile so the warp check after the interaction pass must respect wEnteredWarpPosition.
                var start = point + new Vector2(-4, -4);
                s.Link.WarpTo(start);
                s.Link.Face(Vector2I.Right);
                rom.Word(0xd00c, (int)start.X << 8);
                rom.Word(0xd00a, (int)start.Y << 8);
                rom[0xcd00] = 1;
                var clean = ValidationRom.LoadCleanUs(OracleGame.Seasons);
                const int itemProperties = 0xfdd71;
                rom.SetResidentObjectGraphics(2, clean.Span[itemProperties + 0x10 * 4]);
                rom.SetResidentObjectGraphics(3, clean.Span[itemProperties + 0x51 * 4]);
                var sounds = s.Sound.AttachPlayRequestAudit();
                var seed = s.Entities.Random.CaptureState();
                rom[0xff94] = seed.Rng1;
                rom[0xff95] = seed.Rng2;
                int before = rom.RandomCalls, updates = 0;
                bool Cue(int id) => id is SoundId.SndDig or SoundId.SndSolvePuzzle;
                void Step(int count, bool press = false)
                {
                    string[] keys = press ? ["attack"] : [];
                    app.Step(count, Vector2.Zero, keys, keys, batched: autumn, afterUpdate: () =>
                    {
                        updates++;
                        rom[0xcc00] = (byte)s.FrameCounter;
                        rom.Update(held: press, pressed: press, item: ItemId.Shovel,
                            updateEnemies: true, updateParts: true, updateInteractions: true);
                        rom.CheckTileWarps();
                        CompareActor();
                        var rng = s.Entities.Random.CaptureState();
                        FailIf(s.Room.GetMetatile(point) != rom[0xcf00 + target] ||
                            s.Room.GetUnderlyingMetatile(point) != rom.Underlying(target) ||
                            s.Room.GetTerrainInfo(point).Collision != rom[0xce00 + target] ||
                            s.Memory.ReadField("wEnteredWarpPosition") != rom.ReadNativeByte(entered) ||
                            s.Transitions.IsTransitioning || s.Save.GashaMaturity != rom.Word(0xc65c) ||
                            rng.Calls - seed.Calls != rom.RandomCalls - before || rng.Rng1 != rom[0xff94] || rng.Rng2 != rom[0xff95] ||
                            !sounds.Requests.Where(Cue).SequenceEqual(rom.Sounds.Where(Cue)),
                            $"Tick Tock autumn={autumn} dig update {updates}: tile ${s.Room.GetMetatile(point):x2}/${rom[0xcf00+target]:x2}, " +
                            $"warp ${s.Memory.ReadField("wEnteredWarpPosition"):x2}/${rom.ReadNativeByte(entered):x2}, " +
                            $"draws {rng.Calls-seed.Calls}/{rom.RandomCalls-before}, cues [{string.Join(',',sounds.Requests)}]/[{string.Join(',',rom.Sounds)}].");
                    });
                }
                if (autumn)
                {
                    Step(1, true);
                    Step(35);
                    FailIf(s.Room.GetMetatile(point) != soil || actor.NativeInitializationPending ||
                        rom.ReadNativeByte(marked) != target || actor.Finished,
                        "The first autumn dig must expose soil and arm $14 without revealing the stairs.");
                }
                int draws = rom.RandomCalls;
                Step(1, true);
                Step(35);
                FailIf(!actor.Finished || s.Room.GetMetatile(point) != stairs || rom.RandomCalls != draws ||
                    rom.ReadNativeByte(marked) != 0xff || rom.ReadNativeByte(entered) != target ||
                    sounds.Requests.Count(id => id == SoundId.SndSolvePuzzle) != 1,
                    "The marked dig must skip the drop roll, reveal $e7 once and suppress immediate entry.");

                app.Step(15, Vector2.Left);
                FailIf(s.Memory.ReadField("wEnteredWarpPosition") != 0xff, "Walking off $14 must re-enable the stairs.");
                for (int i = 0; i < 40 && !s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Right);
                FailIf(!s.Transitions.IsTransitioning, "Returning to the revealed stairs must start warpSource75e3[$14].");
                app.Step(160, Vector2.Zero);
                FailIf(s.Rooms.ActiveGroup != 5 || s.Room.Id != 0x0f || s.Transitions.IsTransitioning ||
                    s.Link.Position != PackedPosition(0x9d),
                    $"Tick Tock stairs must lead to $5:$0f/$9d, got {s.Rooms.ActiveGroup}:${s.Room.Id:x2} {s.Link.Position}.");

                // group5WarpSources[$0f] returns to the dig tile. No room flag keeps these stairs open.
                app.Step(16, Vector2.Left);
                for (int i = 0; i < 40 && !s.Transitions.IsTransitioning; i++) app.Step(1, Vector2.Right);
                app.Step(160, Vector2.Zero);
                FailIf(s.Rooms.ActiveGroup != 0 || s.Room.Id != room || s.Link.Position != point ||
                    s.Transitions.IsTransitioning || s.Room.GetMetatile(point) != (autumn ? leaves : soil) ||
                    s.Memory.ReadField("wccaa") != (autumn ? 0xff : target) ||
                    s.Entities.EntityAdapters<SeasonsTickTockEntrance>().Single().NativeInitializationPending != autumn,
                    $"Tick Tock return must restore $0:$d7/$14, got {s.Rooms.ActiveGroup}:${s.Room.Id:x2} {s.Link.Position}, " +
                    $"tile ${s.Room.GetMetatile(point):x2}, marker ${s.Memory.ReadField("wccaa"):x2}.");
            }
            finally { root.Free(); }
        }
    }
}
