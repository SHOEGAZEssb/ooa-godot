using System.Security.Cryptography;
using Oracle.Core;

internal static class GashaPlantingChecks
{
    internal static void Verify(string directory)
    {
        Verify(Game.Ages, new(1, 0x55), 0x21, 0x22, 3, DPad.Left, 4, 0xd2);
        Verify(Game.Seasons, new(0, 0x1f), 0x21, 0x41, 0, DPad.Up, 16, 0xe0);

        void Verify(Game game, LayoutAddress address, byte soil, byte start, int facing, DPad movement, int approach, byte emptyArt)
        {
            var name = game.ToString().ToLowerInvariant();
            using var objects = Open("orob");
            var catalog = RoomObjectCatalog.Read(objects, game);
            using var tilePack = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tilePack, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(address.Group, address.Index)
                : tilesets.SeasonsRoom(address.Group, address.Index, Season.Spring);
            using var layoutBytes = Open("orly");
            var layout = LayoutPack.Read(layoutBytes, game).Get(choice.Layout);
            using var metatileBytes = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var properties = MetatileProperties.Read(metatileBytes, game, choice);
            var (collisions, terrain) = properties.Compose(layout, false);
            var ground = new LogicalRoomGround(address, choice.Tileset, collisions, terrain);
            using var walkingBytes = Open("orwk");
            using var edgeBytes = Open("orst");
            using var warpBytes = Open("orwp");
            var walking = GroundWalking.Read(walkingBytes, game);
            var edges = OverworldEdges.Read(edgeBytes, game);
            var warps = WarpCatalog.Read(warpBytes, game);
            foreach (bool? plant in new bool?[] { null, false, true })
            {
                var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, RoomTileState.CellCenter(start));
                walk.EnableGroundEffects(initialFacing: facing);
                using var intro = Open("ordg", "-text-3900");
                using var cursor = Open("orcp", "-choice-3900");
                using var refusal = Open("ordg", "-text-3909");
                var prompt = NativeChoicePrompt.Read(NativeTextbox.Read(intro, 0), cursor);
                var noSeeds = NativeTextbox.Read(refusal, 9);
                walk.EnableGashaPlanting(catalog, 0, _ => new(layout, choice.CollisionIndex, properties), prompt, noSeeds);
                if (plant is not null)
                    walk.Inventory.AddGashaSeeds(10);
                for (var tick = 0; tick < approach; tick++)
                    walk.Tick(movement);
                walk.Tick(DPad.None, ItemButtons.A);
                Check(walk.GashaText == (plant is null ? noSeeds : prompt.Introduction), "opened original input prompt");
                var position = walk.Position;
                var textUpdates = 0;
                while (walk.GashaText is { IsOpen: true } box && textUpdates < 700)
                {
                    if (box.AwaitsInput)
                        walk.Tick(DPad.None);
                    walk.Tick(DPad.None, box.AwaitsInput ? ItemButtons.A : ItemButtons.None);
                    textUpdates++;
                    Check(walk.Position == position, "modal input lock");
                }
                Check(textUpdates == (plant is null ? 315 : 340), $"original typing timeline ({textUpdates})");
                if (plant is not null)
                {
                    Check(walk.GashaPrompt is { IsChoosing: true, AcceptSelected: true }, "default cursor");
                    if (plant == false)
                    {
                        walk.Tick(DPad.None, ItemButtons.B);
                        Check(walk.GashaPrompt is { IsChoosing: true, AcceptSelected: false }, "B selects No without confirming");
                    }
                    walk.Tick(DPad.None);
                    walk.Tick(DPad.None, ItemButtons.A);
                    Check(walk.GashaPrompt?.CloseFrames == 3 && walk.Inventory.GashaSeeds == 10, "confirmation delay");
                    for (var tick = 0; tick < 3; tick++)
                        walk.Tick(DPad.None);
                }
                Check(walk.Inventory.GashaSeeds == (plant == true ? 9 : plant == false ? 10 : 0), "seed stock");
                Check(walk.ChangedTiles.GetValueOrDefault(soil, emptyArt) == (plant == true ? 0xf5 : emptyArt) &&
                    walk.Collisions[soil] == 0, "live soil presentation");
                var freshTiles = new RoomTileState(collisions);
                walk.RestorePlantedGashaSoil(freshTiles);
                Check(freshTiles.MetatileOr(soil, emptyArt) == (plant == true ? 0xf5 : emptyArt) &&
                    freshTiles.Collisions[soil] == 0, "room-load restoration");
                if (plant == true)
                {
                    walk.EnableGashaPlanting(catalog, 0, _ => new(layout, choice.CollisionIndex, properties), prompt, noSeeds);
                    walk.Tick(DPad.None, ItemButtons.A);
                    Check(walk.GashaText is null && walk.Inventory.GashaSeeds == 9, "no double planting");
                }
            }

            using var growthBytes = Open("orgg");
            var growth = GashaGrowthRules.Read(growthBytes, game);
            var expected = game == Game.Ages ? new byte[] { 0x4e, 0x4f, 0x5e, 0x5f } : new byte[] { 0x75, 0x76, 0x85, 0x86 };
            var plot = game == Game.Ages ? 12 : 0;
            using var nutBytes = Open("orgn", "-gasha-nut");
            var nut = GashaNutArtwork.Read(nutBytes, game);
            Check(Convert.ToHexString(SHA256.HashData(nut.Pixels)).ToLowerInvariant() ==
                "155b9da40504b47369f850400c3a2cf66754185fda610b2923307cb9df0ff58c", "both ROMs' exact ripe nut sprite");
            foreach (var (planted, kills) in new (bool, byte)[] { (true, 19), (true, 20), (true, 39), (true, 40), (false, 40) })
            {
                var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, RoomTileState.CellCenter(start));
                using var intro = Open("ordg", "-text-3900");
                using var cursor = Open("orcp", "-choice-3900");
                using var refusal = Open("ordg", "-text-3909");
                var counters = new byte[GashaGrowth.SpotCount];
                counters[plot] = kills;
                walk.RestoreGashaPlots(planted ? (ushort)(1 << plot) : (ushort)0, counters);
                walk.EnableGashaPlanting(catalog, 0, _ => new(layout, choice.CollisionIndex, properties),
                    NativeChoicePrompt.Read(NativeTextbox.Read(intro, 0), cursor), NativeTextbox.Read(refusal, 9), growth);
                if (!planted)
                    Check(walk.ChangedTiles.Count == 0, "an unplanted plot does not grow");
                else if (kills == 19)
                    Check(walk.ChangedTiles.Count == 1 && walk.ChangedTiles[soil] == 0xf5 && walk.Collisions[soil] == 0, "walkable sprout");
                else
                {
                    int[] tiles = [soil - 16, soil - 15, soil, soil + 1];
                    Check(walk.ChangedTiles.Count == 4 && tiles.Select(tile => walk.ChangedTiles[tile]).SequenceEqual(expected) &&
                        tiles.All(tile => walk.Collisions[tile] == 15), "native solid tree at twenty defeats");
                }
                var expectNut = planted && kills >= 40;
                Check(expectNut ? walk.GashaNuts is [{ Position: { X: 0x2000, Y: 0x2000 }, PartSlot: 0 } ripe] && ripe.Plot == plot
                    : walk.GashaNuts.Count == 0, "native nut admission, position, and room part");
                walk.RestoreGashaPlots(planted ? (ushort)(1 << plot) : (ushort)0, counters);
                Check(!expectNut || walk.GashaNuts is [{ PartSlot: 0 }], "reloading the entry does not duplicate its part");
            }

