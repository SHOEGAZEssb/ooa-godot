using System.IO;
using System.Security;

namespace Oracles;

/// <summary>Explicit disk boundary for game-specific file images and their recovery copies.</summary>
public static class OracleSaveStore
{
    public const int SlotCount = 3;
    internal static OracleSaveData LoadOrCreate(string path, OracleGame game)
    {
        string absolutePath = ProjectSettings.GlobalizePath(path);
        if (TryLoad(absolutePath, out OracleSaveData? save, game))
            return save!;
        if (TryLoad(absolutePath + ".bak", out save, game))
            return save!;
        if (File.Exists(absolutePath) || File.Exists(absolutePath + ".bak"))
            throw new InvalidDataException($"Neither save copy is valid: {absolutePath}");
        return OracleSaveData.CreateStandardGame(game);
    }

    /// <summary>Writes one validated image to the primary file and backup, including on first save.</summary>
    public static SaveResult Save(OracleSaveData save, string path) => Save(save, path, writeBackup: true);

    internal static SaveResult ReadImport(string path, OracleGame game, out OracleSaveData? save)
    {
        save = null;
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length != OracleSaveData.FileSize)
                return SaveResult.Failed("Choose a single-slot port save (.sav, 0x550 bytes).");
            byte[] bytes = new byte[OracleSaveData.FileSize];
            stream.ReadExactly(bytes);
            return OracleSaveData.TryDeserialize(bytes, game, out save)
                ? SaveResult.Succeeded
                : SaveResult.Failed($"Invalid {game} save: game signature or checksum does not match.");
        }
        catch (Exception exception) when (IsSaveException(exception) || exception is ArgumentException)
        {
            return SaveResult.Failed(exception.Message);
        }
    }

    internal static SaveResult Export(OracleSaveData save, string path) => Save(save, path, writeBackup: false);

    private static SaveResult Save(OracleSaveData save, string path, bool writeBackup)
    {
        try
        {
            string absolutePath = Path.GetFullPath(ProjectSettings.GlobalizePath(path));
            foreach (OracleGame game in new[] { OracleGame.Ages, OracleGame.Seasons })
            for (int slot = 0; slot < SlotCount; slot++)
            {
                string primary = Path.GetFullPath(ProjectSettings.GlobalizePath(PathForSlot(slot, game)));
                if (!absolutePath.StartsWith(primary, StringComparison.OrdinalIgnoreCase)) continue;
                string suffix = absolutePath[primary.Length..].ToLowerInvariant();
                if (suffix is ".bak" or ".tmp" or ".bak.tmp" || suffix == "" && (!writeBackup || save.Game != game))
                    return SaveResult.Failed("Choose a destination outside the game's managed save slots.");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(absolutePath)!);

            byte[] serialized = save.Serialize();
            if (!OracleSaveData.TryDeserialize(serialized, save.Game, out _))
                return SaveResult.Failed("The serialized save failed its signature or checksum validation.");

            WriteCopy(absolutePath, serialized, save.Game);
            // fileManagement.saveFile writes the same image to both slots, including the first save.
            if (writeBackup) WriteCopy(absolutePath + ".bak", serialized, save.Game);
            return SaveResult.Succeeded;
        }
        catch (Exception exception) when (IsSaveException(exception) || exception is ArgumentException)
        {
            return SaveResult.Failed(exception.Message);
        }
    }

    /// <summary>Tries the backup if the primary is missing or invalid. Returns null when neither copy loads.</summary>
    internal static OracleSaveData? LoadSlot(int slot, OracleGame game)
    {
        string absolutePath = ProjectSettings.GlobalizePath(PathForSlot(slot, game));
        if (TryLoad(absolutePath, out OracleSaveData? save, game))
            return save;
        if (TryLoad(absolutePath + ".bak", out save, game))
            return save;
        return null;
    }

    /// <summary>Uses the game associated with the save and a zero-based slot.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The slot is outside the file menu.</exception>
    public static SaveResult SaveSlot(int slot, OracleSaveData save) =>
        Save(save, PathForSlot(slot, save.Game));

    internal static void EraseSlot(int slot, OracleGame game)
    {
        string absolutePath = ProjectSettings.GlobalizePath(PathForSlot(slot, game));
        DeleteIfPresent(absolutePath);
        DeleteIfPresent(absolutePath + ".bak");
        DeleteIfPresent(absolutePath + ".tmp");
        DeleteIfPresent(absolutePath + ".bak.tmp");
    }

    internal static string PathForSlot(int slot, OracleGame game)
    {
        if (slot is < 0 or >= SlotCount)
            throw new ArgumentOutOfRangeException(nameof(slot));
        string name = game switch
        {
            OracleGame.Ages => "oracle_of_ages",
            OracleGame.Seasons => "oracle_of_seasons",
            _ => throw new ArgumentOutOfRangeException(nameof(game))
        };
        return slot == 0 ? $"user://{name}.sav" : $"user://{name}_{slot + 1}.sav";
    }

    private static bool TryLoad(string path, out OracleSaveData? save, OracleGame game)
    {
        save = null;
        try
        {
            return File.Exists(path) && OracleSaveData.TryDeserialize(File.ReadAllBytes(path), game, out save);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void WriteCopy(string path, ReadOnlySpan<byte> data, OracleGame game)
    {
        string temporaryPath = Path.Combine(Path.GetDirectoryName(path)!, Path.GetRandomFileName());
        var stream = new FileStream(temporaryPath, FileMode.CreateNew, System.IO.FileAccess.Write, FileShare.None);
        try
        {
            using (stream)
            {
                stream.Write(data);
                stream.Flush(flushToDisk: true);
            }
            if (!TryLoad(temporaryPath, out _, game))
                throw new IOException("The temporary save could not be read back and validated.");
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            DeleteIfPresent(temporaryPath);
        }
    }

    private static bool IsSaveException(Exception exception) => exception is
        IOException or UnauthorizedAccessException or NotSupportedException or SecurityException;

    private static void DeleteIfPresent(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
            // a locked file remains visible in the menu and can be retried.
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (SecurityException)
        {
        }
        catch (NotSupportedException)
        {
        }
    }

}

/// <summary>A failed backup write can leave a valid new primary on disk.</summary>
public readonly record struct SaveResult(bool Success, string ErrorMessage)
{
    public static readonly SaveResult Succeeded = new(true, string.Empty);
    public static SaveResult Failed(string message) => new(false, string.IsNullOrWhiteSpace(message) ? "Unknown save error." : message);
}
