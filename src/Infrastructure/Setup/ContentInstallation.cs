using System.IO;
using System.Text.Json;
using System.Threading;

namespace Oracles;

/// <summary>Publishes a verified pack and its input preferences together under user://content.</summary>
internal sealed class ContentInstallation(string directory, OfflineImport importer)
{
    private sealed record Installation(Guid Generation, string? Ages, string? Seasons, bool KeepCopies);
    private string Manifest => Path.Combine(directory, "active.json");
    private string Archive(Guid id) => Path.Combine(directory, $"{id:N}.zip");
    private string Copy(Guid id, OracleGame game) => Path.Combine(directory, $"{id:N}.{game}.gbc");
    private Installation? _current;
    internal bool KeepsCopies => _current?.KeepCopies == true;

    internal string? Input(OracleGame game) => _current is null ? null :
        KeepsCopies ? Copy(_current.Generation, game) :
        game == OracleGame.Ages ? _current.Ages : _current.Seasons;

    internal string? FindVerified()
    {
        _current = null;
        if (!File.Exists(Manifest)) return null;
        try { _current = JsonSerializer.Deserialize<Installation>(File.ReadAllText(Manifest)); }
        catch (JsonException) { return null; }
        if (_current is null) return null;
        string path = Archive(_current.Generation);
        if (!File.Exists(path)) return null;
        using var pack = File.OpenRead(path);
        return importer.Verify(pack) ? path : null;
    }

    internal string Install(string agesPath, byte[] ages, string seasonsPath, byte[] seasons,
        bool keepCopies, CancellationToken cancellation)
    {
        byte[] pack = importer.Decode(ages, seasons, cancellation);
        Directory.CreateDirectory(directory);
        // the manifest may be missing. Only collect our generation filenames, and only before staging.
        string[] oldCopies = keepCopies ? [] : Directory.GetFiles(directory, "*.gbc").Where(IsPrivateCopy).ToArray();
        Guid id = Guid.NewGuid();
        string archive = Archive(id);
        string pending = archive + ".tmp";
        var next = new Installation(id, Remember(agesPath), Remember(seasonsPath), keepCopies);
        try
        {
            File.WriteAllBytes(archive, pack);
            using (var stream = File.OpenRead(archive))
                if (!importer.Verify(stream)) throw new IOException("Could not verify the installed pack.");
            if (keepCopies)
            {
                SaveCopy(OracleGame.Ages, ages);
                SaveCopy(OracleGame.Seasons, seasons);
            }
            File.WriteAllText(pending, JsonSerializer.Serialize(next));
            cancellation.ThrowIfCancellationRequested();
            File.Move(pending, Manifest, overwrite: true);
        }
        catch
        {
            Remove(id);
            throw;
        }
        Installation? previous = _current;
        _current = next;
        if (previous is not null) Remove(previous.Generation, removeCopies: keepCopies);
        foreach (string copy in oldCopies) RemoveFile(copy);
        return archive;

        // switching off private copies also forgets the paths that are about to be removed.
        string? Remember(string path) => keepCopies || IsPrivateCopy(path) ? null : path;

        void SaveCopy(OracleGame game, byte[] bytes)
        {
            string path = Copy(id, game);
            File.WriteAllBytes(path, bytes);
            if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
                throw new IOException($"Could not verify the {game} copy.");
        }
    }

    private bool IsPrivateCopy(string path)
    {
        string name = Path.GetFileName(path);
        return name.Split('.') is [var generation, nameof(OracleGame.Ages) or nameof(OracleGame.Seasons), "gbc"] &&
            Guid.TryParseExact(generation, "N", out _) &&
            Path.Combine(directory, name).Replace('\\', '/').Equals(path.Replace('\\', '/'),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    private void Remove(Guid id, bool removeCopies = true)
    {
        RemoveFile(Archive(id));
        RemoveFile(Archive(id) + ".tmp");
        if (!removeCopies) return;
        RemoveFile(Copy(id, OracleGame.Ages));
        RemoveFile(Copy(id, OracleGame.Seasons));
    }

    private static void RemoveFile(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Could not remove old setup file '{path}': {ex.Message}");
        }
    }
}
