using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Oracle.Core;

/// <summary>Clean-room slots and portable copies, isolated from native and legacy saves.</summary>
public sealed class StartupSaveDirectory(string directory, Game game) : IStartupFiles
{
    public const string TransferExtension = ".oraclesave";
    private const byte PortableSlot = 0xff;
    private const int NameEnd = 14;
    private const int HeaderBytes = NameEnd + sizeof(int);
    private const int MaximumProgressBytes = 256 * 1024;
    private const int DigestBytes = SHA256.HashSizeInBytes;
    private readonly string _directory = Path.GetFullPath(directory);

    private sealed record SlotContents(StartupFile File, GameplayProgress? Progress);

    /// <summary>A validated import bound to the selected slot until the player confirms it.</summary>
    public sealed class PendingImport
    {
        internal PendingImport(StartupSaveDirectory owner, int slot, StartupFile file, GameplayProgress? progress, byte[]? before)
            => (Owner, Slot, File, Progress, Before) = (owner, slot, file, progress, before);

        internal StartupSaveDirectory Owner { get; }
        internal int Slot { get; }
        internal GameplayProgress? Progress { get; }
        internal byte[]? Before { get; }
        public StartupFile File { get; }
        public bool ReplacesFile => Before is not null;
    }

    public StartupFile? Read(int slot) => ReadSlot(slot)?.File;

    public void Create(int slot, StartupFile file) => WriteSlot(slot, new(file, null), overwrite: false);

    public void SetMessageSpeed(int slot, byte speed)
    {
        var entry = ReadSlot(slot) ?? throw new InvalidOperationException("Cannot update the speed of an empty slot.");
        if (entry.File.MessageSpeed != speed)
            WriteSlot(slot, entry with { File = entry.File with { MessageSpeed = speed } }, overwrite: true);
    }

    /// <summary>Read a clean-room checkpoint without changing the selected file.</summary>
    public GameplayProgress? ReadProgress(int slot) => ReadSlot(slot)?.Progress;

    public GameplayProgress? Load(int slot, StartupFile expected)
    {
        var entry = ReadSlot(slot);
        if (entry is null || entry.File != expected)
            throw new InvalidDataException("This save changed after it was selected.");
        return entry.Progress;
    }

    /// <summary>Atomically replace a clean-room checkpoint and retain the file's metadata.</summary>
    public void SaveProgress(int slot, GameplayProgress progress)
    {
        var entry = ReadSlot(slot) ?? throw new InvalidOperationException("Create a file before saving progress.");
        if (progress.Game != game)
            throw new ArgumentException("Cannot save progress from another game.", nameof(progress));
        WriteSlot(slot, entry with { Progress = progress }, overwrite: true);
    }

    public void Export(int slot, string path)
    {
        var entry = ReadSlot(slot) ?? throw new InvalidOperationException("This slot has no save to export.");
        var destination = TransferPath(path);
        var existing = ReadBounded(destination);
        if (existing is not null)
            _ = Decode(existing, PortableSlot);
        WriteAtomically(destination, Encode(entry, PortableSlot), overwrite: existing is not null);
    }

    public PendingImport PrepareImport(int slot, string path)
    {
        var entry = Decode(ReadBounded(TransferPath(path)) ?? throw new FileNotFoundException("Save file not found."),
            PortableSlot);
        var previous = ReadBounded(PathForSlot(slot));
        if (previous is not null)
            _ = Decode(previous, (byte)slot);
        return new(this, slot, entry.File, entry.Progress, previous);
    }

    public void ConfirmImport(PendingImport pending)
    {
        if (!ReferenceEquals(pending.Owner, this))
            throw new InvalidOperationException("This import belongs to another save directory.");
        var path = PathForSlot(pending.Slot);
        var current = ReadBounded(path);
        if ((current is null) != (pending.Before is null) ||
            current is not null && !current.AsSpan().SequenceEqual(pending.Before))
            throw new InvalidOperationException("The selected slot changed. Choose Import again.");
        WriteSlot(pending.Slot, new(pending.File, pending.Progress), overwrite: current is not null);
    }

