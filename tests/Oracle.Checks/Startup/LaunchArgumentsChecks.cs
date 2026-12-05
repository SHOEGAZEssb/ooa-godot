using Oracle.Core;
using Oracle.Desktop;

internal static class LaunchArgumentsChecks
{
    internal static void Verify()
    {
        Check([], LaunchRoute.SelectGame, Game.Ages);
        Check(["--game=ages"], LaunchRoute.StartGame, Game.Ages);
        Check(["--game=seasons", "--check-gameplay-audio"], LaunchRoute.StartGame, Game.Seasons, verifyAudio: true);
        Check(["--startup-preview"], LaunchRoute.StartGame, Game.Ages);
        Check(["--game=seasons", "--check-first-sword"], LaunchRoute.Diagnostic, Game.Seasons);
        Check(["--game=ages", "--logical-room=0039", "--play-room", "--room-input-replay=walk.bin"],
            LaunchRoute.Diagnostic, Game.Ages);
        Check(["--check"], LaunchRoute.Diagnostic, Game.Ages);

        foreach (var game in new[] { Game.Ages, Game.Seasons })
        {
            var landing = GameplayProgress.OpeningResume(game);
            var normal = RoomOpeningOptions.ForSession(landing);
            if (!normal.WalkLogical || !normal.Actors || normal.Logical != landing.Room.ToString()[1..] ||
                normal.FixtureEquipment || normal.FixtureFeather || normal.FixtureSword ||
                normal.FixtureDiverEssence || normal.FixtureDiverTrade)
                throw new InvalidDataException("A normal saved game was treated as a diagnostic loadout.");

            var test = RoomOpeningOptions.Parse(game,
                ["--logical-room=0039", "--play-room", "--room-actors", "--fixture-running-jump"], default);
            if (!test.FixtureRunningJump || test.FixtureSword || test.FixtureEquipment || test.Logical != "0039")
                throw new InvalidDataException("The diagnostic setup was not isolated from normal startup.");
        }

        string[] diver = ["--game=seasons", "--logical-room=05bd", "--play-room", "--room-actors"];
        Check([.. diver, "--fixture-diver-trade"], LaunchRoute.Diagnostic, Game.Seasons);
        var withoutPrerequisites = RoomOpeningOptions.Parse(Game.Seasons, diver, default);
        var withEssence = RoomOpeningOptions.Parse(Game.Seasons, [.. diver, "--fixture-diver-essence"], default);
        var withTrade = RoomOpeningOptions.Parse(Game.Seasons, [.. diver, "--fixture-diver-trade"], default);
        if (withoutPrerequisites.FixtureDiverEssence || withoutPrerequisites.FixtureDiverTrade ||
            !withEssence.FixtureDiverEssence || withEssence.FixtureDiverTrade ||
            !withTrade.FixtureDiverEssence || !withTrade.FixtureDiverTrade)
            throw new InvalidDataException("Diver prerequisites must be explicit diagnostic state.");

        try
        {
            RoomOpeningOptions.Parse(Game.Ages,
                ["--logical-room=0039", "--play-room", "--fixture-shovel", "--fixture-bomb"], default);
            throw new InvalidDataException("Accepted two mutually exclusive diagnostic loadouts.");
        }
        catch (ArgumentException) { }

        static void Check(string[] args, LaunchRoute route, Game game, bool verifyAudio = false)
        {
            if (LaunchArguments.Parse(args) != new LaunchRequest(route, game, verifyAudio))
                throw new InvalidDataException($"Wrong launch route for [{string.Join(", ", args)}].");
        }
    }
}
