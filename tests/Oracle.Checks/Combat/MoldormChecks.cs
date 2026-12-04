using System.Security.Cryptography;
using Oracle.Core;

internal static class MoldormChecks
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
        using var artPack = Open("ages-moldorm.ormo");
        var art = MoldormResources.Read(artPack, game);
        if (Enumerable.Range(0, MoldormResources.PoseCount).Any(pose => !art.Pose(pose).Any(value => value != 0)))
            throw new InvalidDataException("A native Moldorm pose is empty.");

        VerifyRoom(0x54, 0x1234, "37b6bd2727e7fbe50fdf5f66d130f77f0e439437a54e1877adf9de1dc5c38cfd");
        VerifyRoom(0x92, 0x715a, "24bef3514d06bb5912462879cd981c51e844fc53817acd83fa4a0bf58042b9b5");

        VerifyCombat();
        VerifyContact();
        if (Admit(0x54, 0x1234, out _, defeated: 2).Moldorms.Count != 1 ||
            Admit(0x92, 0x715a, out _, defeated: 2).EnemyCount != 0)
            throw new InvalidDataException("A tracked and an untracked native Moldorm must re-enter differently.");

        RoomEnemyActors Admit(byte index, ushort seed, out OracleRandom random, byte defeated = 0)
        {
            var address = new LayoutAddress(4, index);
            var choose = tilesets.AgesRoom(address.Group, index);
            var layout = layoutPack.Get(choose.Layout);
            using var properties = Open($"ages-metatiles-{MetatileProperties.Key(choose)}.ormt");
            var (collision, _) = MetatileProperties.Read(properties, game, choose).Compose(layout, true);
            random = new OracleRandom(seed);
            return RoomEnemyActors.Admit(address, catalog.Select(address.Group, index), motion, collision, random,
                defeated: defeated, moldorm: art);
        }

        void VerifyRoom(byte index, ushort seed, string expected)
        {
            var address = new LayoutAddress(4, index);
            var visit = Admit(index, seed, out var random);
            var actor = visit.Moldorms.Single();
            if (visit.EnemyCount != 1 || actor.Visible)
                throw new InvalidDataException($"Native Moldorm {address} must initially be a single hidden spawner.");
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 0; tick < 256; tick++)
            {
                visit.Tick(tick);
                writer.Write(random.State);
                writer.Write((byte)visit.EnemyCount!.Value);
                writer.Write(actor.State);
                writer.Write(actor.Countdown);
                writer.Write(actor.Angle);
                writer.Write(actor.Position.Y);
                writer.Write(actor.Position.X);
                writer.Write(actor.Pose);
                for (var tail = 0; tail < 2; tail++)
                {
                    var follower = actor.TailPosition(tail);
                    writer.Write(actor.State);
                    writer.Write((byte)(follower.Y >> 8));
                    writer.Write((byte)(follower.X >> 8));
                }
            }
            var hash = Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant();
            if (hash != expected)
                throw new InvalidDataException($"Native Moldorm {address} movement differs: {hash}.");
        }

        void VerifyCombat()
        {
            using var swordPack = Open("ages-link-swing.orsw");
            var sword = LinkSwordArtwork.Read(swordPack, game);
            var swing = new LinkSwordSwing();
            var vitality = new LinkVitality();
            var weapon = new RoomWeaponContact();
            vitality.ProtectDuringSceneLock();
            var visit = Admit(0x54, 0x1234, out _);
            visit.Tick(0);
            visit.Tick(1);
            var actor = visit.Moldorms.Single();
            var target = actor.Position;
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 0; tick < 96; tick++)
            {
                var swingPressed = tick % 20 == 0;
                if (swingPressed && actor.Visible)
                    target = new((ushort)(((actor.Position.X >> 8) - 17) << 8), (ushort)(actor.Position.Y & 0xff00));
                swing.Tick(swingPressed, available: true);
                visit.Tick(tick, target);
                visit.ResolveCombat(swing.Active ? sword.BladeAt(target, 1, swing.Phase) : default, target,
                    null, vitality, weapon, darknutContactAllowed: true);
                writer.Write(actor.Visible ? actor.Position.Y : (ushort)0);
                writer.Write(actor.Visible ? actor.Position.X : (ushort)0);
                writer.Write((byte)actor.Health);
                writer.Write((byte)visit.EnemyCount!.Value);
                writer.Write(actor.Defeat.Frame.HasValue);
            }
            var hash = Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant();
            if (hash != "6968cfb9775ad4e8757c897edab9c6d9761a94d8efc09149e21ceb165f949eb0")
                throw new InvalidDataException($"Native Moldorm sword, recoil and room clear differ: {hash}.");
        }

        void VerifyContact()
        {
            var visit = Admit(0x54, 0x1234, out _);
            visit.Tick(0);
            visit.Tick(1);
            var moldorm = visit.Moldorms.Single();
            var initial = moldorm.Position;
            var target = initial with { X = (ushort)(initial.X + 0x800) };
            var vitality = new LinkVitality();
            visit.ResolveCombat(default, target, null, vitality, new(), darknutContactAllowed: true);
            if (vitality.KnockbackAngle != 8 || vitality.Invulnerability != 0x22 || vitality.Knockback != 0x0f)
                throw new InvalidDataException("A native Moldorm head contact queues the wrong recoil.");
            vitality.BeginTick();
            visit.Tick(2);
            if (vitality.Health != 10 || moldorm.Position != initial)
                throw new InvalidDataException("A native Moldorm head pauses for one update after hitting Link.");
            visit.Tick(3);
            if (moldorm.Position != new WalkingPosition(0x6f05, 0x47cf))
                throw new InvalidDataException("The native Moldorm did not resume after the contact pause.");
        }

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }
}
