using Oracle.Core;
using System.Security.Cryptography;

internal static class MixedTektiteChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        using var tilePack = Open("ages.orat");
        var tilesets = RoomTilesetCatalog.Read(tilePack, game);
        using var layouts = Open("ages.orly");
        var layoutPack = LayoutPack.Read(layouts, game);
        using var objects = Open("ages.orob");
        var catalog = RoomObjectCatalog.Read(objects, game);
        using var motionPack = Open("ages.orfl");
        var motion = ActorMotion.Read(motionPack, game);
        using var surfacePack = Open("ages.orsp");
        var surfaces = EnemySpawnSurfaces.Read(surfacePack, game);
        using var redPack = Open("ages-sword-moblin-red.orsm");
        using var tektitePack = Open("ages-tektite.ortk");
        var red = SwordMoblinResources.Read(redPack, game);
        var tektite = TektiteResources.Read(tektitePack, game);
        if (Digest(Enumerable.Range(0, 8).SelectMany(pose => red.Pose(pose / 2, pose % 2)).ToArray()) !=
            "c856cd6e15f68fddbe99e7283f753f153da5a1378197fb38fbddece26dbdb702" || red.Health != 2)
            throw new InvalidDataException("Native red Sword Masked Moblin artwork or health differs.");

        VerifyCase(0x40, 0x715a, ScreenEdge.Right, 0, 0x745f, [(0x48, 0x68), (0x38, 0x28)], "6ec179708ca89a5a6145ac4040894bbac65c1e2f08abf08cdddf2d29882bb9a0");
        VerifyCase(0x42, 0x99b3, ScreenEdge.Up, 0, 0x136b, [(0x88, 0x08), (0x58, 0x18)], "74b978f86f34425277bb491beca462e46427f0dfc147194976b6bb17d05fa467");
        VerifyCase(0x60, 0xc27e, ScreenEdge.Left, 0, 0xd295, [(0x28, 0x28), (0x38, 0x28)], "74b26bb209bb21ada607f9fc68f491473d60ef7d086f9d52509b39f71462815a");
        VerifyCase(0x40, 0x715a, ScreenEdge.Right, 0x0a, 0x745f, [(0x48, 0x68)], "0cda5a5ec86f9833e1cd83a10f5a4ba8beec6c7bc171c8aa5312118b48701d75");

        void VerifyCase(byte room, ushort seed, ScreenEdge edge, byte defeated, ushort afterPlacement,
            (byte X, byte Y)[] expected, string digest)
        {
            var address = new LayoutAddress(0, room);
            var choose = tilesets.AgesRoom(0, room);
            var layout = layoutPack.Get(choose.Layout);
            using var properties = Open($"ages-metatiles-{MetatileProperties.Key(choose)}.ormt");
            var (collision, _) = MetatileProperties.Read(properties, game, choose).Compose(layout, false);
            var random = new OracleRandom(seed);
            var visit = RoomEnemyActors.Admit(address, catalog.Select(0, room), motion, collision, random, edge, defeated,
                tileAllowed: tile => surfaces.CanSpawn(choose.CollisionIndex, layout, collision, tile), redMoblin: red, tektite: tektite);
            var visible = visit.Tektites.Select(actor => ((byte)(actor.Position.X >> 8), (byte)(actor.Position.Y >> 8)));
            if (visit.SwordMoblins.Count != expected.Length || visit.EnemyCount != expected.Length * 2 ||
                !visible.SequenceEqual(expected) || random.State != afterPlacement)
                throw new InvalidDataException($"Native mixed {address}/{defeated:x2} placement differs: sword={visit.SwordMoblins.Count} " +
                    $"tektites={string.Join(", ", visible)} RNG={random.State:x4}.");
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 1; tick <= 384; tick++)
            {
                visit.Tick(tick - 1, new(0x6800, 0x6800));
                writer.Write(random.State);
                foreach (var actor in visit.SwordMoblins)
                    Body(0x4a, (byte)actor.State, (byte)actor.Countdown, (byte)actor.ChaseCooldown, (byte)actor.Angle,
                        actor.Position, 0, (byte)actor.PoseTicks, (byte)actor.Frame);
                foreach (var actor in visit.Tektites)
                    Body(0x30, actor.State, actor.Timer, actor.CrouchTimer, actor.Angle,
                        actor.Position, actor.Z, actor.AnimationTimer, actor.AnimationParameter);
                writer.Write((byte)visit.SwordMoblins.Count);
                foreach (var actor in visit.SwordMoblins.OrderBy(actor => actor.SwordSlot))
                {
                    var shape = actor.SwordShape;
                    writer.Write([(byte)actor.SwordSlot, (byte)(shape.Center.Y >> 8), (byte)(shape.Center.X >> 8), shape.Y, shape.X]);
                }
            }
            var hash = Digest(trace.ToArray());
            if (hash != digest)
                throw new InvalidDataException($"Native mixed {address}/{defeated:x2} actor trace differs: {hash}.");

            void Body(byte id, byte state, byte counter, byte secondCounter, byte angle, WalkingPosition position, short z, byte poseTime, byte pose)
            {
                writer.Write([id, state, counter, secondCounter, angle]);
                writer.Write(position.Y);
                writer.Write(position.X);
                writer.Write(z);
                writer.Write(poseTime);
                writer.Write(pose);
            }
        }

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }
}
