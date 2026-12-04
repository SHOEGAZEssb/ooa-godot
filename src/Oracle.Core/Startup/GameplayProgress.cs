namespace Oracle.Core;

/// <summary>A versioned, validated clean-room checkpoint. Room-level transient actors are recreated on admission.</summary>
public sealed class GameplayProgress
{
    internal const byte OpeningStoryComplete = 0x0a;
    internal Game Game { get; }
    public PrologueLanding Landing { get; }
    internal byte[] StoryFlags { get; }
    internal RoomProgressState[] Rooms { get; }
    internal ItemInventoryState Inventory { get; }
    internal DungeonProgress[] Dungeons { get; }
    internal DepletedTree[] Trees { get; }
    internal HeroProgress Hero { get; }
    internal byte[] GashaKills { get; }
    internal bool FirstGashaHarvestDone { get; }
    internal byte[] Rings { get; }
    internal GashaRewardProgress GashaRewards { get; }
    internal RingCollectionProgress RingCollection { get; }
    internal RingBoxProgress RingBox { get; }
    internal bool MermaidSuit { get; }
    internal QuestProgress Quest { get; }

    internal GameplayProgress(Game game, PrologueLanding landing, byte[] story, RoomProgressState[] rooms,
        ItemInventoryState inventory, DungeonProgress[] dungeons, DepletedTree[] trees, HeroProgress hero, byte[]? gashaKills = null,
        bool firstGashaHarvestDone = false, byte[]? rings = null, GashaRewardProgress gashaRewards = default,
        RingCollectionProgress ringCollection = default, RingBoxProgress ringBox = default,
        bool mermaidSuit = false, QuestProgress quest = default)
    {
        if (game is not (Game.Ages or Game.Seasons) || landing != OpeningResume(game) ||
            !story.Contains(OpeningStoryComplete) || story.Distinct().Count() != story.Length ||
            story.Length > 255 || rooms.Length > 2048 || trees.Length > 255 ||
            hero.HeartPieces > 3 || hero.Rupees > 999 || mermaidSuit && (game != Game.Ages || !hero.Flippers) ||
            (quest.TreasureBits & ~QuestProgress.ValidTreasures) != 0 || game != Game.Seasons && quest.TreasureBits != 0 ||
            hero.SeedChoice is not (SatchelSeed.Ember or SatchelSeed.Pegasus or SatchelSeed.Gale or SatchelSeed.Mystery))
            throw new InvalidDataException("Invalid clean-room gameplay checkpoint.");

        GashaKills = gashaKills is null ? new byte[GashaGrowth.SpotCount] : (byte[])gashaKills.Clone();
        if (GashaKills.Length != GashaGrowth.SpotCount)
            throw new InvalidDataException("Invalid checkpoint Gasha counters.");

        GashaRewards = gashaRewards;
        Quest = quest;
        RingCollection = ringCollection;
        RingBox = ringBox;
        MermaidSuit = mermaidSuit;
        var known = new RingCollection();
        known.Restore(ringCollection);
        new RingBox().Restore(ringBox, known);
        FirstGashaHarvestDone = firstGashaHarvestDone;
        Rings = rings is null ? [] : (byte[])rings.Clone();
        new UnappraisedRings().Restore(Rings);
        new ItemInventory().Restore(inventory);
        new DungeonInventory().Restore(dungeons);
        new SeedTreeGrowth().Restore(trees);
        new RoomProgress().Restore(rooms);
        new LinkVitality().RestoreHealth(hero.Health, hero.MaxHealth);
        (Game, Landing, StoryFlags, Rooms, Inventory, Dungeons, Trees, Hero) =
            (game, landing, story, rooms, inventory, dungeons, trees, hero);
    }

    /// <summary>The original first post-intro resume presets, independently observed in both US ROMs.</summary>
    internal static PrologueLanding OpeningResume(Game game) => game switch
    {
        Game.Ages => new(new(0, 0x8a), new(0x4800, 0x3800), 0, 0),
        Game.Seasons => new(new(0, 0xb6), new(0x7800, 0x4800), 2, (byte)Season.Winter),
        _ => throw new ArgumentOutOfRangeException(nameof(game)),
    };

    public bool HasStoryFlag(byte flag) => StoryFlags.Contains(flag);

