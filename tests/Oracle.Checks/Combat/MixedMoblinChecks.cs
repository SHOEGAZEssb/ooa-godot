using Oracle.Core;
using System.Security.Cryptography;

internal static class MixedMoblinChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        var address = new LayoutAddress(4, 0x41);
        using var tilePack = Open("ages.orat");
        var selected = RoomTilesetCatalog.Read(tilePack, game).AgesRoom(address.Group, address.Index);
        using var layouts = Open("ages.orly");
        var layout = LayoutPack.Read(layouts, game).Get(selected.Layout);
        using var properties = Open($"ages-metatiles-{MetatileProperties.Key(selected)}.ormt");
        var (collision, _) = MetatileProperties.Read(properties, game, selected).Compose(layout, true);
        using var motionPack = Open("ages.orfl");
        var motion = ActorMotion.Read(motionPack, game);
        using var objects = Open("ages.orob");
        var records = RoomObjectCatalog.Read(objects, game).Select(address.Group, address.Index).ToArray();
        using var archerPack = Open("ages-masked-moblin.ormb");
        var body = CardinalArcherCapture.Read(archerPack).Body;
        using var swordPack = Open("ages-sword-moblin.orsm");
        var sword = SwordMoblinResources.Read(swordPack, game);

        VerifyCase(0x1234, new(0x5800, 0x5800), null, "8d1bf180c29832bee24e10d176f09af6211e9e951776f682fe389d31d24a4a80");
        VerifyCase(0x715a, new(0x9000, 0x8800), (64, 2), "059bf586d8478766e9efd3f9a2d5ac5cb20bfbb08a5b43c45b9588985e75bdcc");
        var partial = RoomEnemyActors.Admit(address, records, motion, collision, new OracleRandom(0), archerBody: body);
        if (!partial.HasUnsupportedEnemies || partial.EnemyCount is not null || partial.Archers.Count != 0)
            throw new InvalidDataException("A mixed group was silently replaced by the subset with artwork.");
        var revisit = RoomEnemyActors.Admit(address, records, motion, collision, new OracleRandom(0), defeated: (1 << 2) | (1 << 3),
            archerBody: body, swordMoblin: sword);
        if (revisit.EnemyCount != 2 || revisit.Archers.Single().Position != new WalkingPosition(0x7800, 0x5800) ||
            revisit.SwordMoblins.Single().Position != new WalkingPosition(0x2800, 0x6800))
            throw new InvalidDataException("Mixed admission did not preserve original placement identities through a revisit.");

        // Position the same native actors around Link to observe competing body contacts.
        var fixedSources = records.Where(record => record.Kind == RoomObjectKind.FixedEnemy).ToArray();
        fixedSources[0] = fixedSources[0] with { Y = 0x50, X = 0x78 };
        fixedSources[2] = fixedSources[2] with { Y = 0x60, X = 0x78 };
        foreach (var (defeatedMask, expectedAngle) in new (byte, byte)[] { (0, 0x10), (1 << 1, 0) })
        {
            var visit = RoomEnemyActors.Admit(address, fixedSources, motion, collision, new OracleRandom(0x715a),
                defeated: defeatedMask, archerBody: body, swordMoblin: sword);
            var position = new WalkingPosition(0x7880, 0x5880);
            visit.Tick(0, position);
            var vitality = new LinkVitality();
            visit.ResolveCombat(default, position, body, vitality, new RoomWeaponContact(), darknutContactAllowed: true);
            if (vitality.PendingDamage != 0xfc || vitality.Invulnerability != 0x22 ||
                vitality.Knockback != 0x0f || vitality.KnockbackAngle != expectedAngle)
                throw new InvalidDataException("A mixed body hit did not follow native enemy slot order.");
        }

        void VerifyCase(ushort seed, WalkingPosition target, (int, byte)? arrow, string expected)
        {
            var random = new OracleRandom(seed);
            var visit = RoomEnemyActors.Admit(address, records, motion, collision, random, archerBody: body, swordMoblin: sword);
            if (visit.EnemyCount != 4 || visit.Archers.Count != 2 || visit.SwordMoblins.Count != 2)
                throw new InvalidDataException("The original two archers and two sword Moblins did not admit together.");
            using var trace = new MemoryStream();
            using var output = new BinaryWriter(trace);
            (int, byte)? firstArrow = null;
            for (var tick = 1; tick <= 384; tick++)
            {
                visit.Tick(tick - 1, target);
                output.Write(random.State);
                foreach (var actor in visit.Archers)
                {
                    output.Write((byte)0x20);
                    output.Write(actor.Position.Y);
                    output.Write(actor.Position.X);
                    output.Write(actor.State);
                    output.Write(actor.Timer);
                    output.Write(actor.Angle);
                    output.Write((byte)actor.Pose);
                    output.Write((byte)actor.PoseRemaining);
                    output.Write((byte)actor.Decisions);
                }
                foreach (var actor in visit.SwordMoblins)
                {
                    output.Write((byte)0x4a);
                    output.Write((byte)actor.State);
                    output.Write((byte)actor.Countdown);
                    output.Write((byte)actor.ChaseCooldown);
                    output.Write((byte)actor.Direction);
                    output.Write((byte)actor.Angle);
                    output.Write(actor.Position.Y);
                    output.Write(actor.Position.X);
                    output.Write((byte)actor.PoseTicks);
                    output.Write((byte)actor.Frame);
                }
                var arrows = visit.Arrows.ToDictionary(part => (int)part.Slot);
                var swords = visit.SwordMoblins.ToDictionary(actor => actor.SwordSlot, x => x.SwordShape);
                output.Write((byte)(arrows.Count + swords.Count));
                for (var slot = 0; slot < RoomPartSlots.Capacity; slot++)
                {
                    if (swords.TryGetValue(slot, out var shape))
                        output.Write([(byte)slot, 0x1d, (byte)(shape.Center.Y >> 8), (byte)(shape.Center.X >> 8), shape.Y, shape.X]);
                    else if (arrows.TryGetValue(slot, out var projectile))
                    {
                        firstArrow ??= (tick, (byte)slot);
                        output.Write((byte)slot);
                        output.Write((byte)0x1a);
                        output.Write(projectile.Position.Y);
                        output.Write(projectile.Position.X);
                        output.Write(projectile.Z);
                        output.Write(projectile.Angle);
                        output.Write((byte)projectile.BounceRemaining);
                    }
                }
            }
            var hash = Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant();
            if (hash != expected || firstArrow != arrow)
                throw new InvalidDataException($"Native mixed room seed {seed:x4} differs: first arrow {firstArrow}, SHA {hash}.");
        }

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }
}
