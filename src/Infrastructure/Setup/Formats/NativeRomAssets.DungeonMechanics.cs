using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadDungeonMechanics()
    {
        var mechanics = new StringBuilder("# group\troom\torder\tid\tsubid\tposition\tparameter\ttrigger-predicate\tcount-source-complete\n");
        var watchers = new StringBuilder("# group\troom\torder\tposition\troom-flag\tsource\n");
        var portals = new StringBuilder("# group\troom\torder\tsubid\ty\tx\troom-flag\tsource\n");
        var volcano = new StringBuilder("# group\troom\torder\tsubid\ty\tx\tsource\n");
        var conditions = _placements.Where(obj => obj.Op is 4 or 5).Select(obj => (obj.Group, obj.Room)).ToHashSet();
        var scanners = new HashSet<int>
        {
            _symbols["objectData_makeAllTorchesLightable"], _symbols["objectData_respawningBushBombs"],
            _symbols["objectData_respawningBushScentSeeds"]
        };
        foreach (var obj in _placements)
        {
            string key = $"{obj.Group}\t{obj.Room:x2}\t{obj.Order}\t";
            int id = obj.Id, sub = obj.Sub, y = obj.Y, x = obj.X;
            int packed = (y & 0xf0) | (x >> 4);
            const string misc = "miscellaneous2.s:interactiondc_subid";
            if (obj.Op == 2 && id == 0xdc && sub == 8)
                watchers.Append($"{key}{y:x2}\t{x:x2}\t{misc}{sub:x2}\n");
            if (obj.Op == 2 && id == 0xdc && sub is 3 or 4)
                portals.Append($"{key}{sub:x2}\t{y:x2}\t{x:x2}\t{1 << (sub - 2):x2}\t{misc}{sub:x2}\n");
            if (obj.Op is 1 or 2 && id == 0xdc && sub is 5 or 6 or 0x13)
            {
                // multiple roots can fall through to a shared tail of a room's stream.
                foreach (var root in _roomRoots)
                {
                    if (root.Group != obj.Group || root.Address > obj.Address) continue;
                    int at = root.Address, order = 0;
                    while (at < obj.Address && _objectInstructions[at].Op < 0xfe)
                    {
                        at = _objectInstructions[at].Next;
                        order++;
                    }
                    if (at == obj.Address)
                        volcano.Append($"{root.Group}\t{root.Room:x2}\t{order}\t{sub:x2}\t{y:x2}\t{x:x2}\t{misc}{sub:x2}\n");
                }
            }

            int position = 0, parameter = 0, complete = 1;
            string predicate = "none";
            switch (obj.Op)
            {
                case 2:
                    if (id == 0x12 && sub == 1 && obj.Group == 4 && obj.Room is 0x1e or 0x39) continue;
                    if (id == 0x20 && sub == 0)
                    {
                        predicate = DungeonFor(obj.Group, obj.Room) switch
                        {
                            0 or 0xd => "exact", 1 or 9 or 0xa or 0xb => "bit", _ => ""
                        };
                        if (predicate == "") continue;
                    }
                    else if ((id, sub) is not ((0x12, 1 or 2 or 4) or (0x13, 1) or (0x1e, >= 4 and <= 0xb or >= 0x10 and <= 0x17)
                        or (0x23, <= 7) or (0x24, 2) or (0x6b, 0x0f) or (0xdc, 0xe) or (0x21, 9 or 0xe or 0x17))) continue;
                    position = id is 0x12 or 0x13 or 0x20 or 0x6b or 0xdc ? packed : y;
                    parameter = id switch
                    {
                        0x12 or 0x13 or 0xdc => 0, 0x6b => 1, 0x20 => predicate == "exact" ? 1 : 0, _ => x
                    };
                    if (id == 0x1e && sub <= 7) predicate = "bit";
                    if (id == 0x21 && sub == 0x17 || id == 0x24) predicate = "exact";
                    if (conditions.Contains((obj.Group, obj.Room))) complete = 0;
                    break;
                case 1 when id == 0xdc && sub is 0xc or 0xd:
                    int ridge = _symbols["interactiondc_subid0C"] + (sub == 0xc ? 15 : 22);
                    parameter = _rom[ridge + 2];
                    position = _rom[ridge + 4];
                    break;
                case 1 when id == 0xdc && sub == 0x12:
                    int cave = _symbols["interactiondc_subid12"];
                    parameter = _rom[cave + 22];
                    position = _rom[cave + 30];
                    break;
                case 1 when id == 0xdc && sub is 0x15 or 0x16 || id == 0x21 && sub is 0xa or 0xc or 0xd:
                    break;
                case 8 when id is 3 or 5 or 9 or 0xf or 0x24:
                    position = obj.Position;
                    break;
                case 9 when id == 0x33 && sub is 0xa or 8 or 0x88:
                    position = packed;
                    parameter = obj.Parameter;
                    break;
                case 3 when scanners.Contains(obj.Position):
                    var scanner = _objectInstructions[obj.Position];
                    (id, sub, position, parameter) = (scanner.Id, scanner.Sub, scanner.Y, scanner.X);
                    break;
                default: continue;
            }
            mechanics.Append($"{key}{id:x2}\t{sub:x2}\t{position:x2}\t{parameter:x2}\t{predicate}\t{complete}\n");
        }
        Table("objects/dungeon_mechanics", mechanics.ToString());
        Table("objects/tile_change_watchers", watchers.ToString());
        Table("objects/portal_reveals", portals.ToString());
        Table("objects/volcano_placements", volcano.ToString());
    }
}
