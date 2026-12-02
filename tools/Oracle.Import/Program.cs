using Oracle.Core;
using Oracle.Import;

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: Oracle.Import <oracles-disasm-checkout> <generated-output-directory>");
    return 2;
}

var source = Path.GetFullPath(args[0]);
var destination = Path.GetFullPath(args[1]);
try
{
    // validate both games before replacing either generated artifact
    var packs = new[] { SourceLayouts.Import(source, Game.Ages), SourceLayouts.Import(source, Game.Seasons) };
    Directory.CreateDirectory(destination);
    foreach (var pack in packs)
    {
        var path = Path.Combine(destination, pack.Game.ToString().ToLowerInvariant() + ".orly");
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = File.Create(temporary))
                pack.Write(stream);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }

        Console.WriteLine($"{pack.Game}: {pack.Count} physical layouts -> {path}");
    }

    return 0;
}
catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
