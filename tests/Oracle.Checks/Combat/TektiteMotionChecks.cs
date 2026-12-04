using Oracle.Core;
using System.Security.Cryptography;

internal static class TektiteMotionChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        using var pack = Open("ages-tektite.ortk");
        var art = TektiteResources.Read(pack, game);
        using var layouts = Open("ages.orly");
        var layout = LayoutPack.Read(layouts, game);
        using var roomPack = Open("ages.orat");
        var rooms = RoomTilesetCatalog.Read(roomPack, game);
        using var objectPack = Open("ages.orob");
        var objects = RoomObjectCatalog.Read(objectPack, game);
        using var motionPack = Open("ages.orfl");
        var motion = ActorMotion.Read(motionPack, game);

        var contactBoundary = new HashSet<int>();
        VerifyCase(new(0, 0x31), 0x1234, new(0x6800, 0x3800), "44e1fed45148dd398a46e0abc487bb329500faaf0a5983c6247475a25aa665dd");
        VerifyCase(new(0, 0x31), 0x715a, new(0x2000, 0x0000), "6b7829e9c08e26c9c44f8e40d91285f7ee6b9d47acdbce8707a8101789decb56");
        VerifyCase(new(1, 0x19), 0x1234, new(0xa800, 0x5800), "5e6ae72bace3f6ccd58d708b0b47bbe0d11659b72a702e8cc8b0a650a337e557");
        if (contactBoundary.Count != 4)
            throw new InvalidDataException("The native leaps did not exercise all contact bounds.");
        VerifyCombat();


        void VerifyCase(LayoutAddress address, ushort seed, WalkingPosition target, string expected)
        {
            var selected = rooms.AgesRoom(address.Group, address.Index);
            using var properties = Open($"ages-metatiles-{MetatileProperties.Key(selected)}.ormt");
            var (collision, _) = MetatileProperties.Read(properties, game, selected).Compose(layout.Get(selected.Layout), false);
            var random = new OracleRandom(seed);
            var visit = RoomEnemyActors.Admit(address, objects.Select(address.Group, address.Index),
                motion, collision, random, tektite: art);
            var actors = visit.Tektites;
            if (actors.Count != (address.Group == 0 ? 1 : 2) || visit.EnemyCount != actors.Count)
                throw new InvalidDataException($"Original Tektite placement was not imported for {address}.");
            using var stream = new MemoryStream();
            using var trace = new BinaryWriter(stream);
            for (var tick = 1; tick <= 640; tick++)
            {
                visit.Tick(tick - 1, target);
                trace.Write(random.State);
                foreach (var actor in actors)
                {
                    trace.Write(actor.State);
                    trace.Write(actor.Timer);
                    trace.Write(actor.CrouchTimer);
                    trace.Write(actor.Angle);
                    trace.Write(actor.Position.Y);
                    trace.Write(actor.Position.X);
                    trace.Write(actor.Z);
                    trace.Write(actor.VerticalSpeed);
                    trace.Write(actor.Visibility);
                    trace.Write(actor.AnimationTimer);
                    trace.Write(actor.AnimationParameter);
                    trace.Write(actor.Gravity);
                    trace.Write(actor.RestTime);
                    var h = actor.Z >> 8;
                    if (h is -6 or -7 or -8 or -18)
                    {
                        contactBoundary.Add(h);
                        if ((actor.ContactWith(actor.Position) is not null) != (h >= -7))
                            throw new InvalidDataException($"Body check used the wrong native height at {h}.");
                    }
                    if (h == -18 && actor.TrySword(new(actor.Position, 6, 6, 0xfe), target))
                        throw new InvalidDataException("A grounded sword hit the high Tektite.");

                }
            }

            var bytes = stream.ToArray();
            var actual = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            if (actual != expected)
                throw new InvalidDataException($"Tektite {address}, seed {seed:x4}: {actual} instead of native {expected}.");
        }

        void VerifyCombat()
        {
            var address = new LayoutAddress(0, 0x31);
            var selected = rooms.AgesRoom(address.Group, address.Index);
            using var properties = Open($"ages-metatiles-{MetatileProperties.Key(selected)}.ormt");
            var (collision, terrain) = MetatileProperties.Read(properties, game, selected).Compose(layout.Get(selected.Layout), false);
            var placements = objects.Select(address.Group, address.Index).ToArray();
            using var walkPack = Open("ages.orwk");
            var walking = GroundWalking.Read(walkPack, game);
            var visit = RoomEnemyActors.Admit(address, placements, motion, collision, new OracleRandom(0x1234), tektite: art);
            var body = visit.Tektites.Single();
            visit.Tick(0, default);
            var vitality = new LinkVitality();
            var position = new WalkingPosition(0x7280, 0x1c80);
            using var trace = new MemoryStream();
            using var output = new BinaryWriter(trace);
            for (var tick = 0; tick < 50; tick++)
            {
                vitality.BeginTick();
                position = vitality.ApplyKnockback(walking, position, walking.ScanWalls(position, collision.Tiles));
                if (body.ContactWith(position) is { } hit)
                    vitality.QueueHit(hit);
                output.Write(position.Y);
                output.Write(position.X);
                output.Write((byte)vitality.Health);
                output.Write(vitality.PendingDamage);
                output.Write((byte)vitality.Invulnerability);
                output.Write(vitality.KnockbackAngle);
                output.Write((byte)vitality.Knockback);
            }
            var hash = Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant();
            if (hash != "21643ea15c88a78d38a3a34dbf10799eec602eb9281dd768a224e335c07f9109")
                throw new InvalidDataException($"The native Tektite body hit differs: {hash}.");

            using var edgePack = Open("ages.orst");
            using var warpPack = Open("ages.orwp");
            using var swordPack = Open("ages-link-swing.orsw");
            var ground = new LogicalRoomGround(address, selected.Tileset, collision, terrain);
            var walk = new LogicalRoomWalk(walking, OverworldEdges.Read(edgePack, game), WarpCatalog.Read(warpPack, game),
                _ => null, ground, new WalkingPosition(0x5700, 0x1800));
            walk.EnableSword(LinkSwordArtwork.Read(swordPack, game), initialFacing: 1);
            walk.EnableEnemies((_, _, defeated) => RoomEnemyActors.Admit(address, placements, motion, collision,
                new OracleRandom(0x1234), defeated: defeated, tektite: art), default);
            var actor = walk.Enemies!.Tektites.Single();
            for (var tick = 1; tick <= 33; tick++)
            {
                walk.Tick(DPad.None, swordHeld: tick == 1);
                if (actor.Health != (tick < 4 ? 2 : 0) || walk.RoomEnemyCount != (tick < 33 ? 1 : 0) ||
                    tick == 13 && (actor.Position.X != 0x7800 || actor.Defeat.Age >= 0) ||
                    tick == 14 && actor.Defeat.Age != 0)
                    throw new InvalidDataException($"The native Tektite grounded strike or defeat differs at update {tick}.");
            }
        }

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }
}
