using Oracles.Importer;
using System.Text;

string temporaryRoot = Path.Combine(
    Path.GetTempPath(),
    $"ooa-importer-tests-{Guid.NewGuid():N}");
Directory.CreateDirectory(temporaryRoot);
try
{
    RunSourceModelTests(temporaryRoot);
    RunCutsceneStreamTests();
    Oracles.Importer.Tests.ImportWorkspaceTests.Run(temporaryRoot);
    Oracles.Importer.Tests.AssemblySourceRangeTests.Run(temporaryRoot);
    Oracles.Importer.Tests.ConfiguredLabelScopeTests.Run(temporaryRoot);
    Oracles.Importer.Tests.ImportCacheTests.Run(temporaryRoot);
    Oracles.Importer.Tests.NativePlacementRowsTests.Run(temporaryRoot);
    RunManifestTests(temporaryRoot);
    GeneratedGrayscalePngTests.Run(temporaryRoot);
    RunImporterBoundaryTests();
    RunBallAndChainSourceContractTests();
    RuntimeSourceSymbolTests.CheckGameAddresses(temporaryRoot);
    if (args is ["--verify-runtime-symbols", string disassemblyRoot])
        RuntimeSourceSymbolTests.Verify(Environment.CurrentDirectory, disassemblyRoot);
    Console.WriteLine("OracleImporter tests passed.");
}
finally
{
    string resolved = Path.GetFullPath(temporaryRoot);
    string temp = Path.GetFullPath(Path.GetTempPath());
    if (!resolved.StartsWith(temp, StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException($"Refusing to remove non-temporary test path: {resolved}");
    Directory.Delete(resolved, recursive: true);
}

static void RunSourceModelTests(string root)
{
    string sourcePath = Path.Combine(root, "fixture.s");
    string source =
        ".define ROM_AGES 1\r\n" +
        "rootLabel: ; root\r\n" +
        "  .db $01, \"semi;colon\" ; values\r\n" +
        "  /* $02 */ objectData $03 $04 ($05 + 1)\r\n" +
        "@local:\r\n" +
        "  ld a,$02\r\n" +
        "  objectData $03, ($04 + 1)\r\n" +
        "++\r\n" +
        ".ifdef REGION_JP\r\n" +
        "jpOnly: .db $ff\r\n" +
        ".else\r\n" +
        "usOnly: .dw $1234\r\n" +
        ".endif\r\n" +
        "@duplicate:\r\n" +
        "@duplicate:\r\n" +
        "ALIAS equ rootLabel\r\n" +
        "writeobjectbyte, Interaction.pressedAButton, $00\r\n";
    File.WriteAllText(sourcePath, source, new UTF8Encoding(false));

    var repository = new AssemblySourceRepository(
        root,
        new[] { "ROM_AGES", "REGION_US", "AGES_ENGINE", "BUILD_VANILLA", "ENABLE_US_BUGFIXES" });
    AssemblySourceFile file = repository.Open("fixture.s");
    Assert(ReferenceEquals(file, repository.Open(sourcePath)), "repository did not cache source");
    Assert(repository.PhysicalReadCount == 1, "source was physically read more than once");
    Assert(file.Lines.Count == 18, "CRLF line split changed");
    AssemblyNode commaMacro = file.Nodes.Single(node => node.Name == "writeobjectbyte");
    Assert(commaMacro.Kind == AssemblyNodeKind.MacroInvocation &&
        commaMacro.Operands.SequenceEqual(new[] { "Interaction.pressedAButton", "$00" }) &&
        commaMacro.Code == "writeobjectbyte, Interaction.pressedAButton, $00",
        "macro-name comma lost operands or original source text");
    Assert(AssemblySourceQuery.Select(file, "MACRO_INVOCATIONS", null, "writeobjectbyte")
        .Single().OperandText == "Interaction.pressedAButton, $00",
        "macro-name comma leaked into queried operand text");
    Assert(file.RequireUniqueLabel("rootLabel").Span.Start.Line == 2, "label span changed");
    Assert(file.GetLabels("@duplicate").Count == 2, "duplicate labels were discarded");
    Assert(file.GetDataDirectives("rootLabel").Count == 1, "global label block lost data");
    Assert(file.GetLabelBlockNodes("rootLabel").Any(
        node => node.Kind == AssemblyNodeKind.Instruction && node.Name == "ld"),
        "instruction was not indexed");
    Assert(file.GetLabelBlockNodes("rootLabel").Any(
        node => node.Kind == AssemblyNodeKind.MacroInvocation && node.Name == "objectData"),
        "macro invocation was not indexed");
    AssemblyNode db = file.GetDataDirectives("rootLabel")[0];
    Assert(db.Operands.Count == 2 && db.Operands[1] == "\"semi;colon\"",
        "quoted semicolon or operands were parsed incorrectly");
    AssemblyNode prefixedMacro = file.Nodes.Single(node =>
        node.Kind == AssemblyNodeKind.MacroInvocation &&
        node.Name == "objectData" &&
        node.Comment == "$02");
    Assert(
        prefixedMacro.Operands.SequenceEqual(
            new[] { "$03", "$04", "($05 + 1)" }),
        "comment-prefixed whitespace macro operands were not parsed");
    IReadOnlyList<AssemblyNodeQueryResult> macroQuery =
        AssemblySourceQuery.Select(
            file,
            "MACRO_INVOCATIONS",
            "rootLabel",
            "objectData");
    Assert(
        macroQuery.Count == 2 &&
        macroQuery[0].Path == "fixture.s" &&
        macroQuery[0].Line == 4 &&
        macroQuery[1].Operands.Count == 2,
        "structured macro query lost order, operands, or source spans");
    Assert(
        AssemblySourceQuery.Select(file, "LABELS")
            .Any(node => node.Name == "usOnly" && node.IsActive),
        "structured label query lost active-branch state");
    Assert(
        AssemblySourceQuery.Select(file, "LABELS")
            .Any(node => node.Name == "++"),
        "anonymous forward label was not represented as a label node");
    Assert(file.RequireUniqueLabel("jpOnly").IsActive == false,
        "configured JP branch should be inactive");
    Assert(file.RequireUniqueLabel("usOnly").IsActive,
        "configured US branch should be active");
    Assert(file.GetConstants("ALIAS").Single().Expression == "rootLabel",
        "constant alias was not retained");
    Assert(file.PositionAt(source.IndexOf("ld a", StringComparison.Ordinal)).Line == 6,
        "line-start offsets changed");
    repository.AssertReadOnce();

    string regionalPath = Path.Combine(root, "regional.s");
    File.WriteAllText(regionalPath,
        "mask:\n.ifndef ENABLE_US_BUGFIXES\n.dw %1001100000000000\n.else\n.dw %1001000000000000\n.endif\n",
        new UTF8Encoding(false));
    Assert(repository.Open(regionalPath).GetDataDirectives("mask").Single().Operands[0] == "%1001000000000000",
        "supported clean-US symbols selected the pre-US surfacing mask");

    bool escaped = false;
    try
    {
        repository.Open(Path.Combine(root, "..", "outside.s"));
    }
    catch (AssemblySourceException exception)
    {
        escaped = exception.Message.Contains("outside", StringComparison.OrdinalIgnoreCase);
    }
    Assert(escaped, "repository accepted a path outside its root");

    string unknownPath = Path.Combine(root, "unknown.s");
    string carpenterPath = Path.Combine(root, "carpenter.s");
    File.WriteAllText(carpenterPath,
        "carpenter:\n  checkabutton\n@hasntReturnedToBossYet\n  showtextlowindex <TX_230c\nnext:\n",
        new UTF8Encoding(false));
    AssemblySourceFile carpenter = repository.Open(carpenterPath);
    Assert(carpenter.RequireUniqueLabel("@hasntReturnedToBossYet").IsLocal &&
        carpenter.GetLabelBlockNodes("carpenter").Count(node => node.Kind == AssemblyNodeKind.MacroInvocation) == 2 &&
        carpenter.GetLabelBlockNodes("@hasntReturnedToBossYet").Single().Name == "showtextlowindex",
        "colonless carpenter local label lost its source scope or became a script opcode");
    File.WriteAllText(unknownPath, "#odd syntax\n", new UTF8Encoding(false));
    AssemblySourceFile unknown = repository.Open(unknownPath);
    Assert(unknown.Nodes[0].Kind == AssemblyNodeKind.Unrecognized,
        "unrecognized syntax was discarded");

    string malformedPath = Path.Combine(root, "malformed.s");
    File.WriteAllText(malformedPath, ".else\n", new UTF8Encoding(false));
    bool sourceAware = false;
    try
    {
        repository.Open(malformedPath);
    }
    catch (AssemblySourceException exception)
    {
        sourceAware = exception.Message.Contains(
            "malformed.s:1:1",
            StringComparison.Ordinal);
    }
    Assert(sourceAware, "malformed conditional did not report path, line, and column");
}

static void RunManifestTests(string root)
{
    string assets = Path.Combine(root, "assets");
    Directory.CreateDirectory(assets);
    File.WriteAllBytes(Path.Combine(assets, "one.bin"), new byte[] { 1, 2, 3 });
    File.WriteAllText(
        Path.Combine(assets, "two.tsv"),
        "# header\nalpha\t1\nalpha\t2\nbeta\t3\n",
        new UTF8Encoding(false));
    File.WriteAllText(Path.Combine(assets, "ignored.import"), "volatile");

    GeneratedAssetManifest expected = GeneratedAssetManifest.Capture(assets);
    Assert(expected.Entries.Count == 2, "manifest included Godot .import metadata");
    GeneratedAssetEntry table = expected.Entries.Single(entry => entry.Path == "two.tsv");
    Assert(table.RecordCount == 3, "manifest record count changed");
    expected.AssertEquivalent(GeneratedAssetManifest.Capture(assets));
    string manifestPath = Path.Combine(root, "manifest.tsv");
    expected.WriteTsv(manifestPath);
    byte[] manifestBytes = File.ReadAllBytes(manifestPath);
    Assert(!manifestBytes.Contains((byte)'\r') && manifestBytes[^1] == '\n' && manifestBytes[0] == '#',
        "manifest must use LF newlines and UTF-8 without BOM on every platform");

    File.AppendAllText(Path.Combine(assets, "two.tsv"), "gamma\t4\n");
    bool rejected = false;
    try
    {
        expected.AssertEquivalent(GeneratedAssetManifest.Capture(assets));
    }
    catch (InvalidDataException exception)
    {
        rejected = exception.Message.Contains("two.tsv", StringComparison.Ordinal);
    }
    Assert(rejected, "manifest comparison accepted modified output");

    Directory.CreateDirectory(Path.Combine(assets, "a"));
    File.WriteAllBytes(Path.Combine(assets, "a", "z.bin"), new byte[] { 1 });
    File.WriteAllBytes(Path.Combine(assets, "a.tsv"), new byte[] { 2 });
    Assert(GeneratedAssetManifest.Capture(assets).Entries.Take(2).Select(entry => entry.Path)
        .SequenceEqual(new[] { "a.tsv", "a/z.bin" }),
        "manifest paths must sort ordinally after normalizing separators");
}

static void RunImporterBoundaryTests()
{
    string repositoryRoot = Environment.CurrentDirectory;
    string importerRoot = Path.Combine(repositoryRoot, "tools", "import_oracles");
    if (!Directory.Exists(importerRoot))
        return;

    string[] stagePaths = Directory.GetFiles(
        importerRoot,
        "*.ps1",
        SearchOption.AllDirectories);
    Assert(stagePaths.Any(path => Path.GetFileName(path) == "Import-EnemyData.ps1"),
        "importer boundary scan omitted the game-specific stage directories");
    foreach (string path in stagePaths)
    {
        string source = File.ReadAllText(path);
        Assert(!source.Contains("Get-Content", StringComparison.OrdinalIgnoreCase),
            $"{Path.GetFileName(path)} bypasses the import source repository with Get-Content");
        string fileName = Path.GetFileName(path);
        if (fileName.Equals(
                "Initialize-Import.ps1",
                StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals(
                "Write-GeneratedTableManifest.ps1",
                StringComparison.OrdinalIgnoreCase))
        {
            continue;
        }
        Assert(!source.Contains("ReadAllText", StringComparison.OrdinalIgnoreCase) &&
            !source.Contains("ReadAllLines", StringComparison.OrdinalIgnoreCase),
            $"{Path.GetFileName(path)} performs direct file reads");
    }

    string hostSource = File.ReadAllText(Path.Combine(
        repositoryRoot,
        "tools",
        "OracleImporter",
        "AssemblySourceRepository.cs"));
    Assert(hostSource.Contains("File.ReadAllText(fullPath)", StringComparison.Ordinal),
        "assembly source repository no longer owns its single physical read");
}

static void RunBallAndChainSourceContractTests()
{
    string stage = Path.Combine(Environment.CurrentDirectory,
        "tools", "import_oracles", "Ages", "Import-EnemyData.ps1");
    string pattern = File.ReadLines(stage).Single(line =>
        line.TrimStart().StartsWith("'ballAndChain_spawnSpikedBall:", StringComparison.Ordinal))
        .Trim().Trim('\'');
    var contract = new System.Text.RegularExpressions.Regex(pattern,
        System.Text.RegularExpressions.RegexOptions.Singleline);
    // aa4cb96 (CI source): the clean US game checks enemy slots for four parts.
    const string vanilla = "ballAndChain_spawnSpikedBall:\n" +
        "ld b,$04\ncall checkBEnemySlotsAvailable\nret nz\n" +
        "ld b,PART_SPIKED_BALL\ncall ecom_spawnProjectile\n" +
        "ld c,h\nld e,$01\n@nextChain:\ncall getFreePartSlot\n" +
        "ld (hl),b\ninc l\nld (hl),e\nld l,Part.relatedObj1\n" +
        "ld a,Part.start\nldi (hl),a\nld (hl),c\ninc e\nld a,e\ncp $04\n";
    const string originalCall = "call checkBEnemySlotsAvailable";
    string conditional = vanilla.Replace(originalCall,
        ".ifdef ENABLE_BUGFIXES\ncall checkBPartSlotsAvailable\n.else\n" +
        originalCall + "\n.endif", StringComparison.Ordinal);
    foreach (string source in new[] { vanilla, conditional })
    {
        Assert(contract.IsMatch(source), "Ball & Chain Soldier $4b rejected vanilla source");
        Assert(!contract.IsMatch(source.Replace(originalCall, "call checkBPartSlotsAvailable",
            StringComparison.Ordinal)), "Ball & Chain Soldier $4b accepted the fixed slot gate");
        Assert(!contract.IsMatch(source.Replace("ld b,$04", "ld b,$03", StringComparison.Ordinal)),
            "Ball & Chain Soldier $4b accepted the wrong slot count");
    }
}

static void Assert(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

static void RunCutsceneStreamTests()
{
    static void Check(string shape, string value)
    {
        var schema = new { ActorShape = "required", Arg0Shape = "none", Arg1Shape = "none", PayloadShape = shape };
        var rows = new[] { "# header", $"script\tlabel\t0\t10\ttest\tActor\t\t\t{value}" };
        CutsceneStreamValidator.Validate(System.Text.Json.JsonSerializer.Serialize(new
        {
            Header = rows[0], Schemas = new { test = schema }, Tables = new[] { new { Path = "commands.tsv", Rows = rows } }
        }));
    }
    Check("text-variants", "YQBi");
    foreach (var (shape, value) in new[] { ("TEXT-VARIANTS", "YQBi"), ("text-variants", "YQ=="), ("optional", "/w=="), ("none", "?") })
    {
        try { Check(shape, value); }
        catch (InvalidDataException ex) when (ex.Message.Contains("commands.tsv:2:") && ex.Message.Contains("'test'"))
        {
            continue;
        }
        throw new InvalidDataException($"Cutscene validation accepted {shape} payload '{value}'.");
    }
}
