using System.Security.Cryptography;
using Oracle.Core;

internal static class BraceletChecks
{
    internal static void Verify(string directory)
    {
        using var entryPack = Open("ages.orad");
        var entry = RoomEntryCatalog.Read(entryPack, Game.Ages).MakuPath(MakuWalk.NorthPathRoom);
        using var collisionPack = Open($"ages-collision-{entry.Variant}.orcl");
        var room = RoomCollision.Read(collisionPack, Game.Ages, entry);
        using var walkPack = Open("ages.orwk");
        var walking = GroundWalking.Read(walkPack, Game.Ages);
        using var linkPack = Open("ages.orlw");
        var link = LinkWalkSprite.Read(linkPack, Game.Ages);
        using var throwPack = Open("ages-maku-bracelet-throw.orbt");
        var throwCapture = MakuBraceletThrowCapture.Read(throwPack);
        using var referencePack = Open("ages-maku-bracelet.orbr");
        var capture = MakuBraceletCapture.Read(referencePack);
        Require(capture.Traces.Count == 6, "Missing a native input scenario.");
        Require(Hash(capture.FloorRgb) == "c3a124b067c81f18f1446a91713c8666000977ae8e71460683b55081fa80229d",
            "Wrong original floor pixels.");
        using var art = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var pose in capture.PosesRgba)
            art.AppendData(pose);
        Require(Convert.ToHexString(art.GetHashAndReset()).ToLowerInvariant() ==
            "454425acd804dd120f07c0b25713132161705a4f7091c5a74384fdfe7c16aff3", "Wrong original item poses.");

        using var trace = new MemoryStream();
        using var writer = new BinaryWriter(trace);
        var scenario = 0;
        foreach (var samples in capture.Traces)
        {
            var lift = new BraceletLift(walking, room, link, throwCapture.Metatiles, entry.Layout.Index, MakuBraceletCapture.Start, capture.Placement);
            writer.Write((byte)samples.Length);
            for (var tick = 0; tick < samples.Length; tick++)
            {
                var sample = samples[tick];
                lift.Tick((DPad)(sample.Keys & 0xf0), (sample.Keys & 1) != 0);
                var actual = new BraceletSample(sample.Keys, lift.Stage, lift.CurrentTile, lift.StoneCollision,
                    (byte)(lift.Position.X >> 8), (byte)(lift.Position.Y >> 8), lift.StoneHeight);
                Require(sample == actual, $"Bracelet scenario {scenario}, tick {tick}: expected {sample}, got {actual}.");
                writer.Write(sample.Keys);
                writer.Write((byte)sample.Stage);
                writer.Write(sample.Tile);
                writer.Write(sample.Collision);
                writer.Write(sample.X);
                writer.Write(sample.Y);
                writer.Write(sample.StoneHeight);
            }
            Require(room.Tiles[capture.Placement.Tile] == 15, "A lifted stone mutated its imported collision snapshot.");
            scenario++;
        }
        Require(Hash(trace.ToArray()) == "4e1368e05ae02325e339d2b5203b3aa9d66156de7a74493d034f68738c39672b",
            "Wrong native bracelet input traces.");

        VerifyThrows(walking, room, link, throwCapture, entry.Layout.Index, capture.Placement);
        VerifySharedRoom(directory, walking, link, capture, throwCapture);
        using var sharedArt = Open("ages-bracelet-stone.orbl");
        var artwork = BraceletArtwork.Read(sharedArt);
        for (var frame = 0; frame < BraceletArtwork.LiftFrames; frame++)
            Require(artwork.Lift(frame).SequenceEqual(capture.PosesRgba[frame]), "Shared lift pose differs from the native capture.");
        for (var facing = 0; facing < 4; facing++)
        {
            for (var frame = 0; frame < BraceletArtwork.CarryFrames; frame++)
                Require(artwork.Carry(facing, frame).SequenceEqual(capture.PosesRgba[BraceletArtwork.LiftFrames + facing * BraceletArtwork.CarryFrames + frame]),
                    "Shared carry pose differs from the native capture.");
            for (var frame = 0; frame < BraceletArtwork.ThrowFrames; frame++)
                Require(artwork.Throw(facing, frame).SequenceEqual(throwCapture.PosesRgba[1 + facing * BraceletArtwork.ThrowFrames + frame]),
                    "Shared throw pose differs from the native capture.");
        }
        Require(artwork.Stone.SequenceEqual(throwCapture.PosesRgba[0]), "Shared stone differs from the native capture.");
        for (var frame = 0; frame < BraceletArtwork.DebrisFrames; frame++)
            Require(artwork.Debris(frame).SequenceEqual(throwCapture.PosesRgba[1 + 4 * BraceletArtwork.ThrowFrames + frame]),
                "Shared debris pose differs from the native capture.");

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    private static void VerifySharedRoom(string directory, GroundWalking walking, LinkWalkSprite link,
        MakuBraceletCapture capture, MakuBraceletThrowCapture throwing)
    {
        var address = new LayoutAddress(4, 3);
        using var tilesetPack = Open("ages.orat");
        var selection = RoomTilesetCatalog.Read(tilesetPack, Game.Ages).AgesRoom(address.Group, address.Index);
        using var layoutPack = Open("ages.orly");
        var layout = LayoutPack.Read(layoutPack, Game.Ages).Get(selection.Layout);
        using var propertiesPack = Open($"ages-metatiles-{MetatileProperties.Key(selection)}.ormt");
        var properties = MetatileProperties.Read(propertiesPack, Game.Ages, selection);
        var (collision, terrain) = properties.Compose(layout, true);
        var room = new LogicalRoomGround(address, selection.Tileset, collision, terrain);
        using var rulesPack = Open("ages.orbk");
        var rules = BreakableTiles.Read(rulesPack, Game.Ages);
        using var edgesPack = Open("ages.orst");
        var edges = OverworldEdges.Read(edgesPack, Game.Ages);
        using var warpPack = Open("ages.orwp");
        var warps = WarpCatalog.Read(warpPack, Game.Ages);
        var source = capture.Placement.Tile;

        LogicalRoomWalk Start()
        {
            var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, room, MakuBraceletCapture.Start);
            walk.EnableGroundEffects(initialFacing: 0);
            walk.EnableBracelet(link, rules, _ => new(layout, selection.CollisionIndex, properties));
            walk.Inventory.Grant(InventoryItem.Bracelet, 1);
            return walk;
        }

