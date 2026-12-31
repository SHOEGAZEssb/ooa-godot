namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSeasonsBuzzBlobRoamingRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            session.LoadRoom(0x58, season: 1);
            var blob = session.Entities.Entities<BuzzBlobCharacter>().Single();
            session.Entities.DisableLinkCollisionsAndMenu();
            var rom = SharedNativeEnemyReference(session.Rooms, session.Link, EnemyId.Buzzblob);
            const int slot = 0xd080;
            rom[slot] = 1;
            rom[slot + 1] = EnemyId.Buzzblob;
            rom.Word(slot + 10, (int)(blob.Position.Y * 256));
            rom.Word(slot + 12, (int)(blob.Position.X * 256));
            FailIf(blob.Health != rom[slot + 0x29] || blob.Visible || !blob.InitializationPending,
                "Seasons Buzz Blob must allocate hidden with zero health until its native state-zero dispatch.");
            // after initialization this seed selects all four roaming durations and a diagonal.
            var random = session.Entities.Random;
            var seed = random.CaptureState() with { Rng1 = 0x13, Rng2 = 0x12 };
            random.RestoreState(seed);
            rom[0xff94] = seed.Rng1;
            rom[0xff95] = seed.Rng2;
            Func<int, byte> read = address => rom[address];
            int update = 0;
            var durations = new HashSet<int>();
            bool movedDiagonally = false;
            new ApplicationValidationFixture(root).Step(260, Vector2.Zero, afterUpdate: () =>
            {
                int previousState = rom[slot + 4], x = rom.Word(slot + 12), y = rom.Word(slot + 10);
                rom.AdvanceEnemies(session.Entities.FrameCounter);
                CompareBuzzBlobRoamingUpdate(blob, random, seed.Calls, read, rom.RandomCalls, slot,
                    ++update, "Seasons summer Buzz Blob $18 in room 0:58");
                if (update <= 4 || previousState != rom[slot + 4])
                    CompareBuzzBlobPhysicalFields(session.Engine!, session.Link, 0, blob, read, slot);
                if (previousState == 8 && rom[slot + 4] == 9) durations.Add(rom[slot + 6]);
                movedDiagonally |= x != rom.Word(slot + 12) && y != rom.Word(slot + 10);
            });
            FailIf(durations.Count != 4 || !movedDiagonally,
                "Seasons roaming comparison must exercise every duration and diagonal subpixel movement.");
        }
        finally { root.Free(); }
    }

    [Godot.IgnoreMember]
    private void ValidateSeasonsBuzzBlobRom()
    {
        var root = StartSeasonsAfterImpa(false);
        try
        {
            var session = root._seasonsGameplay!;
            var app = new ApplicationValidationFixture(root);
            session.LoadRoom(0x58, season: 1); // group0Map58EnemyObjectData: one summer Buzz Blob.
            var blob = session.Entities.Entities<BuzzBlobCharacter>().Single();
            session.Inventory.GiveTreasure(TreasureId.Sword, 1);
            session.Inventory.EquipA(TreasureId.Sword);
            app.Step(1, Vector2.Zero);
            session.Link.WarpTo(blob.Position + Vector2.Down * 16);
            session.Link.Face(Vector2I.Up);

            var rom = SharedNativeEnemyReference(session.Rooms, session.Link, EnemyId.Buzzblob);
            const int slot = 0xd080;
            rom[slot] = 3;
            rom[slot + 1] = EnemyId.Buzzblob;
            rom[slot + 11] = (byte)blob.Position.Y;
            rom[slot + 13] = (byte)blob.Position.X;
            rom.AdvanceEnemies(session.Entities.FrameCounter);
            rom.CheckDeclaredItemCollision(4, 2, blob.Position, 0); // ITEMCOLLISION_L1_SWORD
            rom.AdvanceEnemies(session.Entities.FrameCounter + 1);
            int health = session.Inventory.HealthQuarters;
            var normalColor = session.Room.BackgroundPalettes.Resolve(2, 2);
            app.Step(1, Vector2.Zero, held: ["attack"], pressed: ["attack"]);
            for (int tick = 0; tick < 16 && !session.Link.ElectricShockActive; tick++)
                app.Step(1, Vector2.Zero);
            FailIf(!session.Link.ElectricShockActive || rom[0xccf2] != 1 || blob.State != rom[slot + 4] ||
                blob.Counter != 60 || blob.Counter != rom[slot + 6] || blob.Health != rom[slot + 0x29],
                $"Seasons sword against Buzz Blob: Link shock {session.Link.ElectricShockActive}/{rom[0xccf2]}, enemy state {blob.State}/{rom[slot + 4]}, counter {blob.Counter}/{rom[slot + 6]}.");
            for (int tick = 1; tick <= 60; tick++)
            {
                app.Step(1, Vector2.Zero);
                rom.AdvanceEnemies(session.Entities.FrameCounter);
                FailIf(blob.Counter != rom[slot + 6] || blob.State != rom[slot + 4] ||
                    blob.CollisionEnabled != ((rom[slot + 0x24] & 0x80) != 0),
                    $"Seasons Buzz Blob shock recovery differs on update {tick}.");
                if (tick == 6)
                    FailIf(session.Link.ElectricShockCounter != 40 || session.Link.Material is null ||
                        session.Room.BackgroundPalettes.Resolve(2, 2) != ElectricShockPalette.For(session.Rooms.AssetRoot).Background[2, 2],
                        "Seasons shock must flash Link and the room at counter $28.");
                if (tick == 14)
                    FailIf(session.Link.Material is not null || session.Room.BackgroundPalettes.Resolve(2, 2) != normalColor,
                        "Seasons shock must restore the room palette at counter $20.");
            }
            FailIf(session.Link.ElectricShockActive || session.Inventory.HealthQuarters != health - 4,
                "The sword shock must cost one heart and release Link.");

            session.Inventory.GiveTreasure(TreasureId.SeedSatchel, 1);
            session.Inventory.GiveTreasure(TreasureId.MysterySeeds, 8);
            session.Inventory.SelectSatchelSeeds(4);
            session.Inventory.EquipB(TreasureId.SeedSatchel);
            session.Link.WarpTo(blob.Position.Floor() + Vector2.Down * 13);
            session.Link.Face(Vector2I.Up);
            app.Step(1, Vector2.Zero, held: ["item"], pressed: ["item"]);
            for (int tick = 0; tick < 24 && !blob.IsCukeman; tick++)
                app.Step(1, Vector2.Zero);
            var seed = session.Entities.Entities<EmberSeedEffect>().Single();
            rom.CheckDeclaredItemCollision(seed.CollisionType, 0, blob.Position, 0, itemId: 0x24);
            rom.AdvanceEnemies(session.Entities.FrameCounter + 1);
            FailIf(!blob.IsCukeman || blob.AnimationIndex != rom[slot + 0x30] || blob.AnimationIndex != 2,
                "The Mystery Seed must switch the placed Buzz Blob to its Cukeman form.");
            app.Step(24, Vector2.Zero);
            session.Link.WarpTo(blob.Position.Floor() + Vector2.Down * 12);
            session.Link.Face(Vector2I.Up);
            // select TX_2f24, whose last line differs between Ages and Seasons.
            var random = session.Entities.Random;
            random.RestoreState(random.CaptureState() with { Rng1 = 6, Rng2 = 0 });
            app.Step(1, Vector2.Zero, held: ["attack"], pressed: ["attack"]);
            FailIf(!session.Dialogue.IsOpen || session.Dialogue.SourceTextId != 0x2f24 ||
                session.Dialogue.CurrentMessage != "I want to ride\na plane.\nAnywhere is\nfine.",
                $"Talking to Seasons Cukeman must show TX_2f24 from its own pack, got ${session.Dialogue.SourceTextId:x4} '{session.Dialogue.CurrentMessage}'.");
        }
        finally { root.Free(); }
    }
}
