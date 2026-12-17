using Oracles.Importer;

namespace Oracles.Importer.Tests;

internal static class ImportWorkspaceTests
{
    public static void Run(string root)
    {
        var path = Path.Combine(root, "parallel.s");
        File.WriteAllText(path, ".ifdef ROM_AGES\n  .db $01\n.else\n  .db $02\n.endif\n");
        Parallel.ForEach(new[] { "ROM_AGES", "ROM_SEASONS" }, game =>
        {
            var repository = new AssemblySourceRepository(root, [game]);
            var rows = AssemblySourceQuery.Select(repository.Open(path), "DATA_DIRECTIVES", null, null)
                .Where(node => node.IsActive).ToArray();
            if (rows.Single().Operands.Single() != (game == "ROM_AGES" ? "$01" : "$02") ||
                rows.Single().LiteralBytes?.Single() != (game == "ROM_AGES" ? 1 : 2))
                throw new InvalidDataException("A configured node query leaked across games.");
            repository.AssertReadOnce();
        });

        var symbols = Path.Combine(root, "compiled.sym");
        File.WriteAllLines(symbols, ["01:4000 body", "02:4020 body", "00:c000 wFlag", "01:4000 Body"]);
        var table = ImportWorkspace.ReadSymbols(symbols);
        if (table["ambiguous:body"] is not 1 || table["bank:02:body"] is not 0x8020 ||
            table["Body"] is not 0x4000 || table["wFlag"] is not 0xc000)
            throw new InvalidDataException("Compiled labels lost case or bank identity.");

        // One literal followed by an extended backreference with distance one.
        foreach (int mode in new[] { 1, 3 })
        {
            byte[] data = mode == 1 ? [0x40, 0xab, 0, 15] : [0x40, 0xab, 0, 0, 15];
            byte[] tile = ImportGraphics.ExpandGraphics(data, 0, 1, mode);
            if (tile.Length != 16 || tile.Any(value => value != 0xab))
                throw new InvalidDataException($"Mode {mode} did not expand overlapping references.");
        }
        byte[] masked = ImportGraphics.ExpandGraphics([0xff, 0xfe, 0x23, 0x45], 0, 1, 2);
        if (masked[^1] != 0x45 || masked.Take(15).Any(value => value != 0x23))
            throw new InvalidDataException("Graphics common bytes were expanded in the wrong order.");
    }
}
