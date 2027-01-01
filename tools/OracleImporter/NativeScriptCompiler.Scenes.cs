using System.Collections;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    private static void BindSceneTables(string game, string folder, Hashtable symbols, NativeSymbols bindings,
        Dictionary<string, Dictionary<int, ScriptPosition>> maps, byte[] rom)
    {
        int At(string label) => symbols[label] is int value ? value :
            throw new InvalidDataException($"Missing {game} scene symbol {label}.");
        foreach (var table in DefinitionFields(folder, game + "-arrays.bindings").GroupBy(row => row[0]))
        {
            var entries = bindings.Files["scene-array/" + table.Key] = [];
            foreach (string[] row in table)
            {
                string key = row[1], source = row[3];
                string local = source.Split(':')[^1];
                string symbol = key switch
                {
                    "zelda-villagers-0" => local + "@villagersSeenInteractions",
                    "zelda-villagers-1" => local + "@gotMakuSeedInteractions",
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
                entries.Add(new Block(key + "\t" + source, [location, int.Parse(row[2])]));
            }
        }
        if (game != "ages")
        {
            const string dispatch = "interactionCode20@scriptTable";
            bindings.Addresses["setTile"] = At("bank:00:setTile");
            bindings.Addresses["playSound"] = At("bank:00:playSound");
            bindings.Addresses["moblinKeepRooms"] = At("moblinKeepRooms");
            bindings.Addresses["moblinKeepSeasons"] = At("moblinKeepSeasons");
            bindings.Addresses[dispatch] = At(dispatch);
            bindings.Files["dungeon-handler-names"] = DefinitionFields(folder, "dungeons.bindings")
                .Select(row => new Block(row[1] + "\t" + row[0], [At(row[0])])).ToList();
            return;
        }
        var inputs = bindings.Files["scene-inputs"] = [];
        BindEvents(folder, symbols, bindings, rom);
        var names = DefinitionFields(folder, "scenes.bindings").ToLookup(row => row[0]);
        bindings.Files["patch-entries"] = names["patch"].Select(row => new Block(row[1], [])).ToList();
        foreach (string label in NativeRomAssets.PuzzleScriptSymbols) bindings.Addresses[label] = At(label);
        foreach (string label in NativeRomAssets.SceneSymbols) bindings.Addresses[label] = At(label);
        var scripts = maps["ages/scripts"];
        bindings.Files["gallery-results"] = names["result"].Select(row =>
        {
            string label = row[1];
            int address = At(label);
            return new Block(label, [address, scripts.First(x => x.Value.Address == address).Key]);
        }).ToList();
        bindings.Files["gallery-print"] = scripts.Where(pair => pair.Value.Scope == "shootingGallery_printTotalPoints" &&
                pair.Value.Label != "@goronGallery" && !(pair.Value.Label == "@gameDone" && pair.Value.Macro == "jumpifobjectbyteeq"))
            .Select(pair => new Block("", [pair.Value.Address, pair.Key])).ToList();
        bindings.Files["scene-room-names"] = names["room"].Select(row => new Block(row[1], [At(row[1])])).ToList();
        foreach (string label in new[] { "interactionCode8a", "makuConfetti_subid0", "makuConfetti_subid1",
            "kingMoblinDefeated_spawnInteraction8a", "blackTowerExplanationCutsceneHandler@cbb8_01@state6",
            "objectData7e69", "objectData7798", "interactionCode8a@checkConditionsAndSetText" })
            bindings.Addresses[label] = At(label);
        foreach (string[] record in names["maku"])
            bindings.Files["remote-maku/" + record[1]] = [new Block(record[2], [])];
        foreach (string[] record in names["input"])
        {
            string source = record[1];
            string label = source.Split(':')[^1];
            inputs.Add(new Block(source, [At(label.StartsWith('@') ? "interactionCodea8" + label : label)]));
        }

        // bind placement selection to the object stream and instruction order, keeping
        // all entity IDs, coordinates and parameters in the original object stream.
        var main = bindings.Files["objects/ages/mainData.s"].ToDictionary(b => b.Label);
        foreach (var table in DefinitionFields(folder, "objects.bindings").GroupBy(row => row[0]))
        {
            var records = bindings.Files["scene-placements/" + table.Key] = [];
            foreach (string[] row in table)
            {
                string source = row[2];
                string label = source.Split(';')[0].Split(':')[1];
                if (main.TryGetValue(label, out var block))
                {
                    foreach (string order in row[1].Split(','))
                        records.Add(new(source, [block.Lines[int.Parse(order)]]));
                }
                else
                {
                    string[] selection = row[1].Split('/');
                    string scene = selection[0] == "-" ? "" : selection[0];
                    int size = int.Parse(selection[1]);
                    for (int order = 0; order < size; order++)
                        records.Add(new(scene + "\t" + source, [At(label), order]));
                }
            }
        }
    }
}
