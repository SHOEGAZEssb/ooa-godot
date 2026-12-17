using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using Oracles.Importer;

namespace Oracles;

/// <summary>Builds a verified data-only ZIP. A release contract ends after the typed bindings.</summary>
internal sealed class OfflineImport
{
    internal const int RomBytes = 0x100000;
    internal const string Signature = "Oracles/4";
    private const int MaxPackBytes = 64 * 1024 * 1024;
    private const string AgesHash = "0B56B78A9E45452E98C33EDD111234931F1E034DC097F6F23082EB8DB6055474";
    private const string SeasonsHash = "862A51368FB30539279D336B3FE193B43876D2CB15C87A36F5DA517804AB3971";
    private const string SeasonsBuildHash = "DB45C29F56AB7F15D5B41A46DCB4C91976B9BA4707343EF154D5349E7D5D865B";
    private readonly int _size;
    private readonly byte[] _digest;
    private readonly NativeAssetIndex _index;

    internal OfflineImport(byte[] contract)
    {
        using var header = new BinaryReader(new MemoryStream(contract));
        if (header.ReadString() != Signature)
            throw new InvalidDataException("This import file needs a different engine version.");
        _size = header.ReadInt32();
        _digest = header.ReadBytes(SHA256.HashSizeInBytes);
        _index = NativeAssetIndex.Read(header);
        if (_size is <= 0 or > MaxPackBytes || _digest.Length != SHA256.HashSizeInBytes ||
            header.BaseStream.Position != contract.Length)
            throw new InvalidDataException("Incomplete import file.");
    }

    internal static OracleGame Identify(ReadOnlySpan<byte> rom)
    {
        if (rom.Length != RomBytes)
            throw new InvalidDataException("Choose an uncompressed 1 MiB ROM.");
        return Convert.ToHexString(SHA256.HashData(rom)) switch
        {
            AgesHash => OracleGame.Ages,
            SeasonsHash or SeasonsBuildHash => OracleGame.Seasons,
            _ => throw new InvalidDataException("Unsupported or damaged ROM. Use the US version.")
        };
    }

    internal static byte[] Dictionary(byte[] ages, byte[] seasons)
    {
        if (Identify(ages) != OracleGame.Ages || Identify(seasons) != OracleGame.Seasons)
            throw new InvalidDataException("Select one ROM for each game.");
        byte[] source = [.. ages, .. seasons];
        Span<byte> second = source.AsSpan(RomBytes);
        if (Convert.ToHexString(SHA256.HashData(second)) == SeasonsHash)
        {
            // the pinned assembler zero-fills unused bank tails. $1c has a partial gap.
            ReadOnlySpan<int> starts = [
                0x07e89, 0x0b5bb, 0x0fdd7, 0x13e03, 0x17e2d, 0x1b7d4, 0x1f8f0, 0x23fc0,
                0x27f4e, 0x2bbe9, 0x2ff6d, 0x33ea0, 0x37b72, 0x3bee3, 0x3ff9d, 0x43bee,
                0x47eb0, 0x4bc7f, 0x4fbd2, 0x52fc9, 0x5792d, 0x5ba06, 0x5ff2a, 0x63e6c,
                0x676d1, 0x6b0e0, 0x6fc40, 0xe3e58, 0xff14b];
            const int bankBytes = 0x4000;
            foreach (int start in starts)
                second.Slice(start, bankBytes - start % bankBytes).Clear();
            second[0x719c0..0x71c00].Clear();
            // recompute the Game Boy global checksum after padding normalization.
            const int checksum = 0x14e;
            second.Slice(checksum, sizeof(ushort)).Clear();
            int sum = 0;
            foreach (byte value in second) sum += value;
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(second[checksum..], (ushort)sum);
            if (Convert.ToHexString(SHA256.HashData(second)) != SeasonsBuildHash)
                throw new InvalidDataException("Seasons bank padding did not match the reference.");
        }
        return source;
    }

    internal bool Verify(Stream archive) =>
        archive.Length == _size && SHA256.HashData(archive).AsSpan().SequenceEqual(_digest);

    internal byte[] Decode(byte[] ages, byte[] seasons, CancellationToken cancellation)
    {
        byte[] rom = Dictionary(ages, seasons);
        var files = NativeRomAssets.Extract(rom, _index, cancellation);
        AddManifests(files);
        byte[] pack = Pack(files, cancellation);
        if (pack.Length != _size || !SHA256.HashData(pack).AsSpan().SequenceEqual(_digest))
            throw new InvalidDataException("Content verification failed. Check the application files.");
        return pack;
    }

    internal const string TableManifest = "generated_tables.manifest.tsv";
    internal const string ManifestHeader = "# manifest-version\t1\n# path\tschema-version\trecord-count\tsha256\n";

    internal static string ManifestRow(string relative, byte[] bytes)
    {
        int count = 0;
        foreach (var line in System.Text.Encoding.UTF8.GetString(bytes).AsSpan().EnumerateLines())
            if (!line.IsWhiteSpace() && line[0] != '#') count++;
        return $"{relative}\t1\t{count}\t{Convert.ToHexStringLower(SHA256.HashData(bytes))}\n";
    }

    internal static void AddManifests(Dictionary<string, byte[]> files)
    {
        foreach (string prefix in new[] { "ages/", "common/", "seasons/" })
        {
            var manifest = new System.Text.StringBuilder(ManifestHeader);
            foreach (string path in files.Keys.Where(path => path.StartsWith(prefix, StringComparison.Ordinal) &&
                path.EndsWith(".tsv", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
                manifest.Append(ManifestRow(path[prefix.Length..], files[path]));
            files.Add(prefix + TableManifest, System.Text.Encoding.UTF8.GetBytes(manifest.ToString()));
        }
    }

    internal static byte[] Pack(Dictionary<string, byte[]> files, CancellationToken token)
    {
        using var pack = new MemoryStream();
        using (var zip = new ZipArchive(pack, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (string path in files.Keys.Order(StringComparer.Ordinal))
            {
                token.ThrowIfCancellationRequested();
                if (path.Split('/')[0] is not ("ages" or "common" or "seasons") ||
                    Path.GetExtension(path) is not (".bin" or ".tsv" or ".png" or ".2bpp") ||
                    path.Contains("..") || path.Contains(':') || path.Contains('\\'))
                    throw new InvalidDataException($"Unexpected pack entry: {path}");
                var entry = zip.CreateEntry("assets/oracle/" + path, CompressionLevel.NoCompression);
                entry.LastWriteTime = DateTimeOffset.UnixEpoch.AddYears(10);
                entry.ExternalAttributes = 0;
                using var target = entry.Open();
                target.Write(files[path]);
            }
        }
        // normalize the ZIP central directory's host OS byte across desktop and Android.
        const int endRecordSize = 22, directoryOffset = 16, fixedEntrySize = 46, nameLength = 28;
        byte[] bytes = pack.ToArray();
        int cursor = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(bytes.Length - endRecordSize + directoryOffset));
        for (int i = 0; i < files.Count; i++)
        {
            bytes[cursor + 5] = 0;
            cursor += fixedEntrySize + BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(cursor + nameLength));
        }
        return bytes;
    }
}
