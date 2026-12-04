using Oracle.Core;

namespace Oracle.Desktop;

internal enum LaunchRoute { SelectGame, StartGame, Diagnostic }

internal readonly record struct LaunchRequest(LaunchRoute Route, Game Game, bool VerifyAudio);

internal static class LaunchArguments
{
    internal static LaunchRequest Parse(string[] args)
    {
        if (args.Length == 0)
            return new(LaunchRoute.SelectGame, Game.Ages, false);
        var game = Option(args, "--game=") switch
        {
            null or "ages" => Game.Ages,
            "seasons" => Game.Seasons,
            var unsupported => throw new ArgumentException($"Unsupported game: {unsupported}."),
        };
        var audioCheck = args.Contains("--check-gameplay-audio");
        var directStart = args.Contains("--startup-preview") || args.All(arg =>
            arg.StartsWith("--game=", StringComparison.Ordinal) || arg == "--check-gameplay-audio");
        return new(directStart ? LaunchRoute.StartGame : LaunchRoute.Diagnostic, game, audioCheck);
    }

    internal static string? Option(string[] args, string key) =>
        args.SingleOrDefault(arg => arg.StartsWith(key, StringComparison.Ordinal))?[key.Length..];
}