            VerifyFirstHarvest();

            void VerifyFirstHarvest()
            {
                var spawn = game == Game.Ages ? new WalkingPosition(0x3600, 0x2400) : new WalkingPosition(0x2000, 0x3200);
                var direction = game == Game.Ages ? 3 : 0;
                var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, spawn);
                using var swordBytes = Open("orsw", "-link-swing");
                using var motionBytes = Open("orfl");
                using var drops = Open("orir");
                using var rules = Open("orgh");
                using var intro = Open("ordg", "-text-3900");
                using var cursor = Open("orcp", "-choice-3900");
                using var refusal = Open("ordg", "-text-3909");
                using var pickup = Open("ordg", "-text-3901");
                using var ring = Open("ordg", "-text-3904");
                var motion = ActorMotion.Read(motionBytes, game);
                var random = new OracleRandom(0x5070);
                walk.EnableSword(LinkSwordArtwork.Read(swordBytes, game), direction);
                walk.EnableEncounterOpenings(_ => null, motion, random, default, ItemDropRules.Read(drops, game),
                    [GameplayProgress.OpeningStoryComplete]);
                walk.EnableGashaPlanting(catalog, 0, _ => new(layout, choice.CollisionIndex, properties),
                    NativeChoicePrompt.Read(NativeTextbox.Read(intro, 0), cursor), NativeTextbox.Read(refusal, 9), growth);
                walk.EnableGashaHarvest(GashaHarvestRules.Read(rules, game), motion, random,
                    NativeTextbox.Read(pickup, 1), NativeTextbox.Read(ring, 4));
                var counters = new byte[GashaGrowth.SpotCount];
                counters[plot] = 40;
                walk.RestoreGashaPlots((ushort)(1 << plot), counters);

