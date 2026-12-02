using Oracle.Core;
using Oracle.Import;

if (args.Length is not (2 or 4))
{
    Console.Error.WriteLine("Usage: Oracle.Import <oracles-disasm-checkout> <generated-output-directory> [<ages.gbc> <seasons.gbc>]");
    return 2;
}

var source = Path.GetFullPath(args[0]);
var destination = Path.GetFullPath(args[1]);
try
{
    // validate both games before replacing either generated artifact
    var packs = new[] { SourceLayouts.Import(source, Game.Ages), SourceLayouts.Import(source, Game.Seasons) };
    var entrances = args.Length == 4
        ? new[] { CompiledEntranceData.Import(args[2], Game.Ages), CompiledEntranceData.Import(args[3], Game.Seasons) }
        : [];
    Directory.CreateDirectory(destination);
    foreach (var pack in packs)
    {
        var path = Path.Combine(destination, pack.Game.ToString().ToLowerInvariant() + ".orly");
        WriteAtomically(path, pack.Write);
        Console.WriteLine($"{pack.Game}: {pack.Count} physical layouts -> {path}");
    }

    foreach (var entrance in entrances)
    {
        var path = Path.Combine(destination, entrance.Game.ToString().ToLowerInvariant() + ".orad");
        WriteAtomically(path, entrance.Write);
        Console.WriteLine($"{entrance.Game}: representative room admission -> {path}");
    }

    return 0;
}
catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

static void WriteAtomically(string path, Action<Stream> write)
{
    var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
    try
    {
        using (var stream = File.Create(temporary))
            write(stream);
        File.Move(temporary, path, overwrite: true);
    }
    finally
    {
        File.Delete(temporary);
    }
}
