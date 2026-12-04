using Oracle.Core;
using System.Security.Cryptography;

internal static class RoomLoadChecks
{
    internal static void VerifyRescuedTree(string directory)
    {
        const Game game = Game.Ages;
        var tree = new LayoutAddress(0, 0x38);
        var town = new LayoutAddress(0, 0x48);
        var savedExterior = new LayoutAddress(1, 0x48);
        using var entryPack = Open("ages.orad");
        var entries = RoomEntryCatalog.Read(entryPack, game);
        using var rulePack = Open("ages.orlr");
        var rules = RoomLoadRules.Read(rulePack, game);
        using var tilesetPack = Open("ages.orat");
        var tilesets = RoomTilesetCatalog.Read(tilesetPack, game);
        using var layoutPack = Open("ages.orly");
        var layouts = LayoutPack.Read(layoutPack, game);
        var rooms = new Dictionary<LayoutAddress, LogicalRoomGround>();
        foreach (var address in new[] { tree, town })
        {
            var active = rules.ActiveMask(address, room => room == savedExterior ? (byte)1 : (byte)0, flag => flag == 0x12);
            var baseline = tilesets.AgesRoom(address.Group, address.Index);
            var selected = rules.Select(address, baseline, active, swapped: false);
            var layout = rules.Apply(layouts.Get(selected.Layout), active);
            var expected = entries.MakuPassage(address.Index);
            if (selected.Layout != expected.Layout || selected.Tileset != expected.Tileset)
                throw new InvalidDataException($"Conditional room admission did not match {address}.");
            using var atlasBytes = Open($"ages-atlas-{TilesetAtlas.Key(selected.Tileset)}.orta");
            var rgb = TilesetAtlas.Read(atlasBytes, game, selected.Tileset).RenderRgb(layout);
            using var backgroundBytes = Open($"ages-bg-{expected.Variant}.orbg");
            if (!rgb.SequenceEqual(RoomBackground.Read(backgroundBytes, game, expected).RenderRgb()))
                throw new InvalidDataException($"Conditional background did not match {address}.");
            using var propertyBytes = Open($"ages-metatiles-{MetatileProperties.Key(selected)}.ormt");
            var (collision, terrain) = MetatileProperties.Read(propertyBytes, game, selected).Compose(layout, false);
            using var collisionBytes = Open($"ages-collision-{expected.Variant}.orcl");
            if (!collision.Tiles.SequenceEqual(RoomCollision.Read(collisionBytes, game, expected).Tiles))
                throw new InvalidDataException($"Conditional collision did not match {address}.");
            rooms.Add(address, new(address, selected.Tileset, collision, terrain));
        }

        using var walking = Open("ages.orwk");
        using var edgePack = Open("ages.orst");
        using var warpPack = Open("ages.orwp");
        var walk = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edgePack, game),
            WarpCatalog.Read(warpPack, game), address => rooms.GetValueOrDefault(address), rooms[tree], new(0x5000, 0x6800));
        walk.EnableGroundEffects(initialFacing: 2);
        walk.EnableVerticalWarpWalks(room => entries.EdgeWarpsIn(room.Group, room.Index));
        using var trace = new MemoryStream();
        using var writer = new BinaryWriter(trace);
        for (var tick = 0; tick < 116; tick++)
        {
            var down = (walk.Room.Address == tree) != walk.DoorwayActive;
            walk.Tick(down ? DPad.Down : DPad.Up);
            writer.Write(walk.Position.Y);
            writer.Write(walk.Position.X);
            writer.Write(walk.Room.Address.Index);
            writer.Write(walk.EdgeWarpProofPhase);
        }
        var actual = Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant();
        if (actual != "4e1270238396be7459d7f359276186fa68402ad493de97716c5b3c9cbf2af63f" ||
            walk.Room.Address != tree || walk.Position != new WalkingPosition(0x5000, 0x6500))
            throw new InvalidDataException($"Shared Tree round trip differs: {actual}, room {walk.Room.Address}, Link {walk.Position}.");

        foreach (var (variant, updates) in new (byte, int)[] { (4, 400), (7, 56) })
        {
            using var genericBytes = Open($"ages-{RoomSpriteArtwork.ResourceKey(tree, variant)}.orra");
            using var legacyBytes = Open("ages-maku-tree.ormk");
            var shared = RoomSpriteArtwork.Read(genericBytes, tree, variant);
            var legacy = MakuTreeArtwork.Read(legacyBytes, variant);
            if ((shared.Left, shared.Top, shared.Width, shared.Height) !=
                (MakuTreeArtwork.Left, MakuTreeArtwork.Top, MakuTreeArtwork.Width, MakuTreeArtwork.Height) ||
                shared.Poses.Count != legacy.PoseCount)
                throw new InvalidDataException("Room sprite bounds or pose count differs from the original.");
            for (var pose = 0; pose < legacy.PoseCount; pose++)
                if (!shared.Poses[pose].AsSpan().SequenceEqual(legacy.RenderRgba(pose)))
                    throw new InvalidDataException("The shared sprite artwork differs from the original.");
            var actor = shared.CreateAnimation();
            var reference = legacy.CreateAnimation();
            for (var tick = 0; tick < updates; tick++)
            {
                actor.Tick(admitted: true);
                reference.Tick(admitted: true);
                if (actor.Pose != reference.Pose)
                    throw new InvalidDataException("The shared sprite loop differs from the original.");
            }
            actor.Tick(admitted: false);
            actor.Tick(admitted: true);
            if (actor.Pose != 0)
                throw new InvalidDataException("The shared sprite did not restart on a new visit.");
        }

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }
}
