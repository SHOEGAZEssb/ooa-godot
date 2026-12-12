namespace Oracles;

public sealed partial class ValidationRoot
{
    private async System.Threading.Tasks.Task ValidateSeasonsPincerRom()
    {
        const int room = 0xc0, spring = 0;
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var s = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            s.LoadRoom(room, spring);
            var slots = s.Entities.EnemySlots;
            var spawner = slots.At(0)?.PresentationNode as PincerCharacter;
            FailIf(spawner is null || spawner.Record.SubId != 0 || spawner.Position != new Vector2(0x68, 0x68),
                "Seasons $0:$c0 object[0] must place ENEMY $45:$00 at YX $68/$68.");

            // Hold Link inside the approach radius and isolate the enemy pass from contact.
            s.Link.WarpTo(PackedPosition(0x64));
            s.Link.BeginCutsceneControl(owner: s);
            var rom = SharedNativeEnemyReference(s.Rooms, s.Link, EnemyId.Pincer);
            rom[0xcc32] = spring;
            rom.ParseObjectAddress(NativeObjectStreamDatabase.For(s.Rooms.AssetRoot).Root(0, room));
            var seed = s.Entities.Random.CaptureState();
            rom[0xff94] = seed.Rng1;
            rom[0xff95] = seed.Rng2;
            int calls = rom.RandomCalls;
            int countAddress = s.Memory.FieldAddress("wNumEnemies");
            bool held = false, cooled = false, resumed = false;
            for (int tick = 1; tick <= 140; tick++)
            {
                app.Step(1, Vector2.Zero);
                rom.AdvanceEnemies(s.Entities.FrameCounter);
                string where = $"Seasons $0:$c0 Pincer update {tick}";
                int count = rom.ReadNativeByte(countAddress);
                FailIf(s.Entities.RoomEnemyCount != 1 || count != 1 ||
                    s.Entities.Random.Calls - seed.Calls != rom.RandomCalls - calls ||
                    ValidationRng1(s.Entities.Random) != rom[0xff94] || ValidationRng2(s.Entities.Random) != rom[0xff95],
                    $"{where}: room count {s.Entities.RoomEnemyCount}/{count}, RNG calls {s.Entities.Random.Calls - seed.Calls}/{rom.RandomCalls - calls}.");
                for (int slot = 0; slot < EnemySlotPool.Capacity; slot++)
                {
                    int at = 0xd080 + slot * 256;
                    var actor = slots.At(slot)?.PresentationNode as PincerCharacter;
                    FailIf((actor is null) != (rom[at] == 0), $"{where}: slot ${slot:x2} occupancy differs.");
                    if (actor is null) continue;
                    var position = new Vector2(rom.Word(at + 12), rom.Word(at + 10)) / 256;
                    FailIf(rom[at + 1] != 0x45 || actor.Record.SubId != rom[at + 2] || actor.State != rom[at + 4] ||
                        actor.Counter1 != rom[at + 6] || actor.Angle != rom[at + 9] || actor.Extended != rom[at + 0x33] ||
                        actor.CollisionMode != rom[at + 0x25] || actor.Visible != ((rom[at + 0x1a] & 0x80) != 0) ||
                        actor.Position != position || actor.AnimationParameter != rom[at + 0x21],
                        $"{where}: slot ${slot:x2} subid {actor.Record.SubId}/{rom[at + 2]}, state {actor.State}/{rom[at + 4]}, " +
                        $"position {actor.Position}/{position}, extension {actor.Extended}/{rom[at + 0x33]}.");
                    if (actor.Record.SubId != 1) continue;
                    if (!held && actor.State == 0x0c)
                    {
                        held = true;
                        await CaptureSeasonsOpeningScreen("spool-pincer", root.GetViewport());
                    }
                    cooled |= held && actor.State == 0x0e;
                    resumed |= cooled && actor.State == 0x0a;
                }
            }
            FailIf(!resumed, "Seasons $0:$c0 Pincer must extend, retract, cool down and warn again.");
        }
        finally { root.Free(); }
    }
}
