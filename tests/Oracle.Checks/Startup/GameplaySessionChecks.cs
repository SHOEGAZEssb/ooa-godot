using Oracle.Core;

internal static class GameplaySessionChecks
{
    internal static void Verify(string assets)
    {
        var temporary = Directory.CreateTempSubdirectory("oracle-session-");
        try
        {
            foreach (var game in new[] { Game.Ages, Game.Seasons })
            {
                var files = new StartupSaveDirectory(temporary.FullName, game);
                var other = game == Game.Ages ? Game.Seasons : Game.Ages;
                var profile = new StartupFile("Tim", 3);
                files.Create(0, profile);
                files.Create(1, profile);
                files.Create(2, profile);
                var freshSession = files.OpenSession(2, profile);
                freshSession.BindRoom(CreateRoom(assets, game));
                Check(freshSession.Resume is null);
                Reject<InvalidOperationException>(freshSession.Save);
                Check(files.ReadProgress(2) is null);
                files.SaveProgress(0, Checkpoint(game, 19));
                files.SaveProgress(1, Checkpoint(game, 73));
                var session = files.OpenSession(0, profile);
                var simulation = CreateRoom(assets, game);
                Reject<InvalidOperationException>(session.Save);
                Reject<ArgumentException>(() => session.BindRoom(CreateRoom(assets, other)));
                session.BindRoom(simulation);
                Check(session.Game == game && session.Slot == 0 && simulation.Rupees == 19);
                Reject<InvalidOperationException>(() => simulation.RestoreProgress(Checkpoint(game, 29)));
                Reject<InvalidOperationException>(() => session.BindRoom(CreateRoom(assets, game)));
                var secondSession = files.OpenSession(1, profile);
                Reject<InvalidOperationException>(() => secondSession.BindRoom(simulation));
                simulation.Inventory.Grant(InventoryItem.Shovel, 1);
                session.Save();
                session.Save();
                Check(files.ReadProgress(0)?.Inventory.Levels.Any(item => item.Item == InventoryItem.Shovel) == true);
                Check(files.ReadProgress(1)?.Hero.Rupees == 73);
                // Even a replacement with identical name and message speed is not this run's slot.
                files.SaveProgress(0, Checkpoint(game, 88));
                Reject<InvalidOperationException>(session.Save);
                Check(files.ReadProgress(0)?.Hero.Rupees == 88);
                session.Retire();
                Reject<InvalidOperationException>(session.Save);
                Reject<InvalidOperationException>(() => session.BindRoom(CreateRoom(assets, game)));
                var reopened = files.OpenSession(0, profile);
                var resumed = CreateRoom(assets, game);
                reopened.BindRoom(resumed);
                Check(resumed.Rupees == 88 && resumed.Position == GameplayProgress.OpeningResume(game).Position);
            }
        }
        finally
        {
            temporary.Delete(recursive: true);
        }
    }

    private static LogicalRoomWalk CreateRoom(string assets, Game game)
    {
        var landing = GameplayProgress.OpeningResume(game);
        var address = landing.Room;
        using var atlasBytes = Open("orat");
        var atlas = RoomTilesetCatalog.Read(atlasBytes, game);
        var selection = game == Game.Ages ? atlas.AgesRoom(address.Group, address.Index)
            : atlas.SeasonsRoom(address.Group, address.Index, (Season)landing.Variant);
        using var layouts = Open("orly");
        var layout = LayoutPack.Read(layouts, game).Get(selection.Layout);
        using var metatiles = Open("ormt", $"-metatiles-{MetatileProperties.Key(selection)}");
        var (collision, terrain) = MetatileProperties.Read(metatiles, game, selection).Compose(layout, false);
        var ground = new LogicalRoomGround(address, selection.Tileset, collision, terrain);
        using var walking = Open("orwk");
        using var edges = Open("orst");
        using var warps = Open("orwp");
        var room = new LogicalRoomWalk(GroundWalking.Read(walking, game), OverworldEdges.Read(edges, game),
            WarpCatalog.Read(warps, game), _ => null, ground, landing.Position);
        room.EnableGroundEffects(initialFacing: landing.Facing);
        return room;

        Stream Open(string suffix, string key = "") =>
            File.OpenRead(Path.Combine(assets, $"{game.ToString().ToLowerInvariant()}{key}.{suffix}"));
    }

    private static GameplayProgress Checkpoint(Game game, ushort rupees) =>
        new(game, GameplayProgress.OpeningResume(game), [GameplayProgress.OpeningStoryComplete],
            [], new ItemInventory().Snapshot(), new DungeonInventory().Snapshot(), [],
            new(rupees, 12, 12, 0, 0, 0, 0, 0, 0, SatchelSeed.Ember, false, 0));

    private static void Check(bool success)
    {
        if (!success)
            throw new InvalidDataException("A gameplay session changed the wrong slot or simulation.");
    }

    private static void Reject<T>(Action action) where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            return;
        }
        throw new InvalidDataException($"Expected {typeof(T).Name} for invalid session ownership.");
    }
}