    public byte RoomFlagsAt(LayoutAddress address)
    {
        var room = Array.Find(Rooms, item => item.Address == address);
        return (byte)(room.Flags | (room.ChestOpened ? GroundTreasure.ItemObtained : 0));
    }

    public byte[] Encode()
    {
        using var buffer = new MemoryStream();
        using var output = new BinaryWriter(buffer, System.Text.Encoding.UTF8, leaveOpen: true);
        var hasQuest = Quest != default;
        var hasActiveRing = hasQuest || MermaidSuit || RingBox.ActiveCode != 0;
        var hasCollection = hasActiveRing || RingCollection != default || RingBox != default;
        var extended = hasCollection || GashaRewards != default;
        var hasHarvest = extended || FirstGashaHarvestDone || Rings.Length != 0;
        output.Write(hasQuest ? "ORGP\x08"u8 : MermaidSuit ? "ORGP\x07"u8 : hasActiveRing ? "ORGP\x06"u8 : hasCollection ? "ORGP\x05"u8 : extended ? "ORGP\x04"u8 : hasHarvest ? "ORGP\x03"u8 : "ORGP\x02"u8);
        output.Write((byte)Game);
        WriteRoom(Landing.Room);
        output.Write(Landing.Position.X);
        output.Write(Landing.Position.Y);
        output.Write(Landing.Facing);
        output.Write(Landing.Variant);
        output.Write((byte)StoryFlags.Length);
        output.Write(StoryFlags);
        output.Write((ushort)Rooms.Length);
        foreach (var room in Rooms)
        {
            WriteRoom(room.Address);
            output.Write(room.Flags);
            output.Write(room.ChestOpened);
        }
        output.Write((byte)Inventory.A);
        output.Write((byte)Inventory.B);
        output.Write(Inventory.GashaSeeds);
        foreach (var item in Inventory.Storage)
            output.Write((byte)item);
        output.Write((byte)Inventory.Levels.Length);
        foreach (var entry in Inventory.Levels)
        {
            output.Write((byte)entry.Item);
            output.Write(entry.Level);
        }
        foreach (var dungeon in Dungeons)
        {
            output.Write(dungeon.Keys);
            output.Write(dungeon.Rewards);
        }
        output.Write((byte)Trees.Length);
        foreach (var tree in Trees)
        {
            output.Write(tree.Id);
            WriteRoom(tree.Room);
            output.Write((byte)tree.Visited.Length);
            output.Write(tree.Visited);
        }
        output.Write(Hero.Rupees);
        output.Write(Hero.Health);
        output.Write(Hero.MaxHealth);
        output.Write(Hero.HeartPieces);
        output.Write(Hero.Bombs);
        output.Write(Hero.Ember);
        output.Write(Hero.Pegasus);
        output.Write(Hero.Gale);
        output.Write(Hero.Mystery);
        output.Write((byte)Hero.SeedChoice);
        output.Write(Hero.Flippers);
        output.Write(Hero.PlantedSoil);
        output.Write(GashaKills);
        if (hasHarvest)
        {
            output.Write(FirstGashaHarvestDone);
            output.Write((byte)Rings.Length);
            output.Write(Rings);
        }
        if (extended)
        {
            output.Write(GashaRewards.Maturity);
            output.Write(GashaRewards.HeartAwarded);
            output.Write(GashaRewards.Potion);
        }
        if (hasCollection)
        {
            output.Write(RingCollection.Obtained);
            output.Write(RingCollection.AppraisalCount);
            output.Write(RingBox.Level);
            output.Write(RingBox.Packed);
            if (hasActiveRing)
                output.Write(RingBox.ActiveCode);
        }
        if (MermaidSuit || hasQuest)
            output.Write(MermaidSuit);
        if (hasQuest)
        {
            output.Write(Quest.Essences);
            output.Write(Quest.TreasureBits);
        }
        return buffer.ToArray();

        void WriteRoom(LayoutAddress room)
        {
            output.Write(room.Group);
            output.Write(room.Index);
        }
    }

