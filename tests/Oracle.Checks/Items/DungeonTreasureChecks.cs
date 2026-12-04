using System.Security.Cryptography;
using Oracle.Core;

internal static class DungeonTreasureChecks
{
    internal static void Verify(string directory)
    {
        VerifyChest(Game.Ages, 0x1d, 0x53, 1, DungeonReward.Compass, "a81fdb624201d9960f070b006a86e93f9392ba8d5ab4db8808bc79102a7f7b5c");
        VerifyChest(Game.Ages, 0x50, 0x28, 3, DungeonReward.BossKey, "f3fcd9be9ba196c4d6a9ceed1a556c72218101efae89c93c228d7a8a34e740e3");
        VerifyChest(Game.Seasons, 0x0f, 0x3b, 1, DungeonReward.Compass, "f8f1d1402d15e5ba1e65a5e3506cd7672ea4216da28b49f73bfc8823ac7c3401");
        VerifyChest(Game.Seasons, 0x24, 0x6d, 2, DungeonReward.BossKey, "bf7a90bbdc9afac005186c304dbe0656b2fd2b267cb53300efca0d36095650dc");
        VerifyChest(Game.Seasons, 0x4d, 0x57, 3, DungeonReward.Compass, "38692cf086bb5b364063643cf1a4e7e233f6ab2252e9de6021307b8208b217e7");
        VerifyChest(Game.Ages, 0x56, 0x69, 3, DungeonReward.Compass, nativeDigest: null); // The untriggered orb must not reveal it.

        VerifyChest(Game.Ages, 0x13, 0x17, 6, null, "2588471c1644f898b02d03aab4a119c881afead725630a0aeb2ec6055982d8f4");
        VerifyChest(Game.Seasons, 0xbc, 0x1c, 0xff, null, "a247daff42dcfde0ce437cfab8fa6c8c952fee62fe4576193d6d92a97b3d11e9");

        void VerifyChest(Game game, byte index, byte tile, byte dungeon, DungeonReward? reward, string? nativeDigest)
        {
            var name = game.ToString().ToLowerInvariant();
            var movementUpgrade = reward is null && game == Game.Ages;
            var questItem = reward is null && game == Game.Seasons;
            var address = new LayoutAddress(reward is null ? (byte)5 : (byte)4, index);
            using var catalogBytes = Open("orad");
            var catalog = RoomEntryCatalog.Read(catalogBytes, game);
            var placement = catalog.ChestIn(address.Group, index) ?? throw new InvalidDataException("Missing native treasure fixture.");
            var compass = reward == DungeonReward.Compass;
            var expectedText = questItem ? 0x0470 : movementUpgrade ? 0x0436 : compass ? 0x0419 : 0x041b;
            var expectedGraphics = questItem ? 0x26 : movementUpgrade ? 0x27 : compass ? 0x41 : 0x43;
            if (placement.Reward != reward || placement.Tile != tile || placement.TextId != expectedText ||
                placement.Graphics != expectedGraphics || (placement.MovementUpgrade == MovementTreasure.MermaidSuit) != movementUpgrade ||
                (placement.QuestReward == QuestTreasure.MastersPlaque) != questItem)
                throw new InvalidDataException($"Native {game} {address} {reward} descriptor differs.");

            using var tilesetBytes = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tilesetBytes, game);
            var selected = game == Game.Ages ? tilesets.AgesRoom(address.Group, index) : tilesets.SeasonsRoom(address.Group, index, Season.Spring);
            using var layoutBytes = Open("orly");
            var layout = LayoutPack.Read(layoutBytes, game).Get(selected.Layout);
            using var metatileBytes = Open("ormt", $"-metatiles-{MetatileProperties.Key(selected)}");
            var (collision, terrain) = MetatileProperties.Read(metatileBytes, game, selected).Compose(layout, game == Game.Ages);
            var baseTile = layout.TileAt(tile & 15, tile >> 4);
            if (selected.DungeonIndex != dungeon || (baseTile == TreasureChest.ClosedMetatile) != (nativeDigest is not null))
                throw new InvalidDataException($"Unexpected native {game} {address} chest state.");

            using var walking = Open("orwk");
            using var edges = Open("orst");
            using var warps = Open("orwp");
            var ground = new LogicalRoomGround(address, selected.Tileset, collision, terrain);
            var origin = new WalkingPosition((ushort)(((tile & 15) * 16 + 8) << 8), (ushort)(((tile & 0xf0) + 18) << 8));
            var walk = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edges, game),
                WarpCatalog.Read(warps, game), _ => null, ground, origin);
            walk.EnableGroundEffects(initialFacing: 0);
            if (questItem)
            {
                using var actors = Open("orfl");
                using var dropRules = Open("orir");
                walk.EnableEncounterOpenings(_ => null, ActorMotion.Read(actors, game), new OracleRandom(0x5070),
                    default, ItemDropRules.Read(dropRules, game), [GameplayProgress.OpeningStoryComplete]);
                walk.GrantEssence(3);
            }
            walk.EnableChests(FindChest);
            if (walk.Chest is not { IsOpen: false, BlocksControl: false } chest)
                throw new InvalidDataException($"Native {game} {address} chest was not admitted.");
            walk.Tick(DPad.None);
            walk.Tick(DPad.None, ItemButtons.A);
            if (nativeDigest is null)
            {
                if (chest.IsOpen || chest.BlocksControl || walk.CollectedRoomFlags != 0 || walk.DungeonItems.HasCompass(dungeon))
                    throw new InvalidDataException("The Grotto chest appeared before the orb puzzle.");
                return;
            }

            var end = compass ? 16 : 34;
            var awardMask = questItem ? 16 : movementUpgrade ? 4 : 1 << dungeon;
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 1; tick <= end; tick++)
            {
                if (tick != 1)
                    walk.Tick(DPad.Right);
                if (walk.Position != origin || !chest.IsOpen || !chest.BlocksControl ||
                    walk.CollectedRoomFlags != 0x20 || chest.TextRequested != (tick == end))
                    throw new InvalidDataException($"Native {game} {address} chest opening differs at {tick}.");
                var position = chest.DisplayPosition.GetValueOrDefault();
                writer.Write(position.Y);
                writer.Write(position.X);
                var granted = Granted();
                if (granted != (tick == end ? awardMask : 0) || Bits(walk.DungeonItems, !compass) != 0 ||
                    (movementUpgrade && (Bits(walk.DungeonItems, compass) != 0 || walk.HasFlippers != (tick == end))) ||
                    (questItem && (walk.HasFlippers || walk.Inventory.A != 0 || walk.Inventory.B != 0 || walk.CanSaveProgress)) ||
                    walk.DungeonItems.HasMap(dungeon) || walk.DungeonItems.Keys.Count(dungeon) != 0)
                    throw new InvalidDataException($"Native {game} {address} chest award differs at {tick}.");
                writer.Write(granted);
                writer.Write(chest.TextRequested);
            }

            var actual = Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant();
            if (actual != nativeDigest)
                throw new InvalidDataException($"Native {game} {address} chest presentation differs: {actual}.");
            using var artwork = Open("orti", $"-treasure-{placement.Graphics:x2}");
            if (!TreasureArtwork.Read(artwork, placement.Graphics).Any(value => value != 0))
                throw new InvalidDataException($"Native {reward} art was empty.");
            using var textBytes = Open("ordg", $"-text-{placement.TextId:x4}");
            var textbox = NativeTextbox.Read(textBytes, placement.Text);
            textbox.Open();
            var updates = 0;
            while (textbox.IsOpen && updates < 800)
            {
                textbox.Tick(textbox.AwaitsInput);
                updates++;
            }
            if (updates != (questItem ? 356 : movementUpgrade ? 758 : compass ? 581 : 164))
                throw new InvalidDataException($"Native {game} {reward} text length differed: {updates}.");

            walk.Tick(DPad.None, itemTextClosed: true);
            walk.EnableChests(FindChest); // Re-admission reads the existing room's chest journal.
            walk.Tick(DPad.None, ItemButtons.A);
            if (walk.Chest is not { IsOpen: true, BlocksControl: false } ||
                Granted() != awardMask || walk.DungeonItems.Keys.Count(dungeon) != 0)
                throw new InvalidDataException($"The {game} {address} treasure repeated after returning.");

            if (questItem)
            {
                var encoded = walk.CaptureProgress().Encode();
                var progress = GameplayProgress.Decode(encoded, game);
                if (encoded[4] != 8 || progress.Quest.Essences != 4 ||
                    !progress.Quest.Contains(QuestTreasure.MastersPlaque) || progress.Hero.Flippers ||
                    progress.RoomFlagsAt(address) != 0x20)
                    throw new InvalidDataException("A chest-earned quest item did not persist.");
                using var savedWalkFile = Open("orwk");
                using var savedEdges = Open("orst");
                using var savedWarps = Open("orwp");
                var hub = ground with { Address = progress.Landing.Room };
                var saved = new LogicalRoomWalk(GroundWalking.Read(savedWalkFile, game), OverworldEdges.Read(savedEdges, game),
                    WarpCatalog.Read(savedWarps, game), _ => null, hub, progress.Landing.Position);
                saved.RestoreProgress(progress);
                if (!saved.HasQuestTreasure(QuestTreasure.MastersPlaque) || saved.HasFlippers)
                    throw new InvalidDataException("The real chest prize was not retained on session restore.");
            }

            byte Granted() => questItem ? (byte)(walk.HasQuestTreasure(QuestTreasure.MastersPlaque) ? awardMask : 0)
                : movementUpgrade ? (byte)(walk.HasMermaidSuit ? awardMask : 0) : Bits(walk.DungeonItems, compass);

            RoomChestAdmission? FindChest(LogicalRoomGround _) => new(placement, baseTile, dungeon);
            Stream Open(string extension, string key = "") => File.OpenRead(Path.Combine(directory, $"{name}{key}.{extension}"));
        }

        static byte Bits(DungeonInventory inventory, bool compass)
        {
            byte bits = 0;
            for (byte dungeon = 0; dungeon < 8; dungeon++)
                if (compass ? inventory.HasCompass(dungeon) : inventory.HasBossKey(dungeon))
                    bits |= (byte)(1 << dungeon);
            return bits;
        }
    }
}
