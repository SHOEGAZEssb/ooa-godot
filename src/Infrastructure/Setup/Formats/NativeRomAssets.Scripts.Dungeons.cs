using System;
using System.IO;
using System.Linq;
using System.Text;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    internal static readonly string[] PuzzleScriptSymbols =
    [
        "interactionCodebf@scriptTable", "orbMovementScript@subid00", "spawnChestAfterPuff",
        "crownDungeonScript_spawnChestWhen3TriggersActive", "skullDungeonScript_spawnChestWhenOrb0Hit",
        "skullDungeonScript_spawnChestWhenOrb1Hit", "mermaidsCaveScript_spawnBridgeWhenOrbHit",
        "mermaidsCaveScript_updateTrigger2BasedOnTriggers0And1", "herosCaveScript_spawnBridgeWhenTriggerPressed",
        "ancientTombScript_spawnSouthStairsWhenTrigger0Active", "ancientTombScript_spawnNorthStairsWhenTrigger0Active",
        "ancientTombScript_finishMakingStairs", "ancientTombScript_retractWallWhenTrigger0Active",
        "ancientTombScript_spawnDownStairsWhenEnemiesKilled", "ancientTombScript_spawnVerticalBridgeWhenTorchLit"
    ];

    private void ReadPuzzleScriptBindings()
    {
        if (!_ages)
        {
            var labels = _symbols.Files["dungeon-handler-names"].ToDictionary(b => b.Lines[0] & BankMask, b => b.Label);
            int dispatch = _symbols["interactionCode20@scriptTable"];
            var rows = new StringBuilder("# dungeon\tsubid\thandler\tscript\n");
            for (int dungeon = 0; dungeon <= 7; dungeon++)
            {
                int start = Pointer(dispatch, dungeon), end = Pointer(dispatch, dungeon + 1);
                for (int p = start; p < end; p += 2)
                    rows.Append($"{dungeon:x2}\t{(p - start) / 2:x2}\t{labels[Word(p) & BankMask]}\n");
            }
            Table("objects/dungeon_script_dispatch", rows.ToString());
            int table = _symbols["orbMovementScript"];
            var movement = new StringBuilder("# subid\tspeed\tinitial-direction\tright\tleft\twait\tsource\n");
            for (int subid = 0; subid <= 10; subid++)
            {
                int script = Pointer(table, subid);
                bool waits = _rom[script + 4] == 5;
                int left = script + (waits ? 6 : 4), end = left + (waits ? 4 : 2);
                if (_rom[script + 2] != 2 || _rom[left] != 4 || _rom[end] != 0 ||
                    waits && (_rom[left + 2] != 5 || _rom[left + 3] != _rom[script + 5]) ||
                    Word(end + 1) != ((script + 2) & BankMask) + 0x4000)
                    throw new InvalidDataException($"Unsupported moving orb script {subid:x2}.");
                movement.Append($"{subid:x2}\t{HexFields(script, 2)}\t{_rom[script + 3]:x2}\t{_rom[left + 1]:x2}\t{(waits ? _rom[script + 5] : 0):x2}\tdata/seasons/orbMovementScript.s:subid{subid:x2}\n");
            }
            Table("objects/moving_orb_script", movement.ToString());
            return;
        }

        ScriptTable Commands(string name) => _symbols.Scripts.Single(t => t.Path == "cutscenes/" + name + "_commands.tsv");
        var patch = Commands("patch").Sites;
        var entries = new StringBuilder("# name`tentry\n");
        foreach (var binding in _symbols.Files["patch-entries"])
            entries.Append($"{binding.Label}\t{patch.FindIndex(site => site.Label == binding.Label)}\n");
        Table("objects/patch_scripts", entries.ToString());
        var palace = Commands("palace_possession").Sites;
        Scene("palace_possession_entries", "script\tindex\tsource",
            palace.Where(site => char.IsAsciiLetter(site.Label.FirstOrDefault())).DistinctBy(site => site.Label)
                .Select(site => $"{site.Label}\t{palace.IndexOf(site)}\tscripts/ages/scripts.s:{site.Line}"));

        var symmetry = Commands("symmetry").Sites;
        int dispatchTable = _symbols["interactionCodebf@scriptTable"];
        var symmetryRows = new StringBuilder("# subid`tentry\n");
        for (int i = 0; i < 13; i++)
        {
            int target = Address(0x0c, Word(dispatchTable + 2 * i));
            if (_rom[target] == 0x83) target = Address(_rom[target + 1], Word(target + 2));
            int index = symmetry.FindIndex(site => site.Offset == target);
            symmetryRows.Append($"{i:x2}\t{index}\n");
        }
        symmetryRows.Append($"0d\t{symmetry.FindIndex(site => site.Label == "symmetryNpcSubid8And9Script_afterTuniNutRestored")}\n");
        Table("objects/symmetry_scripts", symmetryRows.ToString());

        const string src = "scripts/ages/dungeonScripts.s:";
        int orb = _symbols["orbMovementScript@subid00"];
        Table("objects/moving_orb_script", "# subid\tspeed\tinitial-direction\tright\tleft\twait\tsource\n" +
            $"00\t{HexFields(orb, 2)}\t{_rom[orb + 3]:x2}\t{_rom[orb + 5]:x2}\t00\tdata/ages/orbMovementScript.s:@subid00\n");
        const string crown = "crownDungeonScript_spawnChestWhen3TriggersActive";
        int wait = DelayFrames[_rom[_symbols["spawnChestAfterPuff"] + 3] - 0xf0];
        Table("objects/crown_trigger_chest_script", "# subid\ttrigger-value\twait\tsource\n" +
            $"02\t{_rom[_symbols[crown] + 4]:x2}\t{wait}\t{src}{crown}->spawnChestAfterPuff\n");
        var chests = new StringBuilder("# subid\tmask\twait\tsource\n");
        for (int i = 0; i < 2; i++)
        {
            string label = $"skullDungeonScript_spawnChestWhenOrb{i}Hit";
            chests.Append($"{i + 2:x2}\t{1 << _rom[_symbols[label] + 2]:x2}\t{wait}\t{src}{label}->spawnChestAfterPuff\n");
        }
        Table("objects/orb_chest_scripts", chests.ToString());
        const string signal = "# dungeon\tsubid\tkind\ttest-mask\toutput-mask\tposition\thalf-steps\tangle\twait\tsource\n";
        string Bridge(string script, string native)
        {
            int p = _symbols[script], helper = Address(0x15, Word(p + 6));
            return $"{1 << _rom[p + 2]:x2}\t{BitMask(helper + 4):x2}\t{_rom[helper + 14]:x2}\t{_rom[helper + 12]:x2}\t{_rom[helper + 11]:x2}\t0\t{src}{script}->scriptHelp.{native}\n";
        }
        const string trigger = "mermaidsCaveScript_updateTrigger2BasedOnTriggers0And1";
        int check = _symbols[trigger], hook = Address(0x15, Word(check + 2));
        Table("objects/dungeon_signal_scripts", signal + "0c\t01\tbridge\t" +
            Bridge("mermaidsCaveScript_spawnBridgeWhenOrbHit", "mermaidsCave_spawnBridge_room38") +
            $"0c\t02\tconjunction\t{_rom[hook + 5]:x2}\t{BitMask(hook + 11):x2}\t00\t00\t00\t{DelayFrames[_rom[check] - 0xf0]}\t{src}{trigger}->scriptHelp.setTrigger2IfTriggers0And1Set\n");
        Table("objects/heros_cave_signal_scripts", signal + "0b\t02\ttrigger-bridge\t" +
            Bridge("herosCaveScript_spawnBridgeWhenTriggerPressed", "herosCave_spawnBridge_roomc9"));

        var tiles = new StringBuilder("# subid\tkind\tgate-value\ttile\tflag\twait\tsource\n");
        const string finish = "ancientTombScript_finishMakingStairs";
        int flag = _rom[_symbols[finish] + 1];
        foreach (string direction in new[] { "South", "North" })
        {
            string label = $"ancientTombScript_spawn{direction}StairsWhenTrigger0Active";
            int p = _symbols[label];
            tiles.Append($"{(direction == "South" ? 2 : 3):x2}\ttrigger-stairs\t{_rom[p + 4]:x2}\t{_rom[p + 6]:x2}\t{flag:x2}\t0\t{src}{label}->{finish}\n");
        }
        const string retract = "ancientTombScript_retractWallWhenTrigger0Active";
        const string stairs = "ancientTombScript_spawnDownStairsWhenEnemiesKilled";
        const string bridge = "ancientTombScript_spawnVerticalBridgeWhenTorchLit";
        int wall = _symbols[retract], down = _symbols[stairs], torch = _symbols[bridge];
        tiles.Append($"04\twall-retraction\t{_rom[wall + 4]:x2}\t00\t{flag:x2}\t{DelayFrames[_rom[wall + 6] - 0xf0]}\t{src}{retract}\n");
        tiles.Append($"05\tenemy-stairs\t00\t{_rom[down + 9]:x2}\t{_rom[down + 11]:x2}\t{DelayFrames[_rom[down + 1] - 0xf0]}\t{src}{stairs}\n");
        tiles.Append($"06\ttorch-bridge\t{_rom[torch + 3]:x2}\t{_rom[torch + 5]:x2}\t00\t0\t{src}{bridge}\n");
        Table("objects/ancient_tomb_tile_scripts", tiles.ToString());
    }
}
