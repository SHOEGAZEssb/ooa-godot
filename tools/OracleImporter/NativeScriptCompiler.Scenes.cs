using System.Collections;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    private static void BindSceneTables(string game, string folder, Hashtable symbols, NativeSymbols bindings,
        Dictionary<string, Dictionary<int, ScriptPosition>> maps)
    {
        int At(string label) => symbols[label] is int value ? value :
            throw new InvalidDataException($"Missing {game} scene symbol {label}.");
        IEnumerable<string[]> Rows(string table) => File.ReadLines(Path.Combine(folder, table + ".tsv"))
            .Skip(1).Select(line => line.Split('\t'));

        string[] arrays = game == "ages" ?
        [
            "cutscenes/black_tower_ending_linked_tables", "cutscenes/black_tower_ending_tables",
            "cutscenes/black_tower_escape_tables", "cutscenes/black_tower_seed_tables", "cutscenes/maku_seed_tables",
            "cutscenes/nayru_rescue_tables", "cutscenes/post_d7_rabbit_tables", "cutscenes/veran_face_tables"
        ] : ["npcs/native_tables"];
        foreach (string table in arrays)
        {
            var entries = bindings.Files["scene-array/" + table] = [];
            foreach (string[] row in Rows(table))
            {
                string key = row[0], source = row[2];
                string local = source.Split(':')[^1];
                string symbol = key switch
                {
                    "zelda-villagers-0" => local + "@villagersSeenInteractions",
                    "zelda-villagers-1" => local + "@gotMakuSeedInteractions",
                    "ricky-tutorial-0" or "ricky-tutorial-1" => "interactionCoded0@tutorialTextToShow",
                    "dance-exit" => "interactionCode6a@subid1@state4@warpDestVariables",
                    "witch-z" => "interactionCodebc" + local,
                    "flame-masks" or "shake" => "endgameCutsceneHandler_20" + local,
                    "explosion-positions" or "debris-speeds" => "interactionCode99" + local,
                    "dog-waits" or "dog-targets" or "dog-jumps" or "dog-z" => "interactionCodeb9" + local,
                    "boy-patterns" => "boyRunSubid09@movementData",
                    "triforce-positions" => "interactionCode4a" + local,
                    "triforce-glow-offsets" => "introSpriteFunc_461a" + local,
                    "waving-positions" => "interactionCodecf" + local,
                    "companion-jumps" => "specialObjectCode_dimitriCutscene@substate0@data",
                    "ship-z" => "interactionCoded4" + local,
                    "wave-intervals" => "agesFunc_10_7298@playWaveSoundAtRandomIntervals_body@data",
                    "essence-spawns" or "tiles" => "interactiond7_makuSeed" + local,
                    "sparkle-offsets" => "interactiond7_updateSmallSparkles" + local,
                    "heights" => "interactiond7_updateFloating" + local,
                    "twinrova-arrival" or "twinrova-departure" or "twinrova-linked-arrival" or "ralph-credits-sword" =>
                        "presetInteractionAnglesAndCounters" + local,
                    "z-oscillation" => "objectOscillateZ_body@zOffsets",
                    "monkey-positions" or "monkey-jumps" => "interactionCode39_body" + local,
                    "bowtie-offsets" => "interactionCode63@data",
                    "warp" when local.StartsWith('@') => "interactionCode2d" + local,
                    _ when key.StartsWith("witch-path", StringComparison.Ordinal) => "interactionCodebc" + local,
                    _ => local
                };
                int location = At(symbol);
                entries.Add(new Block(key + "\t" + source, [location, row[1].Split(',').Length]));
            }
        }
        if (game != "ages")
        {
            const string dispatch = "interactionCode20@scriptTable";
            bindings.Addresses[dispatch] = At(dispatch);
            bindings.Files["dungeon-handler-names"] = Rows("objects/dungeon_script_dispatch")
                .DistinctBy(row => row[3]).Select(row => new Block(row[2] + "\t" + row[3], [At(row[3])])).ToList();
            const string flags = "interactionCoded0@flagNumbers";
            bindings.Addresses[flags] = At(flags);
            return;
        }
        var inputs = bindings.Files["scene-inputs"] = [];
        BindEvents(folder, symbols, bindings);
        bindings.Files["patch-entries"] = Rows("objects/patch_scripts").Select(row => new Block(row[0], [])).ToList();
        foreach (string label in NativeRomAssets.PuzzleScriptSymbols) bindings.Addresses[label] = At(label);
        foreach (string label in NativeRomAssets.SceneSymbols) bindings.Addresses[label] = At(label);
        var scripts = maps["ages/scripts"];
        bindings.Files["gallery-results"] = Rows("cutscenes/shooting_gallery_results").Select(row =>
        {
            string label = row[^1].Split(':')[1];
            int address = At(label);
            return new Block(label, [address, scripts.First(x => x.Value.Address == address).Key]);
        }).ToList();
        bindings.Files["gallery-print"] = Rows("cutscenes/shooting_gallery_result_script").Single().Take(8)
            .Select(int.Parse).Select(line => new Block("", [scripts[line].Address, line])).ToList();
        bindings.Files["scene-room-names"] = new[] { "maku_seed_rooms", "black_tower_ending_room_sets", "black_tower_ending_credits_rooms" }
            .SelectMany(name => Rows("cutscenes/" + name)).Select(row => row[3]).Distinct().Select(label => new Block(label, [At(label)])).ToList();
        foreach (string label in new[] { "interactionCode8a", "makuConfetti_subid0", "makuConfetti_subid1",
            "kingMoblinDefeated_spawnInteraction8a", "blackTowerExplanationCutsceneHandler@cbb8_01@state6",
            "objectData7e69", "objectData7798", "interactionCode8a@checkConditionsAndSetText" })
            bindings.Addresses[label] = At(label);
        foreach (string path in Directory.EnumerateFiles(Path.Combine(folder, "cutscenes"), "remote_maku_*_event.tsv").Order(StringComparer.Ordinal))
        {
            string[] row = File.ReadLines(path).Skip(1).Single().Split('\t');
            string file = Path.GetFileNameWithoutExtension(path);
            string label = $"group{row[0]}Map{row[1]}ObjectData";
            bindings.Files["remote-maku/" + file] = [new Block(label, [])];
        }
        foreach (string source in Rows("cutscenes/black_tower_ending_inputs").Select(row => row[^1]).Distinct())
        {
            string label = source.Split(':')[^1];
            inputs.Add(new Block(source, [At(label.StartsWith('@') ? "interactionCodea8" + label : label)]));
        }

        // bind placement selection to the object stream and instruction order, keeping
        // all entity IDs, coordinates and parameters in the original object stream.
        var main = bindings.Files["objects/ages/mainData.s"].ToDictionary(b => b.Label);
        foreach (string name in new[] { "black_tower_ending_placements", "maku_seed_placements",
            "black_tower_escape_placements", "post_d7_placements", "moosh_goodbye_placements", "moosh_rescue_placements",
            "ricky_gloves_placements", "keyhole_controllers", "fairies_woods_controllers", "companion_forest_rooms" })
        {
            var records = bindings.Files["scene-placements/" + name] = [];
            foreach (string[] row in Rows("cutscenes/" + name))
            {
                string source = row[^1];
                string label = source.Split(';')[0].Split(':')[1];
                if (main.TryGetValue(label, out var block))
                {
                    int order = int.Parse(row.Length == 6 ? row[0] : row[2]);
                    records.Add(new(source, [block.Lines[order]]));
                }
                else
                {
                    string scene = row.Length == 5 ? "" : row[0];
                    int order = row.Length == 5 ? records.Count : int.Parse(row[1]);
                    records.Add(new(scene + "\t" + source, [At(label), order]));
                }
            }
        }
    }
}
