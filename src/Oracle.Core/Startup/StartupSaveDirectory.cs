using System.Text;

namespace Oracle.Core;

/// <summary>Separate new-file metadata for the clean-room game, never a native or legacy save reader.</summary>
public sealed class StartupSaveDirectory(string directory, Game game) : IStartupFiles
{
    private readonly string _directory = Path.GetFullPath(directory);

    public StartupFile? Read(int slot)
    {
        var path = PathForSlot(slot);
        byte[] raw;
        try
        {
            raw = File.ReadAllBytes(path);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }

        if (raw.Length != 14 || !raw.AsSpan(0, 5).SequenceEqual("ORFS\x01"u8) ||
            raw[5] != (byte)game || raw[6] != slot || raw[8] is 0 or > StartupFile.NameCapacity)
            throw new InvalidDataException("This is not a valid clean-room startup slot.");
        var file = new StartupFile(Encoding.ASCII.GetString(raw.AsSpan(9, raw[8])), raw[7]);
        return file.IsValid ? file : throw new InvalidDataException("Invalid clean-room startup slot name or message speed.");
    }

    public void Create(int slot, StartupFile file) => Write(slot, file, overwrite: false);

    public void SetMessageSpeed(int slot, byte speed)
    {
        var file = Read(slot) ?? throw new InvalidOperationException("Cannot update the speed of an empty slot.");
        if (file.MessageSpeed != speed)
            Write(slot, file with { MessageSpeed = speed }, overwrite: true);
    }

    private string PathForSlot(int slot)
    {
        if ((uint)slot >= FileSelection.Slots)
            throw new ArgumentOutOfRangeException(nameof(slot));
        return Path.Combine(_directory, $"{game.ToString().ToLowerInvariant()}-slot-{slot + 1}.orfs");
    }

    private void Write(int slot, StartupFile file, bool overwrite)
    {
        var path = PathForSlot(slot);
        if (!file.IsValid)
            throw new ArgumentException("A startup file needs a valid native name and message speed.", nameof(file));
        Directory.CreateDirectory(_directory);
        var temporary = path + $".{Guid.NewGuid():N}.tmp";
        var data = new byte[14];
        "ORFS\x01"u8.CopyTo(data);
        data[5] = (byte)game;
        data[6] = (byte)slot;
        data[7] = file.MessageSpeed;
        data[8] = (byte)file.Name.Length;
        Encoding.ASCII.GetBytes(file.Name, data.AsSpan(9));
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(data);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }
}
