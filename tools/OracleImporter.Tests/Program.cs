using Oracles.Importer;
using System.Security.Cryptography;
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
    Oracles.Importer.Tests.NativeSelectorTests.Run(temporaryRoot);
    RunManifestTests(temporaryRoot);
    GeneratedGrayscalePngTests.Run(temporaryRoot);
    RunNativeAnimationCursorTests();
    RunFurnaceOperandTests();
    RunReferenceTests();
    RuntimeSourceSymbolTests.CheckGameAddresses(temporaryRoot);
    if (args is ["--verify-import-source", string source])
        foreach (string game in new[] { "ages", "seasons" })
        {
            // vanilla $4b checks four enemy slots even though it spawns parts.
            var code = NativeIndexCompiler.OpenSource(source, game)
                .Open("object_code/common/enemies/ballAndChainSoldier.s")
                .GetActiveLabelBlockNodes("ballAndChain_spawnSpikedBall")
                .Where(node => node.Kind == AssemblyNodeKind.Instruction)
                .Select(node => node.Name + " " + string.Join(',', node.Operands)).Take(5);
            Assert(code.SequenceEqual(["ld b,$04", "call checkBEnemySlotsAvailable", "ret nz",
                "ld b,PART_SPIKED_BALL", "call ecom_spawnProjectile"]), $"{game} $4b selected the wrong slot gate.");
        }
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

static void RunFurnaceOperandTests()
{
    // synthetic $53:$01 helpers separate the two spawns and revisit a tile out of order.
    static byte[] Read(string key, string hex) =>
        NativeRomAssets.FurnaceOperands(key, Convert.FromHexString(hex), setTile: 0x1234, playSound: 0x5678);

    Assert(Read("furnace-audience", "3E0BEA6ACC210BD03E5496EA6CCC2E0836032E093618")
        is [0x54, 0x03, 0x18], "Lost audience Y, direction or angle.");
    Assert(Read("furnace-explosion", "CDA73EC036042ECB36212ECD3675C9")
        is [0x21, 0x75], "Lost explosion Y/X.");
    Assert(Read("furnace-reward", "3E50CD02173E51CD0217CDC63AC036602C36522E4B36342E4D3656C9")
        is [0x34, 0x56], "Lost Hard Ore Y/X.");
    Assert(Read("furnace-set-tiles", "3E990E32CD34123E020E11CD34123E470E32CD34123E060E44CD34123E81C37856")
        is [0x32, 0x99, 0x11, 0x02, 0x32, 0x47, 0x44, 0x06, 0x81],
        "Changed the setTile sequence or trailing sound.");
    Assert(Read("furnace-reset-tiles", "3E100E41CD34123EFF0E22CD34123E670E15CD34123E890E10C33412")
        is [0x41, 0x10, 0x22, 0xff, 0x15, 0x67, 0x10, 0x89],
        "Changed the independent reset sequence or lost the final jump.");
    try { Read("furnace-reset-tiles", "3E100E41C37856"); }
    catch (InvalidDataException ex) when (ex.Message.Contains("furnace-reset-tiles")) { return; }
    throw new InvalidDataException("Accepted a jump to playSound as a setTile write.");
}

static void RunNativeAnimationCursorTests()
{
    // One introductory frame jumps backward into a distinct repeating
    // stream. Cursors must follow the actual ROM addresses, not frame index.
    var rom = new byte[0xc000];
    rom[0x8120] = 4;
    rom[0x8123] = 0xff; rom[0x8124] = 0xdc; // $4124 - $24 = $4100
    rom[0x8100] = 5;
    rom[0x8103] = 6;
    rom[0x8106] = 0xff; rom[0x8107] = 0xf9; // jump to $4100
    rom[0x8200] = 0x00; rom[0x8201] = 0x43; // OAM pointer $4300
    rom[0x8300] = 1;
    rom[0x8301] = 7; rom[0x8302] = 8; rom[0x8303] = 9; rom[0x8304] = 10;
    var animation = new NativeAnimation(0x8120, 0x8200, 2, 3, true, true);
    var cursors = new List<int>();
    string withCursors = animation.Decode(rom, cursors);
    Assert(withCursors == animation.Decode(rom) &&
        withCursors == "4@7,8,9,10|5@7,8,9,10|6@7,8,9,10~1",
        "Recording native cursors must not alter decoded rendering or loop metadata.");
    Assert(cursors.SequenceEqual([0x4123, 0x4103, 0x4106]),
        "Enemy native animation cursors must store the CPU address after each real three-byte frame, including a non-adjacent jump.");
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

static void RunReferenceTests()
{
    const int count = OfflineCompiler.ReferenceCount;
    byte[] digest = Convert.FromHexString(OfflineCompiler.ReferenceDigest);
    Assert(digest.Length == SHA256.HashSizeInBytes, "Expected a SHA-256 archive digest.");
    OfflineCompiler.RequireReference(count, digest);
    byte[] changed = digest.ToArray();
    changed[^1] ^= 1;
    foreach (var (files, hash) in new[] { (count - 1, digest), (count + 1, digest), (count, changed) })
    {
        try { OfflineCompiler.RequireReference(files, hash); }
        catch (InvalidDataException) { continue; }
        throw new InvalidDataException("A missing, extra or changed extraction passed the reference gate.");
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
        CutsceneStreamValidator.Validate(new Dictionary<string, byte[]>
        {
            ["common/cutscenes/script_command_vocabulary.tsv"] =
                Encoding.UTF8.GetBytes($"# schema\ntest\t-\t1\tTest\trequired\tnone\tnone\t{shape}\t-\t-\t-\t-\n"),
            ["commands.tsv"] = Encoding.UTF8.GetBytes(
                "# script\tlabel\tindex\tsource-line\topcode\tactor\targ0\targ1\tpayload-base64\n" +
                $"script\tlabel\t0\t10\ttest\tActor\t\t\t{value}")
        });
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
