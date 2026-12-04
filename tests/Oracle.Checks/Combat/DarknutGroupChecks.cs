using System.Security.Cryptography;
using Oracle.Core;

internal static class DarknutGroupChecks
{
    internal static void Verify(string directory)
    {
        const Game game = Game.Seasons;
        var address = new LayoutAddress(4, 0xcc);
        using var actorPack = Open("seasons-temple-darknut.orde");
        var darknut = DarknutCapture.Read(actorPack);
        using var art = Open("seasons-darknut-red.ordv");
        var poses = DarknutCapture.ReadVariantPoses(art, subtype: 0);
        Require(Convert.ToHexString(SHA256.HashData(poses.SelectMany(pose => pose).ToArray())).ToLowerInvariant() ==
            "9bb6d382999bc8e23f7ca2a5f179914cbc0e29e3fdd776c8314d5f40da8008f5", "Native red Darknut pose data differs.");

        using var objectPack = Open("seasons.orob");
        var objects = RoomObjectCatalog.Read(objectPack, game);
        var records = objects.Select(address.Group, address.Index, (byte)Season.Spring).ToArray();
        using var selection = Open("seasons.orat");
        var choice = RoomTilesetCatalog.Read(selection, game).SeasonsRoom(address.Group, address.Index, Season.Spring);
        using var layouts = Open("seasons.orly");
        var layout = LayoutPack.Read(layouts, game).Get(choice.Layout);
        using var properties = Open($"seasons-metatiles-{MetatileProperties.Key(choice)}.ormt");
        var (collision, _) = MetatileProperties.Read(properties, game, choice).Compose(layout, true);
        using var motionPack = Open("seasons.orfl");
        var motion = ActorMotion.Read(motionPack, game);
        var rng = new OracleRandom(0x1234);
        var visit = RoomEnemyActors.Admit(address, records, motion, collision, rng, darknut: darknut, hasRedDarknut: true);
        Require(visit.Darknuts.Select(enemy => enemy.Position).SequenceEqual(new WalkingPosition[]
            { new(0x7800, 0x7800), new(0xd800, 0x1800) }) && visit.EnemyCount == 2, "Native ordered pair did not admit.");

        using var trace = new MemoryStream();
        using var writer = new BinaryWriter(trace);
        for (var tick = 1; tick <= 384; tick++)
        {
            visit.Tick(tick, new(0x8800, 0x6800), collision.Tiles);
            foreach (var actor in visit.Darknuts)
            {
                writer.Write(actor.Position.Y);
                writer.Write(actor.Position.X);
                writer.Write((byte)actor.State);
                writer.Write((byte)actor.Countdown);
                writer.Write((byte)actor.ChaseCooldown);
                writer.Write((byte)actor.Direction);
                writer.Write((byte)actor.Angle);
                writer.Write((byte)actor.PoseTicks);
                writer.Write((byte)actor.Frame);
                writer.Write((byte)actor.Health);
            }
            writer.Write(rng.State);
        }
        var actual = Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant();
        Require(actual == "1a91cf6dc767e8fd85115cdbdd8ea04b11772dd3abdbaa0d150f42fbf1238786", $"The paired Darknut trace differs: {actual}.");

        var returned = RoomEnemyActors.Admit(address, records, motion, collision, new(0x1234),
            defeated: 1 << 1, darknut: darknut, hasRedDarknut: true);
        Require(returned.Darknuts is [{ Position: { X: 0xd800, Y: 0x1800 } }] && returned.EnemyCount == 1,
            "Reloading the pair after a remembered defeat did not preserve the second actor's placement.");

        Stream Open(string name) => File.OpenRead(Path.Combine(directory, name));
    }

    private static void Require(bool matches, string problem)
    {
        if (!matches)
            throw new InvalidDataException(problem);
    }
}
