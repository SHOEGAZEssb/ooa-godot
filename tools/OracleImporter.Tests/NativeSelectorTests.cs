namespace Oracles.Importer.Tests;

internal static class NativeSelectorTests
{
    internal static void Run(string root)
    {
        const string header = "# table\tcolumns\tseparator\tmessage-ids\tsource\n";
        const string schema = "talk/lines\tid text-base64 source\ttab\t";
        NativeSymbols.DialogueTable Read(string rows)
        {
            File.WriteAllText(Path.Combine(root, "dialogue.tsv"), header + rows);
            var symbols = new NativeSymbols();
            NativeIndexCompiler.BindDialogue(root, symbols);
            return symbols.Dialogue.Single();
        }

        var table = Read(schema + "01ff-0200,0001\ttext/game:TX_{id}\n" + schema + "ffff\ttext/end");
        if (table.Path != "talk/lines.tsv" || table.Header != "# id\ttext-base64\tsource" ||
            !table.Entries.SequenceEqual<(ushort, string)>([(0x01ff, "text/game:TX_01ff"), (0x0200, "text/game:TX_0200"),
                (0x0001, "text/game:TX_0001"), (0xffff, "text/end")]))
            throw new InvalidDataException("Dialogue ranges lost their original order, bounds or source.");
        foreach (string invalid in new[] { "0002-0001\ttext/test", "001\ttext/test", "0000\t-", "0000", "0000\ttext/test\textra" })
            Reject(() => Read(schema + invalid));

        const string columns = "# table\tgroup-room\torder\thandler\tcondition\n";
        var definitions = NativeSymbols.PlacementTables.Select(name =>
            $"{name}\t0a1\t1\t" + (name.EndsWith("_objects", StringComparison.Ordinal) || name == "shared_interactions"
                ? "test\talways" : "-\t-"));
        var lines = columns + string.Join('\n', definitions);
        NativeSymbols Placements(string rows)
        {
            File.WriteAllText(Path.Combine(root, "placements.tsv"), rows);
            var symbols = new NativeSymbols();
            symbols.Files["objects/ages/mainData.s"] = [new("group0Mapa1ObjectData", [10, 52])];
            NativeIndexCompiler.BindPlacements(root, symbols);
            return symbols;
        }

        var placement = Placements(lines).Files["placements/shared_interactions"].Single();
        if (placement.Label != "test/always" || placement.Lines.Single() != 52)
            throw new InvalidDataException("A placement lost its handler or used the wrong source instruction.");
        Reject(() => Placements(columns));
        Reject(() => Placements(lines.Replace("\t1\t", "\t2\t")));
        Reject(() => Placements(lines.Replace("0a1", "0a2")));
        Reject(() => Placements(lines.Replace("always", "")));
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Accepted invalid importer selectors.");
    }
}
