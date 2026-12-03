using Oracle.Core;
using System.Security.Cryptography;

internal static class DungeonScriptChecks
{
    internal static void Verify(string directory)
    {
        foreach (var (game, keyRoom, chestRoom, keyCount, revealCount, digest) in new[]
        {
            (Game.Ages, (byte)0x1e, (byte)0x30, 8, 24, "011406044a2361c7bfad0c815131d920b192877c2eae610a6d1b69e6d695c7ce"),
            (Game.Seasons, (byte)0x1b, (byte)0x14, 12, 22, "cfd27380565ff85e0f91b5c5df52fc9e2a8d89ce521afbb8ce3ff61574bad79e"),
        })
        {
            var name = game.ToString().ToLowerInvariant();
            using var objects = File.OpenRead(Path.Combine(directory, name + ".orob"));
            var world = RoomObjectCatalog.Read(objects, game);
            using var scripts = File.OpenRead(Path.Combine(directory, name + ".orsc"));
            var catalog = DungeonScriptCatalog.Read(scripts, game);
            var counts = new int[3];
            for (byte group = 0; group < 8; group++)
            for (var room = 0; room < 256; room++)
                foreach (var actor in catalog.Admit(world.Records(group, (byte)room).ToArray()))
                    counts[actor.Subtype]++;
            Require(counts[1] == keyCount && counts[2] == revealCount, $"{game}: shared script placement inventory differs.");

            using var trace = new MemoryStream();
            foreach (var (subtype, room) in new[] { (1, keyRoom), (2, chestRoom) })
            for (var scenario = 0; scenario < 3; scenario++)
            {
                var actor = catalog.Admit(world.Select(4, room)).Single(script => script.Subtype == subtype);
                byte roomFlags = (byte)(scenario == 1 ? 0x20 : 0);
                byte tile = 0, puffs = 0, keys = 0, treasure = 0, variant = 0, keyY = 0, keyX = 0;
                for (var tick = 0; tick < 50; tick++)
                {
                    byte sounds = 0;
                    var enemies = tick < 2 ? 2 : tick < 4 ? 1 : 0;
                    var ready = scenario != 2 || tick >= 3;
                    var paused = scenario == 2 && tick is >= 5 and <= 7;
                    foreach (var action in actor.Tick(enemies, roomFlags, ready, paused))
                    {
                        switch (action.Effect)
                        {
                            case RoomSceneEffect.SpawnTreasure:
                                keys++;
                                (treasure, variant, keyY, keyX) = ((byte)(action.Value >> 8), (byte)action.Value, actor.Y, actor.X);
                                break;
                            case RoomSceneEffect.PlaySound when action.Value == 0x4d: sounds++; break;
                            case RoomSceneEffect.SpawnPuff: puffs++; break;
                            case RoomSceneEffect.SetTile: tile = (byte)action.Value; break;
                            default: throw new InvalidDataException("Unexpected command in the common dungeon script.");
                        }
                    }
                    trace.Write([(byte)(actor.Complete ? 0 : 1), actor.State, actor.RadiusY, actor.RadiusX,
                        tile, puffs, keys, treasure, variant, keyY, keyX, sounds]);
                }
            }

            var actual = Convert.ToHexString(SHA256.HashData(trace.ToArray())).ToLowerInvariant();
            Require(actual == digest, $"{game}: native common dungeon script trace differs: {actual}.");
        }
    }

    private static void Require(bool condition, string problem)
    {
        if (!condition)
            throw new InvalidDataException(problem);
    }
}
