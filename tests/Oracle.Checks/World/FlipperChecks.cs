using System.Security.Cryptography;
using Oracle.Core;

internal static class FlipperChecks
{
    internal static void Verify(string directory, bool diving = false, bool strokes = false)
    {
        Verify(Game.Ages, 0x56, 0x32, "23435f8dae1c80ed67306636f8a4e1f4be94ed579a78eaffc328783fdbc750fc",
            "837c2ff6798d7fad605dd8f9cbba306f02861bf31e2cd0b438e65da012bf3d5a");
        Verify(Game.Seasons, 0x2c, 0x35, "31057f132315bd9e247a57b7d582681de338a5464dc6c628a2144a681f4d71dc",
            "b73460ac0a4c9acb038a148fb571b7698c1f7d514a61418876ff1941c8ea76c8");

        void Verify(Game game, byte index, byte start, string continuous, string paused)
        {
            var name = game.ToString().ToLowerInvariant();
            var address = new LayoutAddress(0, index);
            using var tilePack = Open("orat");
            var tilesets = RoomTilesetCatalog.Read(tilePack, game);
            var choice = game == Game.Ages ? tilesets.AgesRoom(0, index) : tilesets.SeasonsRoom(0, index, Season.Spring);
            using var layoutBytes = Open("orly");
            var layout = LayoutPack.Read(layoutBytes, game).Get(choice.Layout);
            using var propBytes = Open("ormt", $"-metatiles-{MetatileProperties.Key(choice)}");
            var (collisions, terrain) = MetatileProperties.Read(propBytes, game, choice).Compose(layout, false);
            var ground = new LogicalRoomGround(address, choice.Tileset, collisions, terrain);
            using var walkBytes = Open("orwk");
            var walking = GroundWalking.Read(walkBytes, game);
            using var edgesBytes = Open("orst");
            var edges = OverworldEdges.Read(edgesBytes, game);
            using var warpBytes = Open("orwp");
            var warps = WarpCatalog.Read(warpBytes, game);
            using var swimBytes = Open("orfi");
            var swim = FlipperMotion.Read(swimBytes, game);
            if (strokes)
                Strokes();
            else if (diving)
                Dive();
            else
            {
                Run(false, continuous);
                Run(true, paused);
            }

            void Strokes()
            {
                using var capture = Open("orzu", "-flipper-strokes");
                using var native = new BinaryReader(capture);
                if (!native.ReadBytes(5).AsSpan().SequenceEqual("ORZU\x01"u8) ||
                    native.ReadByte() != (byte)game || native.ReadByte() != 4)
                    throw new InvalidDataException("Invalid flipper stroke trace.");
                for (var index = 0; index < 4; index++)
                {
                    var ring = native.ReadByte();
                    var updates = native.ReadUInt16();
                    var walk = BuildWalk();
                    if (ring != 0xff)
                        walk.SeedFixtureRing(ring, worn: true);
                    for (var tick = 1; tick <= updates; tick++)
                    {
                        var keys = native.ReadByte();
                        var expected = native.ReadByte();
                        var phase = native.ReadByte();
                        var speed = native.ReadByte();
                        var position = new WalkingPosition(Y: native.ReadUInt16(), X: native.ReadUInt16());
                        walk.Tick((DPad)(keys & 0xf0), (ItemButtons)(keys & 3));
                        var actual = (byte)((byte)walk.Swimming | (walk.Submerged ? 0x80 : 0));
                        if (actual != expected || walk.FlipperStrokePhase != phase ||
                            walk.Swimming == FlipperStage.Swimming && walk.FlipperSpeed != speed || walk.Position != position)
                            throw new InvalidDataException($"{game} native stroke scenario {index}, update {tick}: " +
                                $"state {actual:x2}/{expected:x2}, stroke {walk.FlipperStrokePhase}/{phase}, speed {walk.FlipperSpeed}/{speed}, " +
                                $"position {walk.Position}/{position}.");
                    }
                }
                if (capture.ReadByte() >= 0)
                    throw new InvalidDataException("Trailing data after the native stroke trace.");
            }

            void Dive()
            {
                using var capture = Open("ordf", "-flipper-diving");
                using var native = new BinaryReader(capture);
                if (!native.ReadBytes(5).AsSpan().SequenceEqual("ORDF\x01"u8) ||
                    native.ReadByte() != (byte)game || native.ReadByte() != 4)
                    throw new InvalidDataException("Invalid flipper dive trace.");
                using var artBytes = Open("orda", "-flipper-diving");
                var art = FlipperDiveArtwork.Read(artBytes, game);
                if (art.PoseCount < 10 || art.Dive(1, 0) == art.Dive(1, 16) || art.Swim(0, 0) == art.Swim(1, 0))
                    throw new InvalidDataException("Native dive bubbles or directional swimming artwork missing.");

                for (var index = 0; index < 4; index++)
                {
                    var ring = native.ReadByte();
                    var updates = native.ReadUInt16();
                    var walk = BuildWalk();
                    if (ring != 0xff)
                    {
                        walk.RingCollection.Add(ring);
                        walk.RingBox.Grant();
                        walk.RingBox.Put(0, ring);
                        walk.RingBox.Toggle(0);
                    }
                    var started = 0;
                    var age = -1;
                    for (var tick = 1; tick <= updates; tick++)
                    {
                        var keys = native.ReadByte();
                        var expected = native.ReadByte();
                        var touchable = native.ReadBoolean();
                        var position = new WalkingPosition(Y: native.ReadUInt16(), X: native.ReadUInt16());
                        walk.Tick((DPad)(keys & 0xf0), (ItemButtons)(keys & 3));
                        var actual = (byte)((byte)walk.Swimming | (walk.Submerged ? 0x80 : 0));
                        if (actual != expected || walk.Vitality.CanBeHit != touchable || walk.Position != position)
                            throw new InvalidDataException($"{game} native dive scenario {index}, update {tick}: " +
                                $"state {actual:x2}/{expected:x2}, contact {walk.Vitality.CanBeHit}/{touchable}, " +
                                $"position {walk.Position}/{position}.");
                        if (walk.DiveVisualFrame == 0)
                        {
                            started++;
                            age = 0;
                        }
                        else if (age >= 0)
                            age++;
                        if (walk.SwimSplashes.Count != (age is >= 0 and < 13 ? 1 : 0))
                            throw new InvalidDataException($"{game}: original dive splash duration changed.");
                    }
                    if (started != (index == 0 ? 2 : 1))
                        throw new InvalidDataException("Ordinary shore exit or button edge generated an incorrect dive count.");
                }
                if (capture.ReadByte() >= 0)
                    throw new InvalidDataException("Trailing data after the native dive trace.");
            }

            LogicalRoomWalk BuildWalk()
            {
                var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, ground, RoomTileState.CellCenter(start));
                walk.EnableGroundEffects(initialFacing: 1);
                walk.EnableFlipperMotion(swim);
                walk.GrantFlippers();
                return walk;
            }

            void Run(bool interrupted, string expected)
            {
                var walk = BuildWalk();
                using var buffer = new MemoryStream();
                using var writer = new BinaryWriter(buffer);
                for (var tick = 1; tick <= 110; tick++)
                {
                    var move = interrupted ? tick is <= 31 or >= 53 and <= 105 : tick <= 83;
                    walk.Tick(move ? DPad.Right : DPad.None);
                    writer.Write((byte)walk.Swimming);
                    writer.Write(walk.Position.Y);
                    writer.Write(walk.Position.X);
                }
                var hash = Convert.ToHexString(SHA256.HashData(buffer.ToArray())).ToLowerInvariant();
                if (hash != expected)
                    throw new InvalidDataException($"Native {game} {address} flipper trace differs, interrupted={interrupted}: {hash}.");
            }

            Stream Open(string extension, string infix = "")
                => File.OpenRead(Path.Combine(directory, name + infix + "." + extension));
        }
    }
}
