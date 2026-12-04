using Oracle.Core;

internal static class ProgressSlotChecks
{
    internal static void Verify()
    {
        var temporary = Directory.CreateTempSubdirectory("oracle-progress-");
        try
        {
            foreach (var game in Enum.GetValues<Game>())
            {
                var name = game.ToString().ToLowerInvariant();
                var files = new StartupSaveDirectory(temporary.FullName, game);
                var path = Path.Combine(temporary.FullName, $"{name}-slot-1.orfs");
                var archive = Path.Combine(temporary.FullName, name + StartupSaveDirectory.TransferExtension);
                Check(files.ReadProgress(0) is null);
                // Receipt from the published pre-progress format remains readable.
                File.WriteAllBytes(path, [(byte)'O', (byte)'R', (byte)'F', (byte)'S', 1, (byte)game, 0, 3, 3,
                    (byte)'T', (byte)'i', (byte)'m', 0, 0]);
                files.Create(1, new StartupFile("Al", 1));
                Check(files.Read(0) == new StartupFile("Tim", 3) && files.ReadProgress(0) is null);

                GameplayProgress Checkpoint(Game title, ushort rupees)
                {
                    var inventory = new ItemInventory();
                    inventory.Grant(title == Game.Ages ? InventoryItem.Shovel : InventoryItem.Sword, 1);
                    return new GameplayProgress(title, GameplayProgress.OpeningResume(title),
                        [GameplayProgress.OpeningStoryComplete], [], inventory.Snapshot(), new DungeonInventory().Snapshot(), [],
                        new(rupees, 12, 12, 0, 0, 0, 0, 0, 0, SatchelSeed.Ember, false, 0));
                }

                var legacy = Checkpoint(game, 21);
                Check(legacy.Encode()[4] == 2 && GameplayProgress.Decode(legacy.Encode(), game).RingCollection == default);
                var withRings = new GameplayProgress(game, legacy.Landing, legacy.StoryFlags, legacy.Rooms,
                    legacy.Inventory, legacy.Dungeons, legacy.Trees, legacy.Hero, legacy.GashaKills,
                    rings: [0x2c, 0x2c], ringCollection: new((1UL << 0x2c) | 1, 123), ringBox: new(1, 0x2d));
                var ringBytes = withRings.Encode();
                Check(ringBytes[4] == 5);
                var ringRoundTrip = GameplayProgress.Decode(ringBytes, game);
                Check(ringRoundTrip.RingCollection == withRings.RingCollection && ringRoundTrip.RingBox == withRings.RingBox &&
                    ringRoundTrip.Rings.SequenceEqual(withRings.Rings));
                Reject<InvalidDataException>(() => GameplayProgress.Decode(ringBytes[..^1], game));
                var worn = new GameplayProgress(game, legacy.Landing, legacy.StoryFlags, legacy.Rooms,
                    legacy.Inventory, legacy.Dungeons, legacy.Trees, legacy.Hero, legacy.GashaKills,
                    ringCollection: new(1, 1), ringBox: new(1, 1, 1));
                var wornBytes = worn.Encode();
                Check(wornBytes[4] == 6 && GameplayProgress.Decode(wornBytes, game).RingBox == worn.RingBox);
                Reject<InvalidDataException>(() => GameplayProgress.Decode(wornBytes[..^1], game));
                if (game == Game.Ages)
                {
                    var suit = new GameplayProgress(game, legacy.Landing, legacy.StoryFlags, legacy.Rooms,
                        legacy.Inventory, legacy.Dungeons, legacy.Trees, legacy.Hero with { Flippers = true },
                        mermaidSuit: true);
                    var suitBytes = suit.Encode();
                    Check(suitBytes[4] == 7 && GameplayProgress.Decode(suitBytes, game).MermaidSuit);
                    Reject<InvalidDataException>(() => GameplayProgress.Decode(suitBytes[..^1], game));
                    var suitWithEssence = new GameplayProgress(game, legacy.Landing, legacy.StoryFlags, legacy.Rooms,
                        legacy.Inventory, legacy.Dungeons, legacy.Trees, legacy.Hero with { Flippers = true },
                        mermaidSuit: true, quest: new(4, 0));
                    var suitQuestBytes = suitWithEssence.Encode();
                    var roundTrip = GameplayProgress.Decode(suitQuestBytes, game);
                    Check(suitQuestBytes[4] == 8 && roundTrip.MermaidSuit && roundTrip.Quest.Essences == 4);
                }
                else
                {
                    var plaque = new GameplayProgress(game, legacy.Landing, legacy.StoryFlags, legacy.Rooms,
                        legacy.Inventory, legacy.Dungeons, legacy.Trees, legacy.Hero, quest: new(4, 1));
                    var questBytes = plaque.Encode();
                    var roundTrip = GameplayProgress.Decode(questBytes, game);
                    Check(questBytes[4] == 8 && !roundTrip.MermaidSuit && roundTrip.Quest == new QuestProgress(4, 1));
                    Reject<InvalidDataException>(() => GameplayProgress.Decode(questBytes[..^1], game));
                    questBytes[^1] = 0xff;
                    Reject<InvalidDataException>(() => GameplayProgress.Decode(questBytes, game));
                }



                var first = Checkpoint(game, 21);
                Reject<InvalidOperationException>(() => files.SaveProgress(2, first));
                var otherGame = game == Game.Ages ? Game.Seasons : Game.Ages;
                Reject<ArgumentException>(() => files.SaveProgress(0, Checkpoint(otherGame, 21)));
                files.SaveProgress(0, first);
                files.SetMessageSpeed(0, 2);
                var reopened = new StartupSaveDirectory(temporary.FullName, game);
                Check(reopened.Read(0) == new StartupFile("Tim", 2));
                Check(reopened.ReadProgress(0)?.Encode().SequenceEqual(first.Encode()) == true);
                Check(reopened.ReadProgress(1) is null);
                Reject<InvalidDataException>(() => reopened.Load(0, new StartupFile("Al", 2)));
                Check(reopened.Load(0, new StartupFile("Tim", 2))?.Hero.Rupees == 21);

                var replacement = Checkpoint(game, 42);
                files.SaveProgress(0, replacement);
                Check(reopened.ReadProgress(0)?.Encode().SequenceEqual(replacement.Encode()) == true);
                reopened.Export(0, archive);
                var opposite = new StartupSaveDirectory(temporary.FullName, otherGame);
                Reject<InvalidDataException>(() => opposite.PrepareImport(1, archive));
                Reject<InvalidDataException>(() => reopened.Export(0, path));
                var pending = reopened.PrepareImport(1, archive);
                Check(pending.ReplacesFile && pending.File == new StartupFile("Tim", 2));
                Check(reopened.Read(1) == new StartupFile("Al", 1));
                files.SetMessageSpeed(1, 0);
                Reject<InvalidOperationException>(pending.Confirm);
                Check(reopened.Read(1) == new StartupFile("Al", 0));
                var ready = reopened.PrepareImport(1, archive);
                ready.Confirm();
                Check(reopened.Read(1) == new StartupFile("Tim", 2));
                Check(reopened.ReadProgress(1)?.Encode().SequenceEqual(replacement.Encode()) == true);

                var badArchive = File.ReadAllBytes(archive);
                badArchive[^1] ^= 0x80;
                File.WriteAllBytes(archive, badArchive);
                Reject<InvalidDataException>(() => reopened.PrepareImport(1, archive));
                Check(reopened.ReadProgress(1)?.Encode().SequenceEqual(replacement.Encode()) == true);

                var corrupt = File.ReadAllBytes(path);
                corrupt[^1] ^= 0x80;
                File.WriteAllBytes(path, corrupt);
                Reject<InvalidDataException>(() => reopened.ReadProgress(0));
                Reject<InvalidDataException>(() => reopened.SaveProgress(0, replacement));
                var menu = new FileSelection(reopened);
                Check(menu.UnreadableSlot(0) && menu.FileAt(1) is not null);
                menu.Tick(FrontendInput.A);
                Check(menu.UnavailableAction == UnavailableFileAction.UnreadableSlot);
                Check(File.ReadAllBytes(path).SequenceEqual(corrupt));
            }
        }
        finally
        {
            temporary.Delete(recursive: true);
        }

        var items = new ItemInventory();
        items.Grant(InventoryItem.Sword, 1);
        items.Grant(InventoryItem.Shield, 2);
        items.Grant(InventoryItem.Feather, 1);
        items.Equip(0, ItemButtons.B);
        items.AddGashaSeeds(7);
        var resumed = new ItemInventory();
        resumed.Restore(items.Snapshot());
        Check(resumed.A == InventoryItem.Shield && resumed.B == InventoryItem.Feather &&
              resumed.Storage[0] == InventoryItem.Sword && resumed.Level(InventoryItem.Shield) == 2 && resumed.GashaSeeds == 7);
        Reject<InvalidDataException>(() => resumed.Restore(items.Snapshot() with { A = InventoryItem.Feather }));
        Check(resumed.A == InventoryItem.Shield);

        var progress = new RoomProgress();
        var meadow = new LayoutAddress(0, 0x39);
        var chest = new LayoutAddress(4, 0x2a);
        progress.Merge(meadow, 0xf8);
        progress.OpenedChest(chest);
        var resumedRooms = new RoomProgress();
        resumedRooms.Restore(progress.Snapshot());
        Check(resumedRooms.FlagsAt(meadow) == 0xf8 && resumedRooms.ChestFlags(meadow) == 0 &&
              resumedRooms.ChestFlags(chest) != 0);

        var life = new LinkVitality();
        life.RestoreHealth(5, 16);
        Check(life.Health == 5 && life.MaxHealth == 16 && life.CanBeHit);
        Reject<InvalidDataException>(() => life.RestoreHealth(17, 16));

        static void Reject<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new InvalidDataException($"The progress slot should reject with {typeof(T).Name}.");
        }

        static void Check(bool success)
        {
            if (!success)
                throw new InvalidDataException("A clean-room progress slot was not isolated or durable.");
        }
    }
}