    public static GameplayProgress Decode(byte[] payload, Game game)
    {
        using var stream = new MemoryStream(payload, writable: false);
        using var input = new BinaryReader(stream);
        try
        {
            var signature = ReadBytes(4);
            var version = input.ReadByte();
            if (!signature.AsSpan().SequenceEqual("ORGP"u8) || version is not (1 or 2 or 3 or 4 or 5 or 6 or 7 or 8) || input.ReadByte() != (byte)game)
                throw new InvalidDataException("The gameplay checkpoint uses a different game or save version.");
            var landing = new PrologueLanding(ReadRoom(), new(input.ReadUInt16(), input.ReadUInt16()), input.ReadByte(), input.ReadByte());
            var story = ReadBytes(input.ReadByte());
            var roomCount = input.ReadUInt16();
            if (roomCount > 2048)
                throw new InvalidDataException("Too many saved room records.");
            var rooms = new RoomProgressState[roomCount];
            for (var index = 0; index < rooms.Length; index++)
                rooms[index] = new(ReadRoom(), input.ReadByte(), ReadFlag());
            var inventoryA = (InventoryItem)input.ReadByte();
            var inventoryB = (InventoryItem)input.ReadByte();
            var seedCount = input.ReadByte();
            var storage = ReadBytes(ItemInventory.StorageCapacity).Select(item => (InventoryItem)item).ToArray();
            var levels = new ItemLevel[input.ReadByte()];
            for (var index = 0; index < levels.Length; index++)
                levels[index] = new((InventoryItem)input.ReadByte(), input.ReadByte());
            var dungeons = new DungeonProgress[16];
            for (var index = 0; index < dungeons.Length; index++)
                dungeons[index] = new(input.ReadByte(), input.ReadByte());
            var trees = new DepletedTree[input.ReadByte()];
            for (var index = 0; index < trees.Length; index++)
                trees[index] = new(input.ReadByte(), ReadRoom(), ReadBytes(input.ReadByte()));
            var hero = new HeroProgress(input.ReadUInt16(), input.ReadByte(), input.ReadByte(), input.ReadByte(),
                input.ReadByte(), input.ReadByte(), input.ReadByte(), input.ReadByte(), input.ReadByte(),
                (SatchelSeed)input.ReadByte(), ReadFlag(), input.ReadUInt16());
            var kills = version >= 2 ? ReadBytes(GashaGrowth.SpotCount) : null;
            var harvested = version >= 3 && ReadFlag();
            var rings = version >= 3 ? ReadBytes(input.ReadByte()) : null;
            var rewards = version >= 4 ? new GashaRewardProgress(input.ReadUInt16(), ReadFlag(), ReadFlag()) : default;
            var collection = version >= 5 ? new RingCollectionProgress(input.ReadUInt64(), input.ReadByte()) : default;
            var box = version >= 5 ? new RingBoxProgress(input.ReadByte(), input.ReadUInt64(), version >= 6 ? input.ReadByte() : (byte)0) : default;
            var mermaid = version >= 7 && ReadFlag();
            var quest = version >= 8 ? new QuestProgress(input.ReadByte(), input.ReadByte()) : default;
            if (version == 8 && quest == default)
                throw new InvalidDataException("Empty extended quest checkpoint.");
            if (stream.Position != stream.Length)
                throw new InvalidDataException("Unexpected bytes after the gameplay checkpoint.");
            return new(game, landing, story, rooms, new(inventoryA, inventoryB, seedCount, storage, levels), dungeons, trees, hero, kills, harvested, rings, rewards, collection, box, mermaid, quest);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated gameplay checkpoint.", error);
        }

        LayoutAddress ReadRoom() => new(input.ReadByte(), input.ReadByte());
        bool ReadFlag() => input.ReadByte() switch
        {
            0 => false,
            1 => true,
            _ => throw new InvalidDataException("Invalid saved flag."),
        };
        byte[] ReadBytes(int count)
        {
            var data = new byte[count];
            stream.ReadExactly(data);
            return data;
        }
    }
}

internal readonly record struct HeroProgress(ushort Rupees, byte Health, byte MaxHealth, byte HeartPieces,
    byte Bombs, byte Ember, byte Pegasus, byte Gale, byte Mystery, SatchelSeed SeedChoice, bool Flippers, ushort PlantedSoil);

internal readonly record struct GashaRewardProgress(ushort Maturity, bool HeartAwarded, bool Potion);
