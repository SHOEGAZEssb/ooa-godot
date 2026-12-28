using System.Text;
using System.Threading;

namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateGameContentBoundaries()
    {
        foreach (string root in new[] { string.Empty, "res://assets/oracle/unknown/" })
        {
            var menu = new MainMenuScreen { AssetRoot = root };
            try
            {
                bool rejected = false;
                try { _ = menu.Game; }
                catch (ArgumentException) { rejected = true; }
                FailIf(!rejected, "A menu without a supported game pack must not default to Ages.");
            }
            finally { menu.Free(); }
        }

        FailIf(OracleAssetPack.RootFor("res://assets/oracle/ages/menu/a.tsv") != AgesGameContent.AssetRoot ||
            OracleAssetPack.RootFor("res://assets/oracle/seasons/preview/din_oam.tsv") != SeasonsGameContent.AssetRoot,
            "Generated asset lookup did not retain the game's manifest scope.");
        foreach (string invalid in new[] { "res://assets/oracle/unscoped.tsv", "res://assets/oracle/ages/../seasons/a.tsv" })
        {
            bool rejected = false;
            try { _ = OracleAssetPack.RootFor(invalid); }
            catch (ArgumentException) { rejected = true; }
            FailIf(!rejected, $"Generated asset boundary accepted '{invalid}'.");
        }

        foreach (string root in new[] { AgesGameContent.AssetRoot, SeasonsGameContent.AssetRoot })
        {
            var expected = new SortedSet<string>(StringComparer.Ordinal);
            GatherImages(root);
            using var canceled = new CancellationTokenSource();
            canceled.Cancel();
            CheckCanceled();
            string[] first = OracleAssetCache.Preload(root, CancellationToken.None);
            FailIf(first.Length == 0 || !first.SequenceEqual(expected),
                $"{root} preload omitted, duplicated, reordered or crossed the image pack.");
            string[] warm = OracleAssetCache.Preload(root, CancellationToken.None);
            FailIf(ReferenceEquals(first, warm) || !warm.SequenceEqual(expected),
                $"{root} warm preload must return an independent, complete list.");
            first[0] = string.Empty;
            warm[^1] = string.Empty;
            FailIf(!OracleAssetCache.Preload(root, CancellationToken.None).SequenceEqual(expected),
                $"{root} caller must not mutate the cached image list.");
            CheckCanceled();

            void CheckCanceled()
            {
                bool rejected = false;
                try { _ = OracleAssetCache.Preload(root, canceled.Token); }
                catch (OperationCanceledException) { rejected = true; }
                FailIf(!rejected, $"{root} preload ignored cancellation.");
            }
            void GatherImages(string path)
            {
                using var directory = DirAccess.Open(path) ?? throw new InvalidOperationException(path);
                foreach (string file in directory.GetFiles())
                {
                    string image = file.EndsWith(".import", StringComparison.Ordinal) ? file[..^7] :
                        file.EndsWith(".remap", StringComparison.Ordinal) ? file[..^6] : file;
                    if (image.EndsWith(".png", StringComparison.Ordinal)) expected.Add(path + image);
                }
                foreach (string child in directory.GetDirectories()) GatherImages(path + child + "/");
            }
        }
        FailIf(GeneratedTableManifest.EntryCount(AgesGameContent.AssetRoot) == 0 ||
            GeneratedTableManifest.EntryCount(SeasonsGameContent.AssetRoot) < 18,
            "Seasons opening tables must retain their own game-pack manifest.");
        var oam = GeneratedTable.Load(SeasonsGameContent.PreviewRoot + "din_oam.tsv",
            new GeneratedTableSchema("Din source OAM", GeneratedTableKeySemantics.Ordered,
                ["y", "x", "tile", "flags"], headerRequired: true));
        // code/seasons/cutscenes/introCutscenes.s: seasonsOamData_03_7397.
        FailIf(oam.Rows.Count != 0x24, "Din's source close-up must retain $24 OAM sprites.");

        var dialogue = new DialogueBox { AssetRoot = AgesGameContent.AssetRoot };
        try
        {
            dialogue.PrepareResources(AgesGameContent.AssetRoot);
            bool rejected = false;
            try { dialogue.PrepareResources(SeasonsGameContent.AssetRoot); }
            catch (InvalidOperationException) { rejected = true; }
            FailIf(!rejected, "Prepared dialogue reused Ages textures for another game pack.");
        }
        finally { dialogue.Free(); }

        FailIf(OracleSaveStore.PathForSlot(0, OracleGame.Ages) != "user://oracle_of_ages.sav" ||
            OracleSaveStore.PathForSlot(1, OracleGame.Ages) != "user://oracle_of_ages_2.sav" ||
            OracleSaveStore.PathForSlot(2, OracleGame.Ages) != "user://oracle_of_ages_3.sav",
            "Separating Ages bindings changed existing save locations.");
        byte[] save = OracleSaveData.CreateStandardGame(OracleGame.Ages).Serialize();
        FailIf(save.Length != 0x550 || Encoding.ASCII.GetString(save, 2, 8) != "Z21216-0" ||
            !OracleSaveData.TryDeserialize(save, OracleGame.Ages, out _),
            "Separating Ages bindings changed the original save image/signature.");
        var empty = new OracleRuntimeState(OracleGame.Ages);
        var ages = OracleRuntimeState.CreateInitialized(OracleGame.Ages);
        FailIf(empty.ReadWramByte(0xcc4d) != 0 || empty.ReadWramByte(0xcc4e) != 0 ||
            ages.ReadWramByte(0xcc4d) != 0xf0 || ages.ReadWramByte(0xcc4e) != 0xff,
            "Ages seed-tree initialization leaked into the shared memory mechanism or lost its source bytes.");
        var seasons = OracleRuntimeState.CreateInitialized(OracleGame.Seasons);
        seasons.SetField("wDisabledObjects", 0x81);
        bool rejectedSnapshot = false;
        try { seasons.RestoreState(ages.CaptureState()); }
        catch (ArgumentException) { rejectedSnapshot = true; }
        FailIf(!rejectedSnapshot || seasons.ReadWramByte(0xcca4) != 0x81,
            "A runtime snapshot from another game must be rejected before changing live WRAM.");
        FailIf(ReferenceEquals(TreasureDatabase.For(AgesGameContent.AssetRoot), TreasureDatabase.For(SeasonsGameContent.AssetRoot)),
            "Immutable source caches must be scoped to their game pack.");
    }
}
