namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    private static void BindGoronEntries(NativeSymbols bindings)
    {
        var commands = bindings.Scripts.Single(s => s.Path == "cutscenes/goron_cave_commands.tsv").Sites;
        foreach (string label in new[]
        {
            "goron_subid00Script", "goron_subid01Script",
            "goron_subid03Script", "goronDanceScript_failedRound",
            "goronDanceScript_givePrize", "goron_subid04Script",
            "goron_subid05Script_A", "goron_subid05Script_B",
            "goron_subid06Script_A", "goron_subid06Script_B",
            "goron_subid07Script", "goron_subid08Script",
            "goron_subid0aScript", "goron_subid0cScript",
            "goron_subid0dScript", "goron_subid0eScript",
            "goron_subid10Script", "goronElderScript_subid00_body",
            "goronElderScript_subid01_body", "shootingGalleryScript_goronNpc",
            "shootingGalleryScript_goronElderNpc", "shootingGalleryScript_goronNpc_gameDone",
            "shootingGalleryScript_goronElderNpc_gameDone", "shootingGalleryScript_goronNpc@tryAgain",
            "shootingGalleryScript_goronElderNpc@beginGame", "goron_subid09Script_A",
            "goron_subid09Script_B", "goron_subid0bScript",
            "troySubid0Script"
        })
        {
            int index = commands.FindIndex(site => (site.Label.StartsWith('@') ? site.Program + site.Label : site.Label) == label);
            if (index < 0) throw new InvalidDataException($"Missing Goron entry {label}.");
            bindings.GoronEntries.Add((label, index));
        }
    }

    private static void BindEnemyHandlers(string game, AssemblySourceRepository repository, NativeSymbols bindings)
    {
        var constants = new Dictionary<byte, (string Name, bool Common)>();
        foreach (string scope in new[] { "common", game })
        foreach (var node in repository.Open($"constants/{scope}/enemies.s").Nodes)
            if (node.IsActive && node.Kind == AssemblyNodeKind.Constant && node.Name.StartsWith("ENEMY_", StringComparison.Ordinal))
                constants.Add(Convert.ToByte(node.Operands.Single().TrimStart('$'), 16), (node.Name, scope == "common"));
        var targets = repository.Open("data/enemyCodeTable.s").Nodes
            .Where(n => n.IsActive && n.Kind == AssemblyNodeKind.Data && n.EnclosingGlobalLabel == "enemyCodeTable")
            .SelectMany(n => n.Operands).ToArray();

        // the port owns handler registration, including the supported subids.
        var handlers = new SortedDictionary<byte, List<(byte Sub, string Handler)>>();
        void Register(byte id, string handler, params byte[] subs)
        {
            if (!handlers.TryGetValue(id, out var variants)) handlers.Add(id, variants = []);
            foreach (byte sub in subs.Length == 0 ? [0] : subs) variants.Add((sub, handler));
        }
        Register(0x08, "river-zora");
        Register(0x0a, "boomerang-moblin");
        Register(0x0b, "leever", 0x00, 0x01);
        Register(0x0d, "lynel", 0x00, 0x01);
        Register(0x13, "spark");
        Register(0x14, "spiked-beetle");
        Register(0x16, "beamos");
        Register(0x17, "ghini", 0x00, 0x01, 0x02);
        Register(0x18, "buzzblob");
        Register(0x19, "whisp");
        Register(0x1a, "sand-crab");
        Register(0x1b, "spiny-beetle", 0x00, 0x01, 0x03);
        Register(0x22, "arrow-moblin", 0x00, 0x01);
        Register(0x23, "pols-voice");
        if(game=="seasons") Register(0x24,"like-like",0,1,2,3);
        else Register(0x24, "like-like");
        Register(0x25, "goponga-flower");
        Register(0x2c, "cheep-cheep", 0x00, 0x01);
        Register(0x2f, "thwomp");
        Register(0x32, "keese", 0x00, 0x01);
        Register(0x34, "zol", 0x00, 0x01);
        if (game == "seasons") Register(0x35, "floormaster", 0x00, 0x01, 0x02, 0x03);
        else Register(0x35, "floormaster", 0x00, 0x01, 0x02);
        Register(0x38, "great-fairy");
        Register(0x3a, "water-tektite");
        Register(0x3e, "peahat");
        if (game == "seasons") Register(0x3e, "peahat", 0x01);
        Register(0x41, "crow", 0x00, 0x01);
        // Ages has no ordered or native-created blue-crow placement; keep
        // its exact placed registry strict while still exporting both ROM definitions.
        if (game == "seasons") Register(0x4c, "crow", 0x00, 0x01);
        Register(0x43, "gel");
        Register(0x45, "pincer", 0x00, 0x01, 0x02, 0x03, 0x04);
        Register(0x4a, "sword-enemy", 0x00, 0x01);
        Register(0x4d, "hardhat-beetle");
        Register(0x4e, "arm-mimic");
        Register(0x4f, "moldorm");
        Register(0x50, "fireball-shooter", 0x00, 0x01);
        Register(0x33, "baby-cucco");
        if (game == "ages") Register(0x52, "flying-tile", 0x00, 0x02);
        else Register(0x52, "flying-tile", 0x00, 0x01, 0x02, 0x03);
        if (game == "ages")
        {
            Register(0x02, "veran-final");
            Register(0x03, "twinrova");
            Register(0x09, "octorok", 0x00, 0x01, 0x02);
            Register(0x0c, "arrow-moblin", 0x00, 0x01);
            Register(0x0e, "blade-trap", 0x00, 0x01, 0x05);
            Register(0x10, "rope", 0x00, 0x01);
            Register(0x12, "gibdo");
            Register(0x15, "bubble");
            Register(0x1c, "iron-mask", 0x00, 0x01);
            Register(0x20, "masked-moblin", 0x00, 0x01);
            Register(0x21, "arrow-darknut", 0x00, 0x01);
            Register(0x28, "wallmaster");
            Register(0x2a, "giant-blade-trap", 0x03);
            Register(0x2d, "podoboo-tower");
            Register(0x30, "tektite", 0x00, 0x01, 0x02);
            Register(0x31, "stalfos", 0x00, 0x02);
            Register(0x36, "cucco");
            Register(0x39, "fire-keese");
            Register(0x3c, "bari", 0x00, 0x01);
            Register(0x3d, "sword-enemy", 0x00, 0x01);
            Register(0x40, "wizzrobe", 0x00, 0x01, 0x02);
            Register(0x47, "color-changing-gel");
            Register(0x48, "sword-enemy", 0x00, 0x01);
            Register(0x49, "sword-enemy", 0x00, 0x01);
            Register(0x4b, "ball-chain-soldier");
            Register(0x54, "ambi-guard", 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x0a, 0x0b, 0x0c, 0x82, 0x83, 0x84, 0x85, 0x86, 0x87, 0x88, 0x89, 0x8a, 0x8b, 0x8c);
            Register(0x55, "candle");
            Register(0x5f, "hardhat-beetle");
            Register(0x62, "vine-sprout", 0x00, 0x01, 0x02, 0x03, 0x04);
            Register(0x63, "target-cart-crystal", 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0a, 0x0b);
            Register(0x7f, "king-moblin");
        }
        else
        {
            Register(0x09, "octorok", 0x00, 0x01, 0x02, 0x03);
            Register(0x0c, "arrow-moblin", 0x00, 0x01, 0x02);
            Register(0x0e, "blade-trap", 0x00, 0x01, 0x02, 0x03, 0x04, 0x05);
            Register(0x0f, "rolling-spike-trap", 0x01, 0x02, 0x03);
            Register(0x2b, "blade-trap", 0x03, 0x04);
            Register(0x28, "wallmaster");
            Register(0x29, "podoboo", 0x00, 0x01);
            Register(0x10, "rope", 0x00, 0x01, 0x02, 0x03);
            Register(0x1e, "piranha");
            Register(0x20, "arrow-moblin", 0x00, 0x01);
            Register(0x27, "deku-scrub", 0x00, 0x01);
            Register(0x2a, "giant-blade-trap", 0x02, 0x03);
            Register(0x2d, "podoboo-tower", 0x00, 0x02, 0x03);
            Register(0x2e, "thwomp");
            Register(0x30, "tektite", 0x00, 0x01);
            Register(0x31, "stalfos", 0x00, 0x01, 0x02, 0x03);
            Register(0x40, "wizzrobe", 0x00, 0x01, 0x02);
            Register(0x48, "sword-enemy", 0x00, 0x01);
            Register(0x49, "sword-enemy", 0x00, 0x01);
            Register(0x37, "butterfly");
            Register(0x39, "fire-keese", 0x00, 0x01);
            Register(0x51, "-");
            Register(0x51, "beetle", 0x01, 0x02, 0x03);
            Register(0x53, "dragonfly", 0x00, 0x02);
            Register(0x07, "king-moblin");
            Register(0x70, "brother-goriyas", 0x00, 0x01);
            Register(0x71, "facade", 0x00, 0x01);
            Register(0x72, "omuai");
            Register(0x73, "agunima");
            Register(0x12, "gibdo", 0x00, 0x01);
            Register(0x15, "bubble");
            Register(0x1c, "iron-mask", 0x00, 0x01);
            Register(0x21, "arrow-darknut", 0x00, 0x01);
            Register(0x1d, "armos-puzzle", 0x00, 0x01);
            Register(0x3c, "magunesu");
            Register(0x5c, "wall-flame-shooter", 0x00, 0x01);
            Register(0x74, "syger");
            Register(0x75, "vire");
            Register(0x06, "gleeok");
            Register(0x76, "poe-sister", 0x00, 0x01);
            Register(0x77, "frypolar", 0x00, 0x01);
            Register(0x7f, "medusa-head");
            Register(0x7e, "poe-sister", 0x00, 0x01);
            Register(0x7c, "digdogger");
            Register(0x7d, "manhandla");
            Register(0x4b, "ball-chain-soldier", 0x00, 0x01);
            Register(0x7b, "gohma");
            Register(0x78, "aquamentus", 0x00, 0x01, 0x02, 0x03);
            Register(0x79, "dodongo");
            Register(0x7a, "mothula");

            // Seasons declares all dispatch slots, including unported actors.
            foreach (byte id in constants.Keys)
                if (!handlers.ContainsKey(id)) Register(id, "-");
        }
        foreach (var (id, variants) in handlers)
        foreach (var (sub, handler) in variants)
        {
            var (name, common) = constants[id];
            bindings.EnemyHandlers.Add(new(id, sub, handler, name, common, game == "ages" ? "" : targets[id]));
        }
    }
}
