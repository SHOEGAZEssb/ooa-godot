using Oracle.Core;
using System.Security.Cryptography;

internal static class LogicalContactChecks
{
    internal static void Verify(string directory)
    {
        VerifyGame(Game.Seasons, roomId: 4, isolated: true);
        VerifyGame(Game.Ages, roomId: 0x0a, isolated: false);

        void VerifyGame(Game game, byte roomId, bool isolated)
        {
            var name = game.ToString().ToLowerInvariant();
            Stream Open(string suffix) => File.OpenRead(Path.Combine(directory, name + suffix));
            var roomAddress = new LayoutAddress(4, roomId);
            using var tilesetBytes = Open(".orat");
            var tilesets = RoomTilesetCatalog.Read(tilesetBytes, game);
            var selection = game == Game.Seasons ? tilesets.SeasonsRoom(4, roomId, Season.Spring) : tilesets.AgesRoom(4, roomId);
            using var layoutBytes = Open(".orly");
            var layout = LayoutPack.Read(layoutBytes, game).Get(selection.Layout);
            using var propertyBytes = Open($"-metatiles-{MetatileProperties.Key(selection)}.ormt");
            var (collision, terrain) = MetatileProperties.Read(propertyBytes, game, selection).Compose(layout, true);
            using var walkBytes = Open(".orwk");
            var walking = GroundWalking.Read(walkBytes, game);
            using var actorBytes = Open(".orfl");
            var motion = ActorMotion.Read(actorBytes, game);
            using var objectBytes = Open(".orob");
            var objects = RoomObjectCatalog.Read(objectBytes, game);
            using var edgeBytes = Open(".orst");
            var edges = OverworldEdges.Read(edgeBytes, game);
            using var warpBytes = Open(".orwp");
            var warps = WarpCatalog.Read(warpBytes, game);
            using var keese = Open(game == Game.Seasons ? "-first-sword.orfk" : "-keese.orke");
            var seasons = game == Game.Seasons ? FixedKeeseCapture.Read(keese) : null;
            var ages = game == Game.Ages ? KeeseArtwork.Read(keese) : null;
            var body = seasons?.Contact ?? ages!.Contact;
            if (body != new BodyContact(4, 6, 0xfc, 0x22, 0x0f))
                throw new InvalidDataException("Unexpected original Keese body collision response.");

            var room = new LogicalRoomGround(roomAddress, selection.Tileset, collision, terrain);
            for (var trial = 0; trial < 2; trial++)
            {
                var x = (game == Game.Seasons ? 0x5080 : 0x9080) + trial * 0x400;
                var y = game == Game.Seasons ? 0x1880 : 0x4880;
                var walk = new LogicalRoomWalk(walking, edges, warps, _ => null, room, new((ushort)x, (ushort)y));
                var source = objects.Select(4, roomId).ToArray();
                var records = isolated
                    ? source.Where(record => record.Kind == RoomObjectKind.FixedEnemy).Skip(2).Take(1).ToArray()
                    : source;
                walk.EnableEnemies((ground, incoming, defeated) => RoomEnemyActors.Admit(ground.Address, records,
                    motion, ground.Collision, new OracleRandom(0x715a), incoming, defeated), body, ScreenEdge.Up);
                // The native proof starts its first contact pass with an initialized flock.
                walk.Enemies!.Tick(0);
                using var data = new MemoryStream();
                using var writer = new BinaryWriter(data);
                for (var tick = 0; tick < 18; tick++)
                {
                    walk.Tick(DPad.None);
                    writer.Write(walk.Position.Y);
                    writer.Write(walk.Position.X);
                    writer.Write((byte)walk.Vitality.Health);
                    writer.Write(walk.Vitality.PendingDamage);
                    writer.Write((byte)walk.Vitality.Invulnerability);
                    writer.Write(walk.Vitality.KnockbackAngle);
                    writer.Write((byte)walk.Vitality.Knockback);
                }

                var actual = data.ToArray();
                var hash = Convert.ToHexString(SHA256.HashData(actual)).ToLowerInvariant();
                var matches = seasons is not null
                    ? seasons.ContactTrace.AsSpan(trial * 18 * 9, 18 * 9).SequenceEqual(actual)
                    : hash == (trial == 0 ? "5f97941797306d4868ae201dd7b6ca40611a38e382fa38fa0d481f190b844f35"
                        : "d502bfcbf1f27d95b5d2e889895ac3b80085e2ee60347ff8a464318c2234bad9");
                if (!matches)
                    throw new InvalidDataException($"{game} Keese contact trial {trial} diverged: {hash}.");
            }

            var swordStart = game == Game.Seasons ? new WalkingPosition(0x4880, 0x2880) : new WalkingPosition(0x8880, 0x5880);
            var fight = new LogicalRoomWalk(walking, edges, warps, _ => null, room, swordStart);
            var single = isolated
                ? objects.Select(4, roomId).Where(record => record.Kind == RoomObjectKind.FixedEnemy).Skip(2).Take(1).ToArray()
                : objects.Select(4, roomId).Where(record => record.Kind == RoomObjectKind.RandomEnemy)
                    .Select(record => record with { Flags = (byte)((record.Flags & 0x1f) | 0x20) }).ToArray();
            fight.EnableEnemies((ground, incoming, defeated) => RoomEnemyActors.Admit(ground.Address, single,
                motion, ground.Collision, new OracleRandom(0x715a), incoming, defeated), body, ScreenEdge.Up);
            fight.Enemies!.Tick(0);
            using var swordBytes = Open("-link-swing.orsw");
            fight.EnableSword(LinkSwordArtwork.Read(swordBytes, game), initialFacing: 0);
            fight.Inventory.Grant(InventoryItem.Sword, 1);
            var actor = fight.Enemies.Keese!.Actors.Single();
            var expected = seasons?.DefeatTrace ?? ages!.DefeatTrace;

            for (var tick = 0; tick < 60; tick++)
            {
                fight.Tick(DPad.None, tick == 0 ? ItemButtons.B : ItemButtons.None);
                var (x, y) = actor.Visible ? actor.Position : default;
                ReadOnlySpan<byte> actual = [(byte)(actor.Visible ? 1 : 0), (byte)y, (byte)(y >> 8), (byte)x, (byte)(x >> 8),
                    (byte)actor.Health, (byte)(actor.Visible ? actor.Protection : 0), (byte)(actor.Visible ? actor.KnockbackAngle : 0),
                    (byte)actor.KnockbackTicks, (byte)fight.Enemies.EnemyCount!.Value, (byte)(actor.Defeat.Frame ?? 0xff)];
                var row = expected.AsSpan(tick * 11, 11);
                if (!row.SequenceEqual(actual))
                    throw new InvalidDataException($"{game} shared sword defeat at {tick}: native {Convert.ToHexString(row)}, rewrite {Convert.ToHexString(actual)}.");
            }
            if (fight.DefeatedSlots != 2)
                throw new InvalidDataException("A verified sword defeat did not enter the logical room's remembered slot.");

            if (game != Game.Seasons)
                return;
            var lootRandom = new OracleRandom(1); // Original fixed point of the RNG makes the heart roll reproducible.
            using var lootPack = Open(".orir");
            var loot = new LogicalRoomWalk(walking, edges, warps, _ => null, room, new(0x3880, 0x1880));
            loot.EnableEnemies((ground, incoming, defeated) => RoomEnemyActors.Admit(ground.Address, single,
                motion, ground.Collision, lootRandom, incoming, defeated), body, ScreenEdge.Up);
            loot.EnableGroundItemDrop(1);
            loot.EnableItemDropRules(ItemDropRules.Read(lootPack, game), lootRandom);
            loot.Enemies!.Tick(0);
            using var swordForLoot = Open("-link-swing.orsw");
            loot.EnableSword(LinkSwordArtwork.Read(swordForLoot, game), initialFacing: 1);
            loot.Inventory.Grant(InventoryItem.Sword, 1);
            var victim = loot.Enemies.Keese!.Actors.Single();
            for (var tick = 0; tick < 60; tick++)
            {
                loot.Tick(DPad.None, tick == 0 ? ItemButtons.B : ItemButtons.None);
                if (victim.Defeat.Age < EnemyDefeatPuff.Duration && loot.GroundDrops.Any())
                    throw new InvalidDataException("The ordinary enemy dropped its item before the smoke finished.");
                if (!victim.Defeat.FinishedThisUpdate)
                    continue;
                if (loot.GroundDrops.SingleOrDefault() is not { Kind: 1, State: 0, Slot: 0 } drop ||
                    drop.Position != new WalkingPosition((ushort)(victim.Position.X & 0xff00), (ushort)(victim.Position.Y & 0xff00)) ||
                    loot.Enemies.EnemyCount != 0 || !victim.Defeat.OwnsDropPart)
                {
                    var cell = ((victim.Position.Y >> 8) & 0xf0) | (victim.Position.X >> 12);
                    throw new InvalidDataException($"The shared sword fight failed to convert its smoke slot to a heart: "
                        + $"pos={victim.Position} cell={cell:x2} collision={loot.Collisions[cell]} terrain={loot.Room.Terrain.Types[cell]} "
                        + $"rng={lootRandom.State:x4} count={loot.Enemies.EnemyCount} part={victim.Defeat.OwnsDropPart} drops={loot.GroundDrops.Count()}.");
                }
                loot.Tick(DPad.None);
                if (!drop.Visible || drop.State != 1)
                    throw new InvalidDataException("The enemy heart must initialize on the next part update.");
                return;
            }
            throw new InvalidDataException("The common enemy did not reach its native smoke-to-item transition.");
        }
    }
}
