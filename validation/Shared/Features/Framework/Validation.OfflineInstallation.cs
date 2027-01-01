using System.IO;
using System.IO.Compression;
using System.Threading;

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateOfflineInstallation()
    {
        byte[] ages = ValidationRom.LoadCleanUs(OracleGame.Ages).ToArray();
        byte[] seasons = ValidationRom.LoadCleanUs(OracleGame.Seasons).ToArray();
        byte[] contract = Godot.FileAccess.GetFileAsBytes("res://assets/offline.contract");
        var importer = new OfflineImport(contract);
        CheckRomOperands();
        Reject(() => new OfflineImport([.. contract, 0]));
        // the overworld branch uses a different ld a,n in each supported US image.
        FailIf(ages[0x4453f] != 0x3e || seasons[0x40597] != 0x3e ||
            DungeonSwitchDatabase.For(AgesGameContent.AssetRoot).OverworldSwitchOnTile != ages[0x44540] ||
            DungeonSwitchDatabase.For(SeasonsGameContent.AssetRoot).OverworldSwitchOnTile != seasons[0x40598],
            "PART $05 switched overworld tile did not come from the selected ROM.");
        var agesDoors = DungeonPuzzleDatabase.For(AgesGameContent.AssetRoot);
        var seasonsDoors = DungeonPuzzleDatabase.For(SeasonsGameContent.AssetRoot);
        FailIf(!ReferenceEquals(agesDoors, DungeonPuzzleDatabase.For(AgesGameContent.AssetRoot)) ||
            !ReferenceEquals(seasonsDoors, DungeonPuzzleDatabase.For(SeasonsGameContent.AssetRoot)) ||
            ReferenceEquals(agesDoors, seasonsDoors), "Puzzle data must share one immutable owner per imported pack.");
        foreach (var doors in new[] { agesDoors, seasonsDoors })
        {
            foreach (int subid in new[] { 0, 0x0c, 0x0d, 0x0e, 0x0f })
            {
                string script = subid == 0 ? "doorOpenerScript" : "doorController_minecartDoor_" + (subid switch
                { 0x0c => "up", 0x0d => "right", 0x0e => "down", _ => "left" });
                int expected = doors.ShutterCommands.First(command => command.Source.Script == script).Source.CommandIndex;
                FailIf(doors.MinecartShutterEntry(subid) != expected || doors.MinecartShutterEntry(subid) != expected,
                    "Cached physical door program entry must use the exact first imported command.");
            }
        }
        FailIf(agesDoors.DoorRadiusY(0x16) != ages[0x307a9] ||
            seasonsDoors.DoorRadiusY(0x15) != seasons[0x2c789],
            "INTERAC $1e torch profile differs from its native script.");
        try
        {
            _ = seasonsDoors.DoorRadiusY(0x16);
            FailIf(true, "Seasons accepted an Ages-only door profile.");
        }
        catch (KeyNotFoundException) { }
        byte[] damaged = (byte[])ages.Clone();
        damaged[^1] ^= 1;
        Reject(() => OfflineImport.Identify(damaged));
        Reject(() => OfflineImport.Identify(ages.AsSpan(1)));
        Reject(() => OfflineImport.Dictionary(ages, ages));
        Reject(() => OfflineImport.Dictionary(seasons, ages));

        DirectoryInfo temp = Directory.CreateTempSubdirectory("oracles-setup-");
        try
        {
            string directory = Path.Combine(temp.FullName, "content");
            string save = Path.Combine(temp.FullName, "oracle_of_ages.sav");
            File.WriteAllText(save, "unchanged");
            var installation = new ContentInstallation(directory, importer);
            FailIf(installation.FindVerified() is not null, "A fresh installation skipped setup.");
            string path;
            var culture = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                var local = (System.Globalization.CultureInfo)culture.Clone();
                local.NumberFormat.NegativeSign = "−";
                System.Globalization.CultureInfo.CurrentCulture = local;
                path = installation.Install("ages.gbc", ages, "seasons.gbc", seasons, false, default);
                FailIf(System.Globalization.CultureInfo.CurrentCulture != local, "Setup changed the caller's locale.");
            }
            finally { System.Globalization.CultureInfo.CurrentCulture = culture; }
            FailIf(installation.FindVerified() != path || installation.KeepsCopies ||
                installation.Input(OracleGame.Seasons) != "seasons.gbc" ||
                Directory.GetFiles(directory, "*.gbc").Length != 0, "Default import retained a ROM or lost its path.");
            CheckEntries(path);
            try
            {
                installation.Install("ages.gbc", ages, "seasons.gbc", seasons, true, new CancellationToken(true));
                FailIf(true, "Canceled import activated.");
            }
            catch (OperationCanceledException) { }
            FailIf(installation.FindVerified() != path, "Cancellation changed the active pack.");

            var next = new ContentInstallation(directory, importer);
            FailIf(next.FindVerified() != path, "Relaunch required access to the original files.");
            using (var stream = File.OpenWrite(path)) stream.WriteByte(0);
            FailIf(next.FindVerified() is not null, "A damaged ZIP passed verification.");
            path = next.Install("ages.gbc", ages, "seasons.gbc", seasons, true, default);
            FailIf(installation.FindVerified() != path || !installation.KeepsCopies,
                "The repaired installation or copy preference was lost.");
            string first = installation.Input(OracleGame.Ages)!;
            string second = installation.Input(OracleGame.Seasons)!;
            FailIf(!File.ReadAllBytes(first).AsSpan().SequenceEqual(ages) ||
                !File.ReadAllBytes(second).AsSpan().SequenceEqual(seasons), "Private copies changed input bytes.");
            byte[] changed = (byte[])contract.Clone();
            changed[OfflineImport.Signature.Length + 1 + sizeof(int)] ^= 1;
            var update = new ContentInstallation(directory, new OfflineImport(changed));
            FailIf(update.FindVerified() is not null || update.Input(OracleGame.Ages) != first,
                "An incompatible update reused stale content or forgot its inputs.");
            Reject(() => update.Install(first, ages, second, seasons, false, default));
            FailIf(installation.FindVerified() != path, "Failed update replaced the working installation.");
            installation.Install(first, ages, second, seasons, false, default);
            FailIf(File.Exists(first) || File.Exists(second) || installation.Input(OracleGame.Ages) is not null ||
                File.ReadAllText(save) != "unchanged", "Removing copies retained inputs or changed save data.");

            string manifest = Path.Combine(directory, "active.json");
            string other = Path.Combine(directory, "personal.Ages.gbc");
            File.WriteAllText(other, "unrelated");
            foreach (bool missing in new[] { true, false })
            {
                installation.Install("ages.gbc", ages, "seasons.gbc", seasons, true, default);
                first = installation.Input(OracleGame.Ages)!;
                second = installation.Input(OracleGame.Seasons)!;
                if (missing) File.Delete(manifest);
                else File.WriteAllText(manifest, "{");
                installation = new ContentInstallation(directory, importer);
                FailIf(installation.FindVerified() is not null, "Invalid manifest bypassed setup.");
                Reject(() => installation.Install(first, damaged, second, seasons, false, default));
                FailIf(!File.Exists(first) || !File.Exists(second), "Failed repair deleted private copies.");
                path = installation.Install(first, ages, "seasons.gbc", seasons, false, default);
                FailIf(installation.FindVerified() != path || File.Exists(first) || File.Exists(second) ||
                    installation.Input(OracleGame.Ages) is not null || installation.Input(OracleGame.Seasons) != "seasons.gbc" ||
                    File.ReadAllText(other) != "unrelated" || File.ReadAllText(save) != "unchanged",
                    "Manifest repair retained private inputs or changed unrelated files.");
            }
        }
        finally { temp.Delete(recursive: true); }

        void CheckRomOperands()
        {
            // change only the reader fixture after authentication. Production input validation
            // above the reader must still reject any modified cartridge.
            using var header = new BinaryReader(new MemoryStream(contract));
            _ = header.ReadString();
            _ = header.ReadInt32();
            _ = header.ReadBytes(System.Security.Cryptography.SHA256.HashSizeInBytes);
            var bindings = Importer.NativeAssetIndex.Read(header);
            var images = OfflineImport.Dictionary(ages, seasons);
            const int second = OfflineImport.RomBytes;
            images[0x2cae4] = 0x37; // interaction $ce, first offer's parameter
            images[second + 0x3f5a8] = 0x2a;
            images[0x3b40f] = 0x29; // first northward guard movement
            images[second + 0x50c6b] = 41; // ss_wait at the dam
            var extracted = Importer.NativeRomAssets.Extract(images, bindings, default);
            string Field(string path, int column) =>
                System.Text.Encoding.UTF8.GetString(extracted[path]).Split('\n')[1].Split('\t')[column];
            FailIf(Field("ages/objects/business_scrub_all_offers.tsv", 3) != "37" ||
                Field("seasons/objects/business_scrub_all_offers.tsv", 3) != "2a" ||
                Field("ages/objects/ambi_guard_movement_commands.tsv", 3) != "29" ||
                Field("seasons/objects/floodgate_commands.tsv", 2) != "41",
                "Offline setup did not read shop and script operands from the selected cartridge.");
        }

        static void Reject(Action action)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Accepted invalid offline import data.");
        }

        static void CheckEntries(string path)
        {
            string root = ProjectSettings.GlobalizePath(OracleAssetPack.Root);
            var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Where(file => !file.EndsWith(".import", StringComparison.Ordinal))
                .ToDictionary(file => "assets/oracle/" + Path.GetRelativePath(root, file).Replace('\\', '/'));
            using var zip = ZipFile.OpenRead(path);
            foreach (var entry in zip.Entries)
            {
                if (!files.Remove(entry.FullName, out string? original))
                    throw new InvalidDataException($"Unexpected offline entry {entry.FullName}.");
                using var input = entry.Open();
                using var bytes = new MemoryStream();
                input.CopyTo(bytes);
                byte[] expected = File.ReadAllBytes(original), actual = bytes.ToArray();
                if (entry.FullName.EndsWith("/metadata/enemy_oam_flags.tsv", StringComparison.Ordinal) &&
                    actual.AsSpan().Contains((byte)'\r'))
                    throw new InvalidDataException($"Expected LF line endings in {entry.FullName}.");
                if (entry.FullName.EndsWith(".png") || entry.FullName.EndsWith(".png.bin"))
                {
                    using var referenceImage = new Image();
                    using var image = new Image();
                    if (referenceImage.LoadPngFromBuffer(expected) != Error.Ok || image.LoadPngFromBuffer(actual) != Error.Ok ||
                        image.GetSize() != referenceImage.GetSize())
                        throw new InvalidDataException($"Invalid offline image at {entry.FullName}.");
                    referenceImage.Convert(Image.Format.Rgba8);
                    image.Convert(Image.Format.Rgba8);
                    expected = referenceImage.GetData();
                    actual = image.GetData();
                }
                if (!expected.AsSpan().SequenceEqual(actual))
                    throw new InvalidDataException($"Offline content mismatch at {entry.FullName}.");
            }
            if (files.Count > 0) throw new InvalidDataException($"Missing offline entry {files.Keys.First()}.");
        }
    }
}