                using var trace = new BinaryReader(Open("orhf", "-gasha-first-harvest"));
                Check(trace.ReadBytes(5).AsSpan().SequenceEqual("ORHF\x01"u8) && trace.ReadByte() == (byte)game,
                    "native first-cut trace header");
                var launch = trace.ReadByte();
                var caught = trace.ReadByte();
                for (var tick = 0; tick <= caught; tick++)
                {
                    var state = trace.ReadByte();
                    var position = new WalkingPosition(trace.ReadUInt16(), trace.ReadUInt16());
                    var z = trace.ReadInt16();
                    walk.Tick(DPad.None, swordHeld: tick == 0);
                    Check(walk.Position == spawn, $"Link holds position throughout native sword pickup update {tick}");
                    Check(walk.ControlsLocked == (tick >= launch), $"native pickup lock update {tick}");
                    Check(state switch
                    {
                        3 => walk.GashaNuts.Count == 1 && walk.FlyingGashaNut is null,
                        4 => walk.GashaNuts.Count == 0 && walk.FlyingGashaNut == (position, z),
                        5 => walk.GashaNuts.Count == 0 && walk.FlyingGashaNut is null && walk.GashaHarvestText is { IsOpen: true },
                        _ => false,
                    }, $"native first-cut actor state {state} at {tick}: {walk.FlyingGashaNut} versus {position}/{z}");
                }

                for (var tick = 0; tick < 1000 && !walk.HoldingGashaRing; tick++)
                    walk.Tick(DPad.None, tick % 2 == 0 && walk.GashaHarvestText?.AwaitsInput == true ? ItemButtons.A : ItemButtons.None);
                Check(walk.HoldingGashaRing && walk.Rings.Rings.SequenceEqual(new byte[] { 0x2c }) && random.State == 0xf161,
                    "one real ring from the native first-harvest table");
                for (var tick = 0; tick < 1000 && walk.GashaHarvestText is not null; tick++)
                    walk.Tick(DPad.None, tick % 2 == 0 && walk.GashaHarvestText?.AwaitsInput == true ? ItemButtons.A : ItemButtons.None);
                for (var tick = 0; tick < 80; tick++)
                {
                    Check(walk.ControlsLocked, $"native tree shrink lock {tick}");
                    walk.Tick(DPad.None);
                }
                Check(walk.CanSaveProgress && walk.GashaNuts.Count == 0, "tree removal clears the room lock");
                var saved = GameplayProgress.Decode(walk.CaptureProgress().Encode(), game);
                Check(saved.FirstGashaHarvestDone && saved.Hero.PlantedSoil == 0 &&
                    saved.Rings.SequenceEqual(new byte[] { 0x2c }), "native ring and harvested plot survive a checkpoint");
            }

            void Check(bool success, string detail)
            {
                if (!success)
                    throw new InvalidDataException($"Native {game} {address} Gasha soil differs: {detail}.");
            }

            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + extension));
        }
    }
}
