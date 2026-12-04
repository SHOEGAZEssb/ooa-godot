using System.Security.Cryptography;
using Oracle.Core;

internal static class MakuRupeeChecks
{
    internal static void Verify(string directory)
    {
        using var entryPack = Open("ages.orad");
        var entry = RoomEntryCatalog.Read(entryPack, Game.Ages).MakuRupeeRoom();
        using var collisionPack = Open("ages-collision-10.orcl");
        using var backgroundPack = Open("ages-bg-10.orbg");
        using var walkPack = Open("ages.orwk");
        using var rewardPack = Open("ages-maku-rupee.orrp");
        using var dialoguePack = Open("ages-maku-rupee.ordg");
        var room = RoomCollision.Read(collisionPack, Game.Ages, entry);
        var background = RoomBackground.Read(backgroundPack, Game.Ages, entry);
        var capture = RupeeRewardCapture.Read(rewardPack);
        var dialogue = NativeTextbox.Read(dialoguePack, expectedIndex: 5);
        using var terrainPack = Open("ages-terrain-10.ortr");
        var walking = GroundWalking.Read(walkPack, Game.Ages);
        var terrain = RoomTerrain.Read(terrainPack, Game.Ages, entry);
        var walk = new SideRoomRewardWalk(walking, room, terrain, new(0x6800, 0x4900), 1, capture.CreateReward(0x10));
        Require(Hash(background.RenderRgb()) == "bde51d68981161b549b2aaddab954692ec667b16721da86b9bcd3c486e537aa5",
            "The original reward room PPU pixels differ.");
        Require(Hash(room.Tiles) == "def8724cb5ff2accdd41ba67a87384d5a7163bfb675cd70f5010f3898293c43d",
            "The original reward room collisions differ.");
        Require(Hash(capture.Picture) == "59387ee6c1c22cd00ef5269acf675e89f35ad3054ceef381dcc8944c5bb5ef06",
            "The original reward pixels differ.");

        using var trace = new MemoryStream();
        using var writer = new BinaryWriter(trace);
        foreach (var sample in capture.Trace)
        {
            walk.Tick((DPad)sample.Keys);
            var reward = walk.Reward;
            var bcd = (byte)(((reward.Rupees / 10) << 4) | (reward.Rupees % 10));
            var actual = new RupeeRewardSample(sample.Keys, walk.Position, reward.ProducerActive,
                reward.TreasureState, bcd, reward.RoomFlags, reward.TextRequested);
            Require(actual == sample, $"Rupee trace at tick {trace.Length / 10}: got {actual}, expected {sample}.");
            writer.Write(actual.Keys);
            writer.Write(actual.Position.Y);
            writer.Write(actual.Position.X);
            writer.Write(actual.ProducerActive);
            writer.Write(actual.TreasureState);
            writer.Write(actual.RupeesBcd);
            writer.Write(actual.RoomFlags);
            writer.Write(actual.TextActive);
        }
        Require(Hash(trace.ToArray()) == "f90678e62cae0326e50938ab593f346c622f040070d63b2e8d6061ae61f2d67c",
            "Wrong original Rupee trace.");
        walk.Reload();
        for (var tick = 0; tick < 25; tick++)
        {
            walk.Tick(DPad.Right);
            Require(!walk.Reward.TreasureVisible && !walk.Reward.TextRequested && walk.Reward.Rupees == 30 &&
                walk.Reward.RoomFlags == 0x30, "Reload spawned a duplicate prize or lost the original flag.");
        }

        using var pixels = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (var image = 0; image < dialogue.ImageCount; image++)
            pixels.AppendData(dialogue.RenderRgb(image));
        Require(dialogue.Top == 79 && dialogue.ImageCount == 30 &&
            Convert.ToHexString(pixels.GetHashAndReset()).ToLowerInvariant() ==
            "cb25f3c2652757da9da0fada279ff149567dd8f60fe7e5bcf3ae195e04eeb23d", "The original Rupee textbox differs.");
        dialogue.Open();
        for (var tick = 0; tick < 224; tick++)
        {
            var gate = tick is 127 or 222;
            Require(dialogue.IsOpen && dialogue.AwaitsInput == gate, "The original Rupee textbox input gate differs.");
            dialogue.Tick(aOrBPressed: gate);
        }
        Require(!dialogue.IsOpen, "The last Rupee page did not close.");
        VerifySharedStart(directory, walking, capture, dialogue);

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    private static void VerifySharedStart(string directory, GroundWalking walking, RupeeRewardCapture native, NativeTextbox text)
    {
        var address = new LayoutAddress(6, 5);
        using var tilesetPack = Open("ages.orat");
        var selection = RoomTilesetCatalog.Read(tilesetPack, Game.Ages).AgesRoom(address.Group, address.Index);
        using var layoutPack = Open("ages.orly");
        var layout = LayoutPack.Read(layoutPack, Game.Ages).Get(selection.Layout);
        using var props = Open($"ages-metatiles-{MetatileProperties.Key(selection)}.ormt");
        var (collision, terrain) = MetatileProperties.Read(props, Game.Ages, selection).Compose(layout, true);
        using var mapPack = Open("ages.orst");
        using var warpPack = Open("ages.orwp");
        var room = new LogicalRoomGround(address, selection.Tileset, collision, terrain) { DungeonIndex = selection.DungeonIndex };
        using var objectPack = Open("ages.orob");
        using var scriptPack = Open("ages.orsc");
        using var treasurePack = Open("ages.orur");
        var objects = RoomObjectCatalog.Read(objectPack, Game.Ages);
        var scripts = DungeonScriptCatalog.Read(scriptPack, Game.Ages);
        var treasures = RupeeTreasureCatalog.Read(treasurePack);
        var pickup = scripts.RupeePickup(objects.Select(address.Group, address.Index), room.DungeonIndex, treasures)
            ?? throw new InvalidDataException("Missing the native side room reward.");
        var start = new WalkingPosition(0x6800, 0x4900);
        var edges = OverworldEdges.Read(mapPack, Game.Ages);
        var warps = WarpCatalog.Read(warpPack, Game.Ages);
        var walk = Start(start, facing: 1, flags: 0x10);
        var session = walk.SideViewReward ?? throw new InvalidDataException("The shared side room did not admit its reward.");
        var reward = session.Walk.Reward;
        var index = 0;
        foreach (var sample in native.Trace)
        {
            walk.Tick((DPad)sample.Keys);
            var bcd = (byte)(((walk.Rupees / 10) << 4) | (walk.Rupees % 10));
            var actual = new RupeeRewardSample(sample.Keys, walk.Position, reward.ProducerActive,
                reward.TreasureState, bcd, walk.RoomFlags, reward.TextRequested);
            Require(actual == sample, $"Shared Rupee pickup update {++index}: got {actual}, expected {sample}.");
        }
        for (var tick = session.TextTicks; tick < 224; tick++)
        {
            Require(text.IsOpen && text.AwaitsInput == (tick is 127 or 222),
                $"Shared Rupee dialogue gate differs at update {tick}.");
            walk.Tick(DPad.None, text.AwaitsInput ? ItemButtons.A : ItemButtons.None);
        }
        Require(!text.IsOpen && session.TextTicks == 224 && walk.Rupees == 30, "Shared Rupee dialogue did not close on time.");
        Require(walk.ReloadDirectSideViewReward() && walk.Position == start, "The direct side room did not reload to its starting point.");
        for (var tick = 0; tick < 25; tick++)
        {
            walk.Tick(DPad.Right);
            Require(!reward.TreasureVisible && !reward.TextRequested && walk.Rupees == 30 &&
                walk.RoomFlags == 0x30, "Shared-room reload duplicated the reward or reset its state.");
        }

        var ladder = Start(new(0x2800, 0x0800), facing: 2, flags: 0);
        var steps = StairRewardRouteInput.Frames;
        for (var tick = 0; tick < 245; tick++)
            ladder.Tick(steps[tick]);
        Require(ladder.Position == new WalkingPosition(0x7c00, 0x4900) &&
            ladder.SideViewReward?.Text.IsOpen == true && ladder.Rupees == 30 && ladder.RoomFlags == 0x20,
            "The shared direct ladder approach did not reach the native reward without the fixture flag.");
        for (var tick = 0; tick < 224; tick++)
            ladder.Tick(DPad.None, text.AwaitsInput ? ItemButtons.A : ItemButtons.None);
        for (var tick = 469; tick < 716; tick++)
            ladder.Tick(steps[tick]);
        Require(ladder.Room.Address == address && ladder.Position == new WalkingPosition(0x2800, 0x0600) &&
            ladder.Rupees == 30, "The standalone ladder return differed or started an unprovided stair departure.");

        LogicalRoomWalk Start(WalkingPosition position, int facing, byte flags)
        {
            var visit = new LogicalRoomWalk(walking, edges, warps, _ => null, room, position);
            visit.EnableGroundEffects(initialFacing: facing);
            visit.SeedRoomFlags(flags);
            visit.EnableSideViewRewards(_ => new(pickup, text));
            visit.StartSideViewRoom();
            return visit;
        }

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    internal static void VerifyLadders(string directory)
    {
        using var entryPack = Open("ages.orad");
        var entry = RoomEntryCatalog.Read(entryPack, Game.Ages).MakuRupeeRoom();
        using var collisionPack = Open($"ages-collision-{entry.Variant}.orcl");
        using var terrainPack = Open($"ages-terrain-{entry.Variant}.ortr");
        using var walkPack = Open("ages.orwk");
        using var rewardPack = Open("ages-maku-rupee.orrp");
        var collision = RoomCollision.Read(collisionPack, Game.Ages, entry);
        var terrain = RoomTerrain.Read(terrainPack, Game.Ages, entry);
        var walking = GroundWalking.Read(walkPack, Game.Ages);
        var capture = RupeeRewardCapture.Read(rewardPack);
        var walk = new SideRoomRewardWalk(walking, collision, terrain, new(0x2800, 0x0800), 2, capture.CreateReward());

        using var route = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Run(walk, route, (DPad.Down, 113), (DPad.Right, 64), (DPad.Up, 48), (DPad.Right, 20));
        Require(walk.Position == new WalkingPosition(0x7c00, 0x4900) &&
            walk.Reward.RoomFlags == 0x20 && walk.Reward.Rupees == 30 && walk.Reward.TextRequested,
            "The original ladder approach did not admit the shared reward without the fixture's test flag.");
        walk.Reward.CloseText();
        Run(walk, route, (DPad.Left, 20), (DPad.Down, 48), (DPad.Left, 64), (DPad.Up, 115));
        Require(walk.Position == new WalkingPosition(0x2800, 0x0600) &&
            Convert.ToHexString(route.GetHashAndReset()).ToLowerInvariant() ==
            "c2d572808059d516bdbfffdb092867f2a0863e2ed822fd86a358c64d91aabbbd",
            "The 492-update movement trace from the stairs to the reward and back differs.");

        using var fall = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var walkOff = new SideRoomRewardWalk(walking, collision, terrain, new(0x2800, 0x0800), 2, capture.CreateReward());
        Run(walkOff, fall, (DPad.Down, 113), (DPad.Right, 64), (DPad.Up, 16), (DPad.Left, 20), (DPad.None, 40));
        Require(walkOff.Position == new WalkingPosition(0x5000, 0x79e0) && !walkOff.Movement.Airborne &&
            Convert.ToHexString(fall.GetHashAndReset()).ToLowerInvariant() ==
            "64131bc16120fdd19bcc94a189adf6acc8dc86f68acee67d0262623d2237da5d",
            "The 253-update ladder release and fractional landing trace differs.");

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));

        static void Run(SideRoomRewardWalk walk, IncrementalHash hash, params (DPad Buttons, int Ticks)[] input)
        {
            foreach (var (buttons, ticks) in input)
            for (var tick = 0; tick < ticks; tick++)
            {
                walk.Tick(buttons);
                var (x, y) = walk.Position;
                var motion = walk.Movement;
                hash.AppendData([(byte)buttons, (byte)y, (byte)(y >> 8), (byte)x, (byte)(x >> 8),
                    motion.CenterTile, motion.LowerTile, motion.Walls, motion.Angle, (byte)motion.Facing,
                    (byte)(motion.Climbing ? 1 : 0), (byte)(motion.Airborne ? 2 : 0)]);
            }
        }
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static void Require(bool matches, string message)
    {
        if (!matches)
            throw new InvalidOperationException(message);
    }
}
