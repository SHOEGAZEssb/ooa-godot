using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadAgesRooms()
    {
        if (!_ages) return;
        var rows = new StringBuilder("# name\tvalue\tsource\n");
        const string puzzle = "object_code/ages/interactions/miscPuzzles.s:miscPuzzles_subid";
        const string dungeon = "scripts/ages/dungeonScripts.s:";
        int wait = DelayFrames[Operand("spawnChestAfterPuff", 3) - 0xf0];
        rows.Append($"chest-wait\t{wait}\t{dungeon}spawnChestAfterPuff\n");
        int first = Operand("miscPuzzles_subid14", 10), filled = Operand("miscPuzzles_subid14", 36);
        int stairs = Operand("miscPuzzles_subid15", 18), statue = Operand("miscPuzzles_subid18", 11);
        int north = Operand("herosCaveScript_spawnNorthStairsWhenEnemiesKilled", 3);
        rows.Append($"cube-first-floor\t{first}\t{puzzle}14\ncube-filled-floor\t{filled}\t{puzzle}14\n");
        rows.Append($"cube-stairs\t{stairs}\t{puzzle}15\npushable-statue\t{statue}\t{puzzle}18\n");
        rows.Append($"north-stairs\t{north}\t{dungeon}herosCaveScript_spawnNorthStairsWhenEnemiesKilled\n");
        Table("objects/heros_cave_constants", rows.ToString());
        byte[] exit = Bytes("miscPuzzles_subid16@warpDestData", 5);
        Table("objects/heros_cave_exit", "# group\troom\tdestination-transition\tposition\tsource-transition\tsource\n" +
            $"{exit[0] & 0x7f}\t{exit[1]:x2}\t{exit[2]:x2}\t{exit[3]:x2}\t{exit[4]:x2}\t" + "object_code/ages/interactions/miscPuzzles.s:miscPuzzles_subid16@warpDestData" + "\n");
        rows.Clear().Append("# index\troom\tposition\tsource\n");
        byte[] portals = Bytes("interactionCode7e@herosCaveWarps", 16);
        for (int i = 0; i < portals.Length; i += 2)
            rows.Append($"{i / 2}\t{portals[i]:x2}\t{portals[i + 1]:x2}\t" + "object_code/common/interactions/minibossPortal.s:@herosCaveWarps" + "\n");
        Table("objects/heros_cave_portals", rows.ToString());

        int Energy(int offset) => Operand("interactionCodeb5", offset);
        int flag = 1 << (Energy(15) >> 3 & 7);
        Table("objects/final_dungeon_entry", "# flag\twait-updates\treveal-delay\tfade-delay\ty\tx\tsource\n" +
            $"{flag:x2}\t{Energy(0x1d)}\t{Energy(0x3b)}\t{Energy(0x65)}\t{Energy(0x23):x2}\t{Energy(0x22):x2}\t" +
            "finalDungeonEnergy.s:interactionCodeb5" + "\n");

        rows.Clear().Append("# room\tsource\n");
        for (int i = 0; i < 6; i += 2)
        {
            int room = Operand("interactionCode80@symmetryCityRooms", i);
            rows.Append($"{room:x2}\t" + "object_code/ages/interactions/decoration.s:@symmetryCityRooms" + "\n");
        }
        Table("objects/fountain_palette_rooms", rows.ToString());
        rows.Clear().Append("# group\troom\tsubid\ty\tx\tsource\n");
        foreach (var p in _placements.Where(p => p.Op == 2 && p.Id == 0x80 && p.Sub is 9 or 10))
            rows.Append($"{p.Group}\t{p.Room:x2}\t{p.Sub:x2}\t{p.Y:x2}\t{p.X:x2}\tobjects/ages/mainData.s:{p.Label}\n");
        Table("objects/fountain_placements", rows.ToString());

        int Special(int offset) => Operand("interactionCode1f", offset);
        var dives = new StringBuilder("# source-group\tsource-room\torder\tsource-position\troute-index\tcollision-radius\tdest-group\tdest-room\tdest-position\tdest-transition\twarp-transition-2\tsource\n");
        var falls = new StringBuilder("# group`troom`tsubid`ty`tx`tradius-y`tradius-x`tdestination-group`tdestination-room`tdestination-position`ttransition`texit-y\n");
        foreach (var p in _placements.Where(p => p.Op is 1 or 2 && p.Id == 0x1f))
        {
            if (p.Sub == 0)
            {
                int route = _symbols["interactionCode1f@subid0@warpData"] + p.X * 2;
                dives.Append($"{p.Group}\t{p.Room:x2}\t{p.Order}\t{p.Y:x2}\t{p.X:x2}\t{Special(0x41)}\t{Special(0x28) & 0x7f}\t" +
                    $"{_rom[route]:x2}\t{_rom[route + 1]:x2}\t{Special(0x2d)}\t{Special(0x32)}\tobjects/ages/mainData.s:{p.Label};object_code/ages/interactions/specialWarp.s:@subid0\n");
            }
            else
            {
                if (p.Sub is not (1 or 2))
                    throw new System.IO.InvalidDataException($"Unknown special warp subid ${p.Sub:x2} in {p.Label}.");
                bool enter = p.Sub == 1;
                byte[] warp = Bytes(enter ? "interactionCode1f@subid1State2@warpDestVariables" : "interactionCode1f@subid2@warpDestVariables", 5);
                falls.Append($"{p.Group}\t{p.Room:x2}\t{p.Sub:x2}\t{(enter ? p.Y : 0)}\t{(enter ? p.X : 0)}\t{(enter ? Special(0x65) : 0)}\t{(enter ? Special(0x64) : 0)}\t" +
                    $"{warp[0] & 0x7f}\t{warp[1]:x2}\t{warp[3]:x2}\t{warp[2]:x2}\t{Special(0xaa)}\n");
            }
        }
        Table("objects/dive_warps", dives.ToString());
        Table("objects/waterfall_warps", falls.ToString());

        rows.Clear().Append("# mode\tstart\theight\twidth\ttile\tsource\n");
        void Rectangle(int mode, string label)
        {
            byte[] r = Bytes(label, 4);
            rows.Append($"{mode:x2}\t{r[0]:x2}\t{r[1]}\t{r[2]}\t{r[3]:x2}\troomSpecificTileChanges.s:{label}\n");
        }
        Rectangle(2, "tileReplacement_group5Mapf5@iceTiles");
        Rectangle(4, "tileReplacement_group5Mapf5@seizureTiles");
        Table("objects/twinrova_arena_rectangles", rows.ToString());
        byte[] enemy = Bytes("group5Mapf5BeforeEventObjectData", 4);
        Table("objects/twinrova_placements", "# group\troom\torder\tid\tsubid\tflags\tcount\tsource\n" +
            $"5\tf5\t0\t{enemy[2]:x2}\t{enemy[3]:x2}\t{enemy[1]:x2}\t1\t" + "objects/ages/enemyData.s:group5Mapf5BeforeEventObjectData" + "\n");
    }
}
