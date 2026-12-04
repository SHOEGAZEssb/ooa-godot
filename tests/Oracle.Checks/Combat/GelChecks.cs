using Oracle.Core;
using System.Buffers.Binary;
using System.Security.Cryptography;

internal static class GelChecks
{
    internal static void Verify(string directory)
    {
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        using var itemPack = Open("ages.orir");
        var itemDrops = ItemDropRules.Read(itemPack, Game.Ages);
        using var entries = Open("ages.orad");
        var catalog = RoomEntryCatalog.Read(entries, Game.Ages);
        var entry = catalog.PastMakuInterior(0x0b);
        using var layouts = Open("ages.orly");
        var layout = LayoutPack.Read(layouts, Game.Ages).Get(entry.Layout);
        using var collisions = Open($"ages-collision-{entry.Variant}.orcl");
        var room = RoomCollision.Read(collisions, Game.Ages, entry);
        using var capture = Open("ages-gels.orge");
        var art = GelArtwork.Read(capture);
        Require(Hash(art.Trace) == "bb2c0d5db6bd5416b5ce3faaa4efcc7246f2f79f666ae2799de026b3268381a4" &&
            Hash(art.Poses.SelectMany(pose => pose).ToArray()) == "47fdb6234096a5d4af9940f072ef0b6863e7562349a86db6dc919d119954d5fb",
            "The original motion or CGB pose capture differs.");
        using var motionPack = Open("ages.orfl");
        var motion = ActorMotion.Read(motionPack, Game.Ages);
        using var objectPack = Open("ages.orob");
        using var surfacePack = Open("ages.orsp");
        using var walkingPack = Open("ages.orwk");
        using var terrainPack = Open($"ages-terrain-{entry.Variant}.ortr");
        using var edgePack = Open("ages.orst");
        using var warpPack = Open("ages.orwp");
        var objects = RoomObjectCatalog.Read(objectPack, Game.Ages);
        var surfaces = EnemySpawnSurfaces.Read(surfacePack, Game.Ages);
        var random = new OracleRandom(0xa2e3);
        var address = new LayoutAddress(4, entry.Layout.Index);
        var rule = objects.RandomEnemyGroups(address).Single();
        var ground = new LogicalRoomGround(address, entry.Tileset, room, RoomTerrain.Read(terrainPack, Game.Ages, entry));
        var walking = GroundWalking.Read(walkingPack, Game.Ages);
        var edges = OverworldEdges.Read(edgePack, Game.Ages);
        var warps = WarpCatalog.Read(warpPack, Game.Ages);
        var session = CreateSession(random, new(0x0900, 0x5200));
        var g = session.Enemies?.Gels?.Actors ?? throw new InvalidDataException("Gels were not admitted from the room object records.");
        Require(rule is { Enemy: 0x43, Subtype: 0, Flags: 0x60 }, "The imported Gel rule differs.");
        Require(random.State == 0x7318 && session.Enemies.EnemyCount == 3 && g.Select(actor => actor.Position).SequenceEqual(
            new WalkingPosition[] { new(0x8800, 0x4800), new(0x4800, 0x5800), new(0x7800, 0x5800) }),
            "Original solid-aware Gel admission differs.");

        Span<byte> actual = stackalloc byte[GelArtwork.SampleSize];
        for (var tick = 0; tick < GelArtwork.FrameCount; tick++)
        {
            // The original pursuit capture omits body contact; verify the actor stage alone.
            session.Enemies.Tick(tick, session.Position, room.Tiles);
            var expected = art.Trace.AsSpan(tick * GelArtwork.FrameSize, GelArtwork.FrameSize);
            Require(BinaryPrimitives.ReadUInt16LittleEndian(expected) == random.State, $"Gel room RNG differs at tick {tick + 1}.");
            for (var slot = 0; slot < g.Count; slot++)
            {
                var actor = g[slot];
                BinaryPrimitives.WriteUInt16LittleEndian(actual, actor.Position.Y);
                BinaryPrimitives.WriteUInt16LittleEndian(actual[2..], actor.Position.X);
                BinaryPrimitives.WriteInt16LittleEndian(actual[4..], actor.Z);
                BinaryPrimitives.WriteInt16LittleEndian(actual[6..], actor.VelocityZ);
                actual[8] = (byte)actor.Phase;
                actual[9] = (byte)actor.Timer;
                actual[10] = actor.Angle;
                actual[11] = (byte)actor.Pose;
                actual[12] = (byte)actor.PoseRemaining;
                var native = expected.Slice(2 + slot * GelArtwork.SampleSize, GelArtwork.SampleSize);
                Require(actual.SequenceEqual(native),
                    $"Gel {slot} tick {tick + 1}: {Convert.ToHexString(actual)} vs native {Convert.ToHexString(native)}.");
            }
        }

        var latch = CreateSession(new OracleRandom(0xa2e3), new(0x8800, 0x4800));
        var attached = latch.Enemies!.Gels!.Actors[0];
        for (var tick = 0; tick < 8 && (latch.Restrictions & LinkRestrictions.Movement) == 0; tick++)
            latch.Tick(DPad.None);
        Require(attached.Phase == GelPhase.Attached && latch.Restrictions ==
            (LinkRestrictions.Movement | LinkRestrictions.Sword), "The logical walker did not receive both latch gates.");
        var heldAt = latch.Position;
        latch.Tick(DPad.Right, swordHeld: true);
        Require(latch.Position == heldAt && !latch.Sword.Active && latch.Vitality.Health == 12,
            "The latched logical walker moved, swung or lost health while the controls were gated.");
        for (var tick = 0; tick < 70 && attached.Phase == GelPhase.Attached; tick++)
            latch.Tick(tick % 2 == 0 ? DPad.Up : DPad.Left);
        Require(attached.Phase == GelPhase.Hopping && attached.LatchTimer == 0 && latch.Vitality.Health == 12,
            "New buttons did not shake the Gel loose without damage.");

        LogicalRoomWalk CreateSession(OracleRandom rng, WalkingPosition target)
        {
            var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, target);
            walk.EnableEnemies((admitted, incoming, defeated) => RoomEnemyActors.Admit(admitted.Address,
                objects.Select(admitted.Address.Group, admitted.Address.Index), motion, admitted.Collision, rng, incoming,
                defeated, tile => surfaces.CanSpawn((byte)((entry.Tileset.DungeonAndCollision >> 4) & 7),
                    layout.TileAt(tile & 15, tile >> 4), room.Tiles[tile]),
                itemDrops: itemDrops), default, ScreenEdge.Right);
            return walk;
        }
    }

    internal static void VerifyAttachment(string directory)
    {
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        using var entries = Open("ages.orad");
        var entry = RoomEntryCatalog.Read(entries, Game.Ages).PastMakuInterior(0x0b);
        using var collisions = Open($"ages-collision-{entry.Variant}.orcl");
        var room = RoomCollision.Read(collisions, Game.Ages, entry);
        using var capture = Open("ages-gels.orge");
        var art = GelArtwork.Read(capture);
        using var motionPack = Open("ages.orfl");
        var motion = ActorMotion.Read(motionPack, Game.Ages);
        using var walkingPack = Open("ages.orwk");
        var walking = GroundWalking.Read(walkingPack, Game.Ages);
        Require(Hash(art.AttachmentTrace) == "a4718b298b09d60ffcaa3b489a3b6ecd1c881debe76e3b31f6eac675c459595f",
            "The original attachment capture differs.");
        Span<byte> actual = stackalloc byte[GelArtwork.AttachmentSampleSize];
        for (var scenario = 0; scenario < 3; scenario++)
        {
            var random = new OracleRandom(0x7318);
            var gel = new Gel(new WalkingPosition(0x8800, 0x4800), motion);
            var link = new WalkingPosition(scenario == 1 ? (ushort)0x9080 : (ushort)0x8f80, 0x4880);
            gel.Tick(random, link, room.Tiles);
            random.Next();
            random.Next(); // The second and third native slots initialize before the isolated contact fixture.
            var restrictions = LinkRestrictions.None;
            byte last = 0;
            for (var tick = 1; tick <= GelArtwork.AttachmentFrames; tick++)
            {
                var native = art.AttachmentTrace.AsSpan((scenario * GelArtwork.AttachmentFrames + tick - 1) * actual.Length, actual.Length);
                var held = native[0];
                var angle = walking.AngleFor((DPad)(held & 0xf0));
                var mayMove = (restrictions & LinkRestrictions.Movement) == 0;
                link = walking.Step(link, mayMove ? angle : (byte)0xff, room.Tiles).Position;
                restrictions = gel.Tick(random, link, room.Tiles, tick, (held & ~last) != 0, angle);
                last = held;
                gel.TryAttach(link);

                actual[0] = held;
                BinaryPrimitives.WriteUInt16LittleEndian(actual[1..], link.Y);
                BinaryPrimitives.WriteUInt16LittleEndian(actual[3..], link.X);
                actual[5] = 12; // Body attachment does not enter the damage path.
                actual[6] = angle;
                actual[7] = (byte)restrictions;
                BinaryPrimitives.WriteUInt16LittleEndian(actual[8..], gel.Position.Y);
                BinaryPrimitives.WriteUInt16LittleEndian(actual[10..], gel.Position.X);
                BinaryPrimitives.WriteInt16LittleEndian(actual[12..], gel.Z);
                BinaryPrimitives.WriteInt16LittleEndian(actual[14..], gel.VelocityZ);
                actual[16] = (byte)gel.Phase;
                actual[17] = (byte)gel.Timer;
                actual[18] = (byte)gel.LatchTimer;
                actual[19] = gel.Angle;
                actual[20] = (byte)gel.Pose;
                actual[21] = (byte)gel.PoseRemaining;
                actual[22] = gel.CanAttach ? (byte)1 : (byte)0;
                actual[23] = gel.Phase == GelPhase.Hopping ? (byte)1 : gel.DrawAboveLink ? (byte)5 : (byte)2;
                BinaryPrimitives.WriteUInt16LittleEndian(actual[24..], random.State);
                Require(actual.SequenceEqual(native),
                    $"Gel attachment {scenario}, tick {tick}: {Convert.ToHexString(actual)} vs native {Convert.ToHexString(native)}.");
            }
        }
    }

    internal static void VerifySword(string directory)
    {
        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        using var entryPack = Open("ages.orad");
        var room = RoomEntryCatalog.Read(entryPack, Game.Ages).PastMakuInterior(0x0b);
        using var collisionPack = Open($"ages-collision-{room.Variant}.orcl");
        var collision = RoomCollision.Read(collisionPack, Game.Ages, room);
        using var artwork = Open("ages-gels.orge");
        var proof = GelArtwork.Read(artwork);
        using var motionPack = Open("ages.orfl");
        using var swordPack = Open("ages-link-swing.orsw");
        var sword = LinkSwordArtwork.Read(swordPack, Game.Ages);
        var motion = ActorMotion.Read(motionPack, Game.Ages);
        Require(Hash(proof.DefeatTrace) == "b45a9110561f3b6c4939f8b2b8afc3cc6036149d6c23cb94c846db7d777647ec",
            "The original Gel sword capture differs.");

        var gel = new Gel(new WalkingPosition(0x8800, 0x4800), motion);
        var link = new WalkingPosition(0x8880, 0x5880);
        var random = new OracleRandom(0x7318);
        var swing = new LinkSwordSwing();
        gel.Tick(random, link, collision.Tiles);
        random.Next();
        random.Next();
        Span<byte> actual = stackalloc byte[GelArtwork.DefeatSampleSize];
        for (var tick = 0; tick < GelArtwork.DefeatFrames; tick++)
        {
            swing.Tick(held: tick == 0, available: true);
            gel.Tick(random, link, collision.Tiles);
            if (swing.Active)
                gel.TrySword(sword.BladeAt(link, 0, swing.Phase));
            actual.Clear();
            if (gel.Visible)
            {
                actual[0] = 1;
                BinaryPrimitives.WriteUInt16LittleEndian(actual[1..], gel.Position.Y);
                BinaryPrimitives.WriteUInt16LittleEndian(actual[3..], gel.Position.X);
                actual[5] = (byte)gel.Phase;
                actual[6] = (byte)gel.Timer;
                actual[7] = (byte)gel.Health;
                actual[8] = (byte)gel.Protection;
            }
            actual[10] = gel.Defeat.CountsAsEnemy ? (byte)1 : (byte)0;
            actual[11] = (byte)(gel.Defeat.Frame ?? 0xff);
            if (gel.Defeat.Frame is not null)
            {
                actual[12] = (byte)gel.Defeat.Palette(tick);
                BinaryPrimitives.WriteUInt16LittleEndian(actual[13..], gel.Position.Y);
                BinaryPrimitives.WriteUInt16LittleEndian(actual[15..], gel.Position.X);
            }
            var expected = proof.DefeatTrace.AsSpan(tick * actual.Length, actual.Length);
            Require(actual.SequenceEqual(expected),
                $"Gel sword defeat at tick {tick + 1}: {Convert.ToHexString(actual)} vs native {Convert.ToHexString(expected)}.");
        }
    }

    private static string Hash(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidOperationException(problem);
    }
}
