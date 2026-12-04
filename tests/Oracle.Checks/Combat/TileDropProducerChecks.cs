using System.Security.Cryptography;
using Oracle.Core;

internal static class TileDropProducerChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Seasons;
        using var objectPack = Open("seasons.orob");
        using var tilesetPack = Open("seasons.orat");
        using var layoutPack = Open("seasons.orly");
        using var motionPack = Open("seasons.orfl");
        using var darknutPack = Open("seasons-temple-darknut.orde");
        var objects = RoomObjectCatalog.Read(objectPack, game);
        var tilesets = RoomTilesetCatalog.Read(tilesetPack, game);
        var layouts = LayoutPack.Read(layoutPack, game);
        var motion = ActorMotion.Read(motionPack, game);
        var darknut = DarknutCapture.Read(darknutPack);
        var temple = new LayoutAddress(0, 0x24);
        var cave = new LayoutAddress(5, 0xb3);

        VerifyVisit(temple, available: false, blocked: false, "2D3527205949BC82984E2EE59553AE1DBFA9826860F53982F2263D638A18E238");
        VerifyVisit(temple, available: true, blocked: false, "C729126987C0D1750CBF8EDBA8335AF8677887DCEC0F4FC65022640DD7EAF7E6");
        VerifyVisit(temple, available: true, blocked: true, "53A5CEF1ED42D56EF67AA60E3A63EC57A7A8A5F20888641B953E7E34EECC49B6");
        VerifyVisit(cave, available: true, blocked: false, "BADC4D84193E0E93939BE32B1194EA8D546AFF457EAF51BBA961EE9326729357");

        void VerifyVisit(LayoutAddress room, bool available, bool blocked, string hash)
        {
            var choice = tilesets.SeasonsRoom(room.Group, room.Index, Season.Spring);
            var layout = layouts.Get(choice.Layout);
            using var propertyPack = Open($"seasons-metatiles-{MetatileProperties.Key(choice)}.ormt");
            var (collision, _) = MetatileProperties.Read(propertyPack, game, choice).Compose(layout, layout.IsLarge);
            var records = objects.Select(room.Group, room.Index, (byte)Season.Spring).ToArray();
            var rng = new OracleRandom(0x1234);
            var metatile = (byte)0;
            var visit = RoomEnemyActors.Admit(room, records, motion, collision, rng, darknut: darknut, metatileAt: _ => metatile);
            var producer = visit.TileDropProducers.Single();
            var initial = layout.TileAt(producer.Cell & 15, producer.Cell >> 4);
            metatile = initial;
            TileProducedDrop? part = null;
            using var trace = new MemoryStream();
            using var output = new BinaryWriter(trace);
            for (var tick = 1; tick <= 5; tick++)
            {
                if (tick == 3)
                    metatile ^= 1;
                var space = !blocked || tick == 5;
                visit.Tick(tick, dropAvailable: _ => available, allocateDrop: drop =>
                {
                    if (!space)
                        return false;
                    if (part is not null)
                        throw new InvalidDataException("A single producer allocated twice.");
                    part = drop;
                    return true;
                });

                // Same projection as capture_temple_enemy.py --producer.
                output.Write((byte)(producer.Removed ? 0 : (producer.RoomSlot << 4) | 1));
                output.Write((byte)(producer.Removed ? 0 : 1));
                output.Write(producer.Removed ? (byte)0 : initial);
                output.Write((byte)(producer.RememberDefeat ? 1 << producer.RoomSlot : 0));
                output.Write((byte)visit.EnemyCount!.Value);
                output.Write(rng.State);
                output.Write((byte)(part is null ? 0 : 1));
                if (part is { } drop)
                {
                    output.Write(drop.Kind);
                    output.Write((byte)(drop.Position.X >> 8));
                    output.Write((byte)(drop.Position.Y >> 8));
                }
            }

            var actual = Convert.ToHexString(SHA256.HashData(trace.ToArray()));
            if (actual != hash)
                throw new InvalidDataException($"{room} native producer trace differs: {actual} ({Convert.ToHexString(trace.ToArray())}).");
            var returned = RoomEnemyActors.Admit(room, records, motion, collision, new(0x1234),
                defeated: producer.RememberDefeat ? (byte)(1 << producer.RoomSlot) : (byte)0, darknut: darknut);
            if (returned.TileDropProducers.Count != (available ? 0 : 1))
                throw new InvalidDataException("Only a successful allocation can suppress the producer on re-entry.");
        }

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }
}
