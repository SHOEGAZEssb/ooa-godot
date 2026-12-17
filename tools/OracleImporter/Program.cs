using System.Globalization;

namespace Oracles.Importer;

internal static class Program
{
    public static int Main(string[] args)
    {
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            if (args is ["manifest", var root, var path])
            {
                GeneratedAssetManifest.Capture(root).WriteTsv(path);
                return 0;
            }
            if (args is ["import", var tools, var source, var ages, var seasons, var agesSymbols,
                var seasonsSymbols, var output, var parallelism, .. var options] &&
                int.TryParse(parallelism, out int workers) && workers is >= 1 and <= 32 &&
                options.All(option => option is "--verify" or "--force" or "--profile"))
            {
                var job = new OfflineCompiler(Path.GetFullPath(tools), Path.GetFullPath(source),
                    ages, seasons, agesSymbols, seasonsSymbols, Path.TrimEndingDirectorySeparator(Path.GetFullPath(output)));
                job.Run(workers, options.Contains("--force"), options.Contains("--verify"), options.Contains("--profile"));
                return 0;
            }
            Console.Error.WriteLine(
                "Usage: Oracles.Importer import <tools> <source> <ages> <seasons> <ages.sym> <seasons.sym> <output> <workers> [--verify] [--force] [--profile]\n" +
                "       Oracles.Importer manifest <asset-root> <output.tsv>");
            return 2;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }
}