    private SlotContents? ReadSlot(int slot) =>
        ReadBounded(PathForSlot(slot)) is { } raw ? Decode(raw, (byte)slot) : null;

    private SlotContents Decode(byte[] raw, byte slot)
    {
        var classicProfile = slot != PortableSlot && raw.Length == NameEnd && raw.AsSpan(0, 5).SequenceEqual("ORFS\x01"u8);
        if ((!classicProfile && (raw.Length < HeaderBytes + DigestBytes || !raw.AsSpan(0, 5).SequenceEqual("ORFS\x02"u8))) ||
            raw[5] != (byte)game || raw[6] != slot || raw[8] is 0 or > StartupFile.NameCapacity)
            throw new InvalidDataException("This save belongs to a different game or save format.");
        var file = new StartupFile(Encoding.ASCII.GetString(raw.AsSpan(9, raw[8])), raw[7]);
        if (!file.IsValid)
            throw new InvalidDataException("This save has an invalid name or message speed.");
        if (classicProfile)
            return new(file, null);
        var protectedSize = raw.Length - DigestBytes;
        var length = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(NameEnd, sizeof(int)));
        if (length != protectedSize - HeaderBytes ||
            !SHA256.HashData(raw.AsSpan(0, protectedSize)).AsSpan().SequenceEqual(raw.AsSpan(protectedSize)))
            throw new InvalidDataException("This save failed its integrity check.");
        var progress = length == 0 ? null : GameplayProgress.Decode(raw.AsSpan(HeaderBytes, length).ToArray(), game);
        return new(file, progress);
    }

    private byte[] Encode(SlotContents entry, byte slot)
    {
        if (!entry.File.IsValid)
            throw new ArgumentException("A save needs a valid native name and message speed.", nameof(entry));
        var progress = (entry.Progress?.Encode()).AsSpan();
        if (progress.Length > MaximumProgressBytes)
            throw new InvalidDataException("This save exceeds the maximum size.");
        var protectedSize = HeaderBytes + progress.Length;
        var raw = new byte[protectedSize + DigestBytes];
        "ORFS\x02"u8.CopyTo(raw);
        raw[5] = (byte)game;
        raw[6] = slot;
        raw[7] = entry.File.MessageSpeed;
        raw[8] = (byte)entry.File.Name.Length;
        Encoding.ASCII.GetBytes(entry.File.Name, raw.AsSpan(9, StartupFile.NameCapacity));
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(NameEnd, sizeof(int)), progress.Length);
        progress.CopyTo(raw.AsSpan(HeaderBytes));
        SHA256.HashData(raw.AsSpan(0, protectedSize), raw.AsSpan(protectedSize));
        return raw;
    }

    private static byte[]? ReadBounded(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length is < NameEnd or > HeaderBytes + MaximumProgressBytes + DigestBytes)
                throw new InvalidDataException("This save has an invalid size.");
            var raw = new byte[(int)stream.Length];
            stream.ReadExactly(raw);
            return raw;
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static string TransferPath(string path)
    {
        if (!string.Equals(Path.GetExtension(path), TransferExtension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Choose a rewrite save ({TransferExtension}).");
        return Path.GetFullPath(path);
    }

    private string PathForSlot(int slot)
    {
        if ((uint)slot >= FileSelection.Slots)
            throw new ArgumentOutOfRangeException(nameof(slot));
        return Path.Combine(_directory, $"{game.ToString().ToLowerInvariant()}-slot-{slot + 1}.orfs");
    }

    private void WriteSlot(int slot, SlotContents entry, bool overwrite)
        => WriteAtomically(PathForSlot(slot), Encode(entry, (byte)slot), overwrite);

    private static void WriteAtomically(string path, ReadOnlySpan<byte> data, bool overwrite)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + $".{Guid.NewGuid():N}.tmp";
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
