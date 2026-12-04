using Oracle.Core;
using System.Security.Cryptography;

internal static class SharedPartSlotChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Ages;
        var address = new LayoutAddress(0, 0x62);
        using var tilePack = Open("ages.orat");
        var selected = RoomTilesetCatalog.Read(tilePack, game).AgesRoom(address.Group, address.Index);
        using var layoutPack = Open("ages.orly");
        var layout = LayoutPack.Read(layoutPack, game).Get(selected.Layout);
        using var properties = Open($"ages-metatiles-{MetatileProperties.Key(selected)}.ormt");
        var (collision, terrain) = MetatileProperties.Read(properties, game, selected).Compose(layout, false);
        using var actorPack = Open("ages.orfl");
        var motion = ActorMotion.Read(actorPack, game);
        using var objects = Open("ages.orob");
        using var art = Open("ages-masked-moblin.ormb");
        using var dropPack = Open("ages.orir");
        var body = CardinalArcherCapture.Read(art).Body;
        var rules = ItemDropRules.Read(dropPack, game);
        var random = new OracleRandom(0x4f3a);
        var dropRandom = new OracleRandom(1);
        var actorObjects = RoomObjectCatalog.Read(objects, game).Select(address.Group, address.Index);
        var visit = RoomEnemyActors.Admit(address, actorObjects, motion, collision, random, archerBody: body);
        var parts = new RoomGroundDrops();
        visit.BindPartSlots(parts.PartSlots);
        var target = new WalkingPosition(0x7800, 0x3800);
        var archer = visit.Archers.Single();
        var puff = new EnemyDefeatPuff();
        var vitality = new LinkVitality();
        var wallet = new RupeeWallet();
        WalkingPosition deathPosition = default;
        using var trace = new MemoryStream();
        using var output = new BinaryWriter(trace);
        for (var tick = 1; tick <= 82; tick++)
        {
            if (tick < 15)
                visit.Tick(tick - 1, target, collision.Tiles, deferProjectiles: true);
            else
                puff.Advance();
            if (tick == 15)
            {
                deathPosition = new((ushort)(archer.Position.X & 0xff00), (ushort)(archer.Position.Y & 0xff00));
                parts.AddSmoke(new(0x20, archer.Position, puff));
            }
            visit.TickProjectiles(collision.Tiles);
            parts.Tick(tick, target, vitality, wallet, enemy => rules.RollEnemy(enemy.Enemy, dropRandom, static _ => true));

            var slots = new List<(byte Slot, byte[] Bytes)>();
            foreach (var arrow in visit.Arrows)
                Append(arrow.Slot, 0x1a, 0, (byte)(arrow.BounceRemaining > 0 ? 2 : 1), (byte)arrow.BounceRemaining,
                    arrow.Angle, arrow.Position, arrow.Z, 0x81);
            if (puff.Age is >= 0 and < EnemyDefeatPuff.Duration)
                Append(1, 2, 0x20, 1, 0, 0, deathPosition, 0, 0x82);
            foreach (var drop in parts.Active)
                Append(drop.Slot, 1, drop.Kind, drop.State, drop.Countdown, 0, drop.Position, drop.Z, drop.OamMode);

            output.Write((byte)slots.Count);
            foreach (var slot in slots.OrderBy(part => part.Slot))
                output.Write(slot.Bytes);

            void Append(byte slot, byte part, byte kind, byte state, byte counter, byte angle,
                WalkingPosition position, short z, byte visible)
                => slots.Add((slot, [slot, part, kind, state, counter, angle, (byte)position.Y, (byte)(position.Y >> 8),
                    (byte)position.X, (byte)(position.X >> 8), (byte)z, (byte)(z >> 8), visible]));
        }

        var hash = Convert.ToHexString(SHA256.HashData(trace.ToArray()));
        if (hash != "FEF468F3B44D70EB86B50EF7883681A603309DE39373B59B81484A624A00EF0E")
            throw new InvalidDataException($"Native concurrent arrows and death slots differ: {hash}.");

        var pool = new RoomPartSlots();
        for (var i = 0; i < RoomPartSlots.Capacity; i++)
            if (pool.Reserve() != i)
                throw new InvalidDataException("A fresh part did not get the lowest available slot.");
        if (pool.Reserve() != -1)
            throw new InvalidDataException("A full native part pool accepted another allocation.");
        pool.Release(4);
        pool.Release(2);
        if (pool.Reserve() != 2 || pool.Reserve() != 4 || pool.Reserve() != -1)
            throw new InvalidDataException("Part slot recycling did not preserve native allocation order.");

        // A connected play replay reaches the same concurrent allocation without forcing an enemy death.
        var ground = new LogicalRoomGround(address, selected.Tileset, collision, terrain);
        using var walkingPack = Open("ages.orwk");
        using var edgesPack = Open("ages.orst");
        using var warpPack = Open("ages.orwp");
        using var swordPack = Open("ages-link-swing.orsw");
        var fight = new LogicalRoomWalk(GroundWalking.Read(walkingPack, game), OverworldEdges.Read(edgesPack, game),
            WarpCatalog.Read(warpPack, game), _ => ground, ground, new(0x4800, 0x2800));
        var fightRandom = new OracleRandom(1);
        fight.EnableGroundItemDrop(1);
        fight.EnableItemDropRules(rules, fightRandom);
        fight.EnableGroundEffects();
        fight.EnableSword(LinkSwordArtwork.Read(swordPack, game), 0);
        fight.Inventory.Grant(InventoryItem.Sword, 1);
        fight.EnableEnemies((current, entry, defeated) => RoomEnemyActors.Admit(current.Address, actorObjects,
            motion, current.Collision, fightRandom, entry, defeated, archerBody: body), default);
        for (var tick = 1; tick <= 92; tick++)
        {
            var (move, item) = PartOverlapReplay.Input(tick);
            fight.Tick(move, item);
        }
        if (fight.Enemies?.Arrows.SingleOrDefault() is not { Slot: 0 } ||
            fight.GroundDrops.SingleOrDefault() is not { Slot: 1, Visible: true, Kind: 1 })
            throw new InvalidDataException("A playable sword fight did not retain both verified part slots.");

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));

    }
}
