using Oracle.Core;
using System.Security.Cryptography;

internal static class SwordMoblinMotionChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Seasons;
        var address = new LayoutAddress(0, 0xcc);
        using var pack = Open("seasons-sword-moblin.orsm");
        var art = SwordMoblinResources.Read(pack, game);
        var poses = Enumerable.Range(0, 8).SelectMany(pose => art.Pose(pose / 2, pose % 2)).ToArray();
        if (Digest(poses) != "0820d3efe79185a6298ff04992e0a8af4e78b976e8eda56a639859a5072f0eaa")
            throw new InvalidDataException("Native Sword Masked Moblin poses differ.");
        using var objectPack = Open("seasons.orob");
        var source = RoomObjectCatalog.Read(objectPack, game).Select(address.Group, address.Index, 0)
            .Single(record => record.Kind is RoomObjectKind.FixedEnemy or RoomObjectKind.RandomEnemy);
        if (source is not { Kind: RoomObjectKind.FixedEnemy, Id: 0x4a, Subtype: 1, Y: 0x58, X: 0x58 })
            throw new InvalidDataException("Expected one fixed Sword Masked Moblin from native object data.");
        using var tilePack = Open("seasons.orat");
        var selected = RoomTilesetCatalog.Read(tilePack, game).SeasonsRoom(address.Group, address.Index, Season.Spring);
        using var layouts = Open("seasons.orly");
        var layout = LayoutPack.Read(layouts, game).Get(selected.Layout);
        using var props = Open($"seasons-metatiles-{MetatileProperties.Key(selected)}.ormt");
        var (collision, terrain) = MetatileProperties.Read(props, game, selected).Compose(layout, false);
        foreach (var (seed, target, expected, expectedSword) in new (ushort, WalkingPosition, string, string)[]
        {
            (0x1234, new(0x1800, 0x1800), "0195c3785f99f376fcbe936b334c825b81d3665adf0783dac0e1b031cace3011",
                "033212d5df12b8addd08e49e7bdf2c76df3f93aaf24c8d30eb5de0012c1b9eaf"),
            (0x715a, new(0x6000, 0x5800), "b03a44760133b467c859d3a14621b5c602365e2492aa6ba70410af1dad5a68e1",
                "d8efb570eefa909cd9ff99573b1d5dc325baf53e5a1c1ca8325face58c5df930"),
        })
        {
            var random = new OracleRandom(seed);
            var gait = new SwordEnemyGait(art.Kinematics, random, new((ushort)(source.X << 8), (ushort)(source.Y << 8)),
                20 - 4 * source.Subtype, turnMask: 3);
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            using var bladeTrace = new MemoryStream();
            for (var tick = 1; tick <= 384; tick++)
            {
                gait.Tick(target, collision.Tiles);
                writer.Write(random.State);
                writer.Write((byte)gait.State);
                writer.Write((byte)gait.Countdown);
                writer.Write((byte)gait.ChaseCooldown);
                writer.Write((byte)gait.Direction);
                writer.Write((byte)gait.Angle);
                writer.Write(gait.Position.Y);
                writer.Write(gait.Position.X);
                writer.Write((byte)gait.PoseTicks);
                writer.Write((byte)gait.Frame);
                var shape = SwordEnemyWeaponShape.At(art.SwordShape, gait.Position, gait.Angle, gait.Frame);
                bladeTrace.Write([0, (byte)(shape.Center.Y >> 8), (byte)(shape.Center.X >> 8), shape.Y, shape.X]);
            }
            var hash = Digest(trace.ToArray());
            if (hash != expected)
                throw new InvalidDataException($"Native Sword Masked Moblin gait differs: {hash}.");
            var swordHash = Digest(bladeTrace.ToArray());
            if (swordHash != expectedSword)
                throw new InvalidDataException($"Native Sword Masked Moblin sword shape differs: {swordHash}.");
        }

        using var motionPack = Open("seasons.orfl");
        var motion = ActorMotion.Read(motionPack, game);
        using var walkingPack = Open("seasons.orwk");
        var walking = GroundWalking.Read(walkingPack, game);
        var position = new WalkingPosition(0x5800, 0x5800);
        foreach (var (name, x, y, expected) in new[]
        {
            ("body", 10, 4, "d830ca2814929a9a9cc18fe6a902d03251c3b74c3bf9d51aab46f762f87f07cf"),
            ("sword", 4, -15, "f0b4ada73f0fbda8fabe8881ca609f332a2357db30809539146d18be6a52e151"),
            ("overlap", 4, -6, "4064ed2e3f0dd47f4dd377e249dd6d372774b8434cbd1571739906c83a372ac9"),
            ("miss", 13, 0, "3fc49d99fbf66d79d01fc06631231bb7986158ce380fdc8e7403ca18d561b397"),
        })
        {
            var slots = new RoomPartSlots();
            var actor = new SwordMoblin(position, source.Subtype, art, motion, new OracleRandom(0), 1);
            actor.Tick(position, collision.Tiles, slots);
            if (actor.SwordSlot != 0 || actor.Direction != 0)
                throw new InvalidDataException("A fresh Sword Masked Moblin did not take its original first part slot.");
            var link = new WalkingPosition((ushort)(((0x58 + x) << 8) | 0x80), (ushort)(((0x58 + y) << 8) | 0x80));
            var vitality = new LinkVitality();
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 0; tick < 50; tick++)
            {
                vitality.BeginTick();
                link = vitality.ApplyKnockback(walking, link, walking.ScanWalls(link, collision.Tiles));
                if (actor.ContactWith(link) is { } hit)
                    vitality.QueueHit(hit);
                writer.Write(link.Y);
                writer.Write(link.X);
                writer.Write((byte)vitality.Health);
                writer.Write(vitality.PendingDamage);
                writer.Write((byte)vitality.Invulnerability);
                writer.Write(vitality.KnockbackAngle);
                writer.Write((byte)vitality.Knockback);
            }
            if (Digest(trace.ToArray()) != expected)
                throw new InvalidDataException($"Native Sword Masked Moblin {name} differs: {Digest(trace.ToArray())}.");
        }

        // Test actual room admission and native part exhaustion before the first update.
        var admitted = RoomEnemyActors.Admit(address, [source], motion, collision, new OracleRandom(0), swordMoblin: art);
        var moblin = admitted.SwordMoblins.Single();
        var pool = new RoomPartSlots();
        for (var slot = 0; slot < RoomPartSlots.Capacity; slot++)
            pool.Reserve();
        admitted.BindPartSlots(pool);
        admitted.Tick(0, position, collision.Tiles);
        if (moblin.State != 0 || moblin.SwordSlot != -1)
            throw new InvalidDataException("Sword enemy initialized without its linked part.");
        pool.Release(6);
        admitted.Tick(1, position, collision.Tiles);
        if (moblin.State != 8 || moblin.SwordSlot != 6 || admitted.EnemyCount != 1)
            throw new InvalidDataException("Sword enemy did not retry native placement when a part slot became available.");
        using var bladePack = Open("seasons-link-swing.orsw");
        var artwork = LinkSwordArtwork.Read(bladePack);
        using var edgePack = Open("seasons.orst");
        var edges = OverworldEdges.Read(edgePack, game);
        using var warpPack = Open("seasons.orwp");
        var warps = WarpCatalog.Read(warpPack, game);

        var ground = new LogicalRoomGround(address, selected.Tileset, collision, terrain);
        foreach (var (fromFront, expected) in new[]
        {
            (true, "fba3fdfef833f44a32fad4a302ff5323abc6c320031660d994348845649849eb"),
            (false, "f633346081fbca4434a2a6f63311d1d7da495c2eb1df2beed77472338a9d7a6b"),
        })
        {
            var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, ground,
                new WalkingPosition(fromFront ? (ushort)0x6900 : (ushort)0x4700, 0x5800));
            walk.EnableGroundEffects(initialFacing: fromFront ? 3 : 1);
            var enemy = new SwordMoblin(position, source.Subtype, art, motion, new OracleRandom(8), 1);
            enemy.Tick(walk.Position, collision.Tiles, new RoomPartSlots());
            if (enemy.Direction != 1)
                throw new InvalidDataException("The duel fixture did not face east.");
            var contact = new RoomWeaponContact();
            using var trace = new MemoryStream();
            using var writer = new BinaryWriter(trace);
            for (var tick = 0; tick < 16; tick++)
            {
                walk.Tick(tick == 0 ? (fromFront ? DPad.Left : DPad.Right) : DPad.None, swordHeld: tick == 0);
                contact.Update(walk.Vitality);
                enemy.TickRecoil(collision.Tiles);
                if (walk.Sword.Active)
                    enemy.ResolveSword(artwork.BladeAt(walk.Position, walk.Facing, walk.Sword.Phase), walk.Position, contact);
                writer.Write(walk.Position.Y);
                writer.Write(walk.Position.X);
                writer.Write(walk.Vitality.KnockbackAngle);
                writer.Write((byte)walk.Vitality.Knockback);
                writer.Write(enemy.Position.Y);
                writer.Write(enemy.Position.X);
                writer.Write((byte)enemy.Health);
                writer.Write((byte)enemy.Protection);
                writer.Write((byte)enemy.KnockbackAngle);
                writer.Write((byte)enemy.KnockbackTicks);
            }
            if (Digest(trace.ToArray()) != expected)
                throw new InvalidDataException($"Native Sword Masked Moblin duel fromFront={fromFront} differs: {Digest(trace.ToArray())}: {Convert.ToHexString(trace.ToArray())}.");
        }

        var lootParts = new RoomGroundDrops();
        var defeatedVisit = RoomEnemyActors.Admit(address, [source], motion, collision, new OracleRandom(8), swordMoblin: art);
        defeatedVisit.BindPartSlots(lootParts.PartSlots);
        var rearTarget = new WalkingPosition(0x4700, 0x5800);
        defeatedVisit.Tick(0, rearTarget, collision.Tiles);
        var defeatedMoblin = defeatedVisit.SwordMoblins.Single();
        var lethal = new SwordBlade(position, 4, 4, (byte)(256 - art.Health));
        if (defeatedMoblin.ResolveSword(lethal, rearTarget, new RoomWeaponContact()) != SwordImpact.Hit)
            throw new InvalidDataException("A lethal rear strike did not hit the native body.");
        var memory = new RoomEnemyMemory();
        memory.Enter(address.Index);
        var deathVitality = new LinkVitality();
        var wallet = new RupeeWallet();
        for (var tick = 5; tick <= 33; tick++)
        {
            defeatedVisit.Tick(tick - 1, rearTarget, collision.Tiles, deferProjectiles: true);
            foreach (var loot in defeatedVisit.LootSources())
                lootParts.AddSmoke(loot);
            defeatedVisit.TickProjectiles(collision.Tiles);
            defeatedVisit.RememberDefeats(memory, address.Index);
            lootParts.Tick(tick, rearTarget, deathVitality, wallet, null);
            if (tick == 13 && (defeatedMoblin.SwordSlot != 0 || defeatedMoblin.Defeat.Age >= 0))
                throw new InvalidDataException("The sword disappeared before lethal recoil completed.");
            if (tick == 14)
            {
                if (defeatedMoblin.SwordSlot != -1 || defeatedMoblin.Defeat.Age != 0 || defeatedMoblin.Position.X != 0x6800 ||
                    lootParts.PartSlots.Reserve() != 0 || lootParts.PartSlots.Reserve() != 2)
                    throw new InvalidDataException("Native defeat did not move from sword slot 0 to smoke slot 1.");
                lootParts.PartSlots.Release(0);
                lootParts.PartSlots.Release(2);
            }
            if (defeatedVisit.EnemyCount != (tick < 33 ? 1 : 0))
                throw new InvalidDataException("Native defeat count decremented outside the final smoke update.");
        }
        memory.Enter(1);
        var reentry = RoomEnemyActors.Admit(address, [source], motion, collision, new OracleRandom(8),
            defeated: memory.Enter(address.Index), swordMoblin: art);
        if (reentry.SwordMoblins.Count != 0 || reentry.EnemyCount != 0)
            throw new InvalidDataException("Defeated Sword Masked Moblin returned before the room memory cleared.");

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
        static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }
}