        for (var scenario = 0; scenario < capture.Traces.Count; scenario++)
        {
            var walk = Start();
            var samples = capture.Traces[scenario];
            for (var tick = 0; tick < samples.Length; tick++)
            {
                var sample = samples[tick];
                walk.Tick((DPad)(sample.Keys & 0xf0), (sample.Keys & 1) != 0 ? ItemButtons.B : ItemButtons.None);
                var tile = walk.ChangedTiles.GetValueOrDefault((int)source, capture.Placement.Metatile);
                var actual = new BraceletSample(sample.Keys, walk.BraceletStage, tile, walk.Collisions[source],
                    (byte)(walk.Position.X >> 8), (byte)(walk.Position.Y >> 8), walk.BraceletStoneHeight);
                Require(sample == actual, $"Shared bracelet scenario {scenario}, tick {tick}: expected {sample}, got {actual}.");
            }
        }

        for (var scenario = 0; scenario < throwing.Traces.Count; scenario++)
        {
            var walk = Start();
            var samples = throwing.Traces[scenario];
            for (var tick = 0; tick < samples.Length; tick++)
            {
                var sample = samples[tick];
                walk.Tick((DPad)(sample.Keys & 0xf0), (sample.Keys & 1) != 0 ? ItemButtons.B : ItemButtons.None);
                var actual = new BraceletThrowSample(sample.Keys, (byte)walk.Facing, walk.BraceletThrowFrame is not null,
                    walk.Position, walk.ThrownStone, walk.StoneDebris);
                Require(sample == actual, $"Shared bracelet throw scenario {scenario}, tick {tick}: expected {sample}, got {actual}.");
            }
        }

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    private static void VerifyThrows(GroundWalking walking, RoomCollision room, LinkWalkSprite link,
        MakuBraceletThrowCapture capture, byte roomIndex, LiftableStonePlacement stone)
    {
        Require(capture.Traces.Count == 10, "Missing a native throw scenario.");
        using var art = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var pose in capture.PosesRgba)
            art.AppendData(pose);
        Require(Convert.ToHexString(art.GetHashAndReset()).ToLowerInvariant() ==
            "7fab57959c0e1484b5245519089b24e9c301561c9106a2ccc2d99511b16d732e", "Wrong original throw pictures.");

        var scenario = 0;
        using var trace = new MemoryStream();
        using var writer = new BinaryWriter(trace);
        foreach (var samples in capture.Traces)
        {
            var lift = new BraceletLift(walking, room, link, capture.Metatiles, roomIndex, MakuBraceletCapture.Start, stone);
            writer.Write((byte)samples.Length);
            for (var tick = 0; tick < samples.Length; tick++)
            {
                var sample = samples[tick];
                lift.Tick((DPad)(sample.Keys & 0xf0), (sample.Keys & 1) != 0);
                var actual = new BraceletThrowSample(sample.Keys, (byte)lift.Facing, lift.ThrowFrame is not null,
                    lift.Position, lift.Flight, lift.Debris);
                Require(sample == actual, $"Bracelet throw scenario {scenario}, tick {tick}: expected {sample}, got {actual}.");
                writer.Write(actual.Keys);
                writer.Write(actual.Facing);
                writer.Write(actual.Throwing);
                writer.Write(actual.Link.Y);
                writer.Write(actual.Link.X);
                writer.Write(actual.Flight.HasValue);
                writer.Write(actual.Flight?.Position.Y ?? (ushort)0);
                writer.Write(actual.Flight?.Position.X ?? (ushort)0);
                writer.Write(actual.Flight?.Z ?? (short)0);
                writer.Write(actual.Debris.HasValue);
                writer.Write(actual.Debris?.X ?? (byte)0);
                writer.Write(actual.Debris?.Y ?? (byte)0);
            }
            scenario++;
        }
        Require(Hash(trace.ToArray()) == "d0f2faae1dc9436899b0c0a91c2afd16254001c3dbd5fa6675546ecb06819d28",
            "Wrong native throw trace.");
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static void Require(bool matches, string message)
    {
        if (!matches)
            throw new InvalidOperationException(message);
    }
}
