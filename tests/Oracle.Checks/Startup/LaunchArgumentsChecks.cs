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

        static void Check(string[] args, LaunchRoute route, Game game, bool verifyAudio = false)
        {
            if (LaunchArguments.Parse(args) != new LaunchRequest(route, game, verifyAudio))
                throw new InvalidDataException($"Wrong launch route for [{string.Join(", ", args)}].");
        }
    }
}
