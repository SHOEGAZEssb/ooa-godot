using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadSelectedPlacements()
    {
        var byLine = _placements.ToDictionary(obj => obj.Line);
        foreach (string name in NativeSymbols.PlacementTables)
        {
            bool shortSource = name is "spirits_grave_objects" or "wing_dungeon_objects" or "moonlit_grotto_objects"
                or "room_of_rites_ritual" or "final_dungeon_entry_placements" or "tokay_dimitri_room";
            bool extra = name == "skull_dungeon_objects";
            string columns = name switch
            {
                "tokay_dimitri_room" or "room_of_rites_ritual" or "final_dungeon_entry_placements" => "id\tsubid\ty\tx\tsource",
                "library_placements" => "id\tsubid\ty\tx",
                "dimitri_departure_placements" => "source",
                "pushblock_synchronizers" => "subid\tsource",
                _ => "kind\tid\tsubid\ty\tx\tcondition\tsource" + (extra ? "\tvar03" : "")
            };
            var rows = new StringBuilder("# group\troom\torder\t" + columns + "\n");
            if (name == "dimitri_departure_placements") rows.Replace("\t", "`t");
            foreach (var binding in _symbols.Files["placements/" + name])
            {
                var obj = byLine[binding.Lines.Single()];
                string[] handler = binding.Label.Split('/');
                string label = obj.Label;
                rows.Append($"{obj.Group}\t{obj.Room:x2}\t{obj.Order}\t");
                bool enemy = obj.Op == 4 || handler[0] == "octogon";
                if (enemy)
                {
                    label = label.Replace("ObjectData", "BeforeEventObjectData");
                    obj = _objectInstructions[_symbols[label]];
                }
                string file = enemy ? "enemyData.s" : "mainData.s";
                string source = (shortSource ? "" : "objects/ages/") + file + ":" + label;
                if (handler[0] == "wall-squish") source += ";object_code/ages/interactions/miscellaneous2.s:interactiondc_subid17";
                string actor = $"{obj.Id:x2}\t{obj.Sub:x2}\t{obj.Y:x2}\t{obj.X:x2}";
                string tail = name switch
                {
                    "library_placements" => actor,
                    "pushblock_synchronizers" => $"{obj.Sub:x2}\t{source}",
                    "dimitri_departure_placements" => source,
                    "tokay_dimitri_room" => $"{actor}\tmainData.s:{obj.Line}:{label}",
                    "room_of_rites_ritual" or "final_dungeon_entry_placements" => $"{actor}\t{source}",
                    _ => $"{handler[0]}\t{actor}\t{handler[1]}\t{source}" + (extra ? $"\t{obj.Parameter:x2}" : "")
                };
                rows.Append(tail).Append('\n');
            }
            Table("objects/" + name, rows.ToString());
        }
    }
}
