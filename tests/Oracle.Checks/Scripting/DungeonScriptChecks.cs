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
                    if (actor.Interaction == 0x12)
                        counts[actor.Subtype]++;
            Require(counts[1] == keyCount && counts[2] == revealCount, $"{game}: shared script placement inventory differs.");

            using var admissions = File.OpenRead(Path.Combine(directory, name + ".orat"));
            var choices = RoomTilesetCatalog.Read(admissions, game);
            using var layouts = File.OpenRead(Path.Combine(directory, name + ".orly"));
            var map = LayoutPack.Read(layouts, game);
            using var trace = new MemoryStream();
            foreach (var (subtype, room) in new[] { (1, keyRoom), (2, chestRoom) })
            for (var scenario = 0; scenario < 3; scenario++)
            {
                var selected = game == Game.Seasons ? choices.SeasonsRoom(4, room, Season.Spring) : choices.AgesRoom(4, room);
                using var propertyBytes = File.OpenRead(Path.Combine(directory, $"{name}-metatiles-{MetatileProperties.Key(selected)}.ormt"));
                var metatiles = MetatileProperties.Read(propertyBytes, game, selected);
                var (collision, _) = metatiles.Compose(map.Get(selected.Layout), largeLogicalGroup: true);
                var tiles = new RoomTileState(collision);
                var scriptsInRoom = new RoomRewardScripts(catalog, world.Select(4, room), tiles, metatiles);
                var actor = scriptsInRoom.Actors.Single(script => script.Subtype == subtype);
                byte roomFlags = (byte)(scenario == 1 ? 0x20 : 0);
                byte puffs = 0, keys = 0, treasure = 0, variant = 0, keyY = 0, keyX = 0;
                for (var tick = 0; tick < 50; tick++)
                {
                    byte sounds = 0;
                    var enemies = tick < 2 ? 2 : tick < 4 ? 1 : 0;
                    var ready = scenario != 2 || tick >= 3;
                    var paused = scenario == 2 && tick is >= 5 and <= 7;
                    foreach (var action in scriptsInRoom.Tick(enemies, roomFlags, ready, paused))
                    {
                        switch (action.Effect)
                        {
                            case RoomSceneEffect.SpawnTreasure:
                                keys++;
                                (treasure, variant, keyY, keyX) = ((byte)(action.Value >> 8), (byte)action.Value, action.Y, action.X);
                                break;
                            case RoomSceneEffect.PlaySound when action.Value == 0x4d: sounds++; break;
                            case RoomSceneEffect.SpawnPuff: puffs++; break;
                            default: throw new InvalidDataException("Unexpected command in the common dungeon script.");
                        }
                    }
                    trace.Write([(byte)(actor.Complete ? 0 : 1), actor.State, actor.RadiusY, actor.RadiusX,
                        tiles.MetatileOr(actor.Tile, 0), puffs, keys, treasure, variant, keyY, keyX, sounds]);
                }

                if (subtype == 2 && scenario != 1)
                    Require(tiles.ChangedTiles.Count == 1 && tiles.MetatileOr(actor.Tile, 0) == TreasureChest.ClosedMetatile &&
                        tiles.Collisions[actor.Tile] == 15, $"{game}: a revealed chest must update both tile and collision.");
                else
                    Require(tiles.ChangedTiles.Count == 0, $"{game}: an absent reveal changed the room.");

                var waitingTiles = new RoomTileState(collision);
                var waiting = new RoomRewardScripts(catalog, world.Select(4, room), waitingTiles, metatiles);
                for (var tick = 0; tick < 50; tick++)
                    Require(waiting.Tick(enemyCount: null, roomFlags: 0).Count == 0, $"{game}: unknown encounter emitted a reward.");
                Require(waitingTiles.ChangedTiles.Count == 0, $"{game}: unknown encounter revealed a chest.");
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
