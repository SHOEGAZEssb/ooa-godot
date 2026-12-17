using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadDungeonMaps()
    {
        const int edge = 8, floorSize = edge * edge;
        var adjacency = new StringBuilder("# dungeon`troom`tdirection`tneighbor\n");
        var maps = new StringBuilder("# dungeon`tgroup`twallmaster-destination`tfloors`tbase-floor`tcompass-floors`tfloor`tx`ty`troom`tproperties\n");
        (string Name, int X, int Y)[] directions = [("up", 0, -1), ("right", 1, 0), ("down", 0, 1), ("left", -1, 0)];
        foreach (var block in _symbols.Files[$"data/{_game}/dungeonLayouts.s"])
        {
            int id = Convert.ToInt32(block.Label.Substring("dungeon".Length, 2), 16);
            int p = Pointer(_symbols["dungeonDataTable"], id);
            int group = 4 + _rom[p] - (_symbols["wGroup4RoomFlags"] >> 8);
            int properties = _symbols[$"dungeonRoomPropertiesGroup{group}Data"];
            int layout = _symbols["dungeonLayoutDataStart"] + _rom[p + 2] * floorSize;
            for (int floor = 0; floor < _rom[p + 3]; floor++, layout += floorSize)
            for (int cell = 0; cell < floorSize; cell++)
            {
                int room = _rom[layout + cell], x = cell % edge, y = cell / edge;
                if (room == 0) continue;
                maps.Append($"{id}\t{group}\t{_rom[p + 1]:x2}\t{_rom[p + 3]}\t{_rom[p + 4]}\t{_rom[p + 5]:x2}\t{floor}\t{x}\t{y}\t{room:x2}\t{_rom[properties + room]:x2}\n");
                foreach (var direction in directions)
                {
                    int nx = x + direction.X, ny = y + direction.Y;
                    if ((uint)nx >= edge || (uint)ny >= edge) continue;
                    int neighbor = _rom[layout + ny * edge + nx];
                    if (neighbor != 0) adjacency.Append($"{id}\t{room:x2}\t{direction.Name}\t{neighbor:x2}\n");
                }
            }
        }
        Table("objects/dungeon_adjacency", adjacency.ToString());
        Table("objects/dungeon_maps", maps.ToString());

        var switches = new StringBuilder("# group\troom\tmask\tposition\ttile\tsource\n");
        foreach (int group in new[] { 4, 5 })
        {
            string label = $"@group{group}SwitchData";
            for (int p = _symbols["replaceSwitchTiles" + label]; _rom[p] != 0; p += 4)
                switches.Append($"{group}\t{HexFields(p, 2)}\t{_rom[p + 3]:x2}\t{_rom[p + 2]:x2}\tcommonTileSubstitutions.s:replaceSwitchTiles.{label}\n");
        }
        Table("metadata/switch_tile_replacements", switches.ToString());
        var toggles = new StringBuilder("# index\toff\ton\n");
        for (int i = 0; i < 24; i++) toggles.Append($"{i}\t{HexFields(_symbols["interactionCode78@tileReplacement"] + 2 * i, 2)}\n");
        Table("objects/switch_tile_toggler", toggles.ToString());

        var substitutions = new StringBuilder("# room-flag`tprofile`treplacement`toriginal`tsource\n");
        string[] names = _ages ? ["Overworld", "Indoors", "Dungeons", "Sidescrolling", "Underwater", "Five"]
            : ["Overworld", "Subrosia", "Makutree", "Indoors", "Dungeons", "Dungeons", "Sidescrolling", "Sidescrolling"];
        foreach (int bit in new[] { 0, 1, 2, 3, 7 })
        {
            string label = $"standardTileSubstitutions@bit{bit}";
            // aliases in the source share one stream and are emitted together for each pair.
            var entries = Enumerable.Range(0, names.Length).SelectMany(profile =>
            {
                int start = Pointer(_symbols[label], profile), end = start;
                while (_rom[end] != 0) end += 2;
                return Enumerable.Range(0, (end - start) / 2).Select(i => (Address: start + 2 * i, Profile: profile));
            });
            foreach (var (address, profile) in entries.OrderBy(item => item.Address))
                substitutions.Append($"{1 << bit:x2}\t{profile}\t{HexFields(address, 2)}\t{label}{names[profile]}\n");
        }
        Table("metadata/standard_tile_substitutions", substitutions.ToString());
    }
}
