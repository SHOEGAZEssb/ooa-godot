using System;
using System.IO;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadWarps()
    {
        const int sourceBytes = 4, destinationBytes = 3, pointerFlag = 0x40;
        int sourceTable = _symbols["warpSourcesTable"], destinationTable = _symbols["warpDestTable"];
        int sources = Pointer(sourceTable, 0), destinations = Pointer(destinationTable, 0);
        string source = $"data/{_game}/warpSources.s", destination = $"data/{_game}/warpDestinations.s";
        int quadrant = _symbols["getLinkWarpQuadrant"], apply = _symbols["applyWarpDest_b04"];
        int biasGroup = _ages ? -1 : _rom[apply + 10], biasAddress = _ages ? 0 : Word(apply + 25);
        int endMarker = _rom[_symbols["findWarpSourceAndDest"] + 23] == byte.MaxValue ? 1 : 0;
        var groups = new StringBuilder("# group`tsource-start`tdestination-start`tend-marker`tbias-group`tbias-address`tsmall-groups`tsmall-edge-split`tlarge-edge-split`tsource\n");
        for (int group = 0; group < WorldGroups; group++)
        {
            int from = (Pointer(sourceTable, group) - sources) / sourceBytes;
            int to = (Pointer(destinationTable, group) - destinations) / destinationBytes;
            groups.Append($"{group}\t{from}\t{to}\t{endMarker}\t{biasGroup}\t{biasAddress:x4}\t{_rom[quadrant + 8]}\t{_rom[quadrant + 15]:x2}\t{_rom[quadrant + 21]:x2}\t{source}:group{group}WarpSources;{destination}:group{group}WarpDestTable\n");
        }
        Table("objects/warp_groups", groups.ToString());
        var rows = new StringBuilder("# index`tflags`tkey`tdata-low`tdata-high`tpointer`tsource\n");
        int index = 0;
        foreach (var block in _symbols.Files[source])
        foreach (int line in block.Lines)
        {
            int at = sources + index * sourceBytes;
            int flags = _rom[at], pointer = -1;
            if (flags != byte.MaxValue && (flags & pointerFlag) != 0)
                pointer = (Address(sources / BankSize, Word(at + 2)) - sources) / sourceBytes;
            rows.Append($"{index}\t{flags:x2}\t{_rom[at + 1]:x2}\t{_rom[at + 2]:x2}\t{_rom[at + 3]:x2}\t{pointer}\t{source}:{line}:{block.Label}\n");
            index++;
        }
        Table("objects/warps", rows.ToString());
        rows.Clear().Append("# index`troom`tposition`tparameter`ttransition`tsource\n");
        index = 0;
        foreach (var block in _symbols.Files[destination])
        foreach (int line in block.Lines)
        {
            int at = destinations + index * destinationBytes;
            int packed = _rom[at + 2];
            rows.Append($"{index}\t{_rom[at]:x2}\t{_rom[at + 1]:x2}\t{packed >> 4}\t{packed & 15}\t{destination}:{line}:{block.Label}\n");
            index++;
        }
        Table("objects/warp_destinations", rows.ToString());
        if (!_ages) ReadSeasonsInteractionWarps();

        string[] names = ["Standing", "SetRespawn", "FadeOut", "Walk", "Instant", "Fall",
            _ages ? "TimeWarp" : "Trampoline", "HollyFall", "Subrosia", "Hole", "KeepFacing", "SlowFall",
            "ParameterFacing", "", "Shifted", "Invisible"];
        rows.Clear().Append("# mode`thandler`tsource\n");
        const int dispatchOffset = 6;
        for (int mode = 0; mode < names.Length; mode++)
        {
            int handler = Pointer(_symbols["linkState0a"] + dispatchOffset, mode);
            int id = 0;
            while (id < names.Length && (names[id].Length == 0 || _symbols[$"warpTransition{id:X}"] != handler)) id++;
            if (id == names.Length) throw new InvalidDataException($"Unknown warp handler at {handler:x}.");
            rows.Append($"{mode:x2}\t{names[id]}\tobject_code/common/specialObjects/link.s:linkState0a:warpTransition{id:X}\n");
        }
        Table("metadata/warp_handlers", rows.ToString());
        ReadTileProperties("warpTileTable", "warpTiles", "warp_tiles", "parameter");
        ReadTileProperties("facingDirAfterWarpTable", "facingDirAfterWarp", "warp_facing", "direction");
    }

    private void ReadSeasonsInteractionWarps()
    {
        const string dive = "specialWarp_subidD", fade = "specialWarp_subidC@fadeoutTransition";
        const string trap = "interactionCode9b@state1";
        const string path = "object_code/seasons/interactions/";
        // both handlers write four immediate bytes to wWarpDestVariables in order.
        // $1f:$0d jumps to subid C for wWarpTransition2, $9b:$00 writes it inline.
        var rows = new StringBuilder("# id\tsubid\tdest-group\tdest-room\ttransition\tposition\twarp-transition-2\tsource\n");
        Append(0x1f, 0x0d, dive, 0x1a, Operand(fade, 1), $"{path}specialWarp.s:{dive};{fade}");
        Append(0x9b, 0, trap, 0x15, Operand(trap, 0x21), $"{path}9b.s:{trap}");
        Table("objects/interaction_warps", rows.ToString());

        void Append(int id, int subId, string label, int firstOperand, int request, string source)
        {
            // ld (hl),n / inc l and ld a,n / ldi (hl),a both span three bytes.
            int Field(int index) => Operand(label, firstOperand + 3 * index);
            rows.Append($"{id:x2}\t{subId:x2}\t{Field(0):x2}\t{Field(1):x2}\t{Field(2):x2}\t{Field(3):x2}\t{request:x2}\t{source}\n");
        }
    }

    private string[] CollisionModes => _ages ? ["overworld", "indoors", "dungeons", "sidescrolling", "underwater", "five"]
        : ["overworld", "subrosia", "makutree", "indoors", "dungeons", "sidescrolling"];

    private void ReadTileProperties(string symbol, string source, string output, string field)
    {
        string[] modes = CollisionModes;
        var rows = new StringBuilder($"# mode`tindex`ttile`t{field}`tsource\n");
        for (int mode = 0; mode < modes.Length; mode++)
        {
            int start = Pointer(_symbols[symbol], mode);
            for (int p = start; _rom[p] != 0; p += 2)
                rows.Append($"{mode}\t{(p - start) / 2}\t{_rom[p]:x2}\t{_rom[p + 1]}\tdata/{_game}/tile_properties/{source}.s:{symbol}@{modes[mode]}+{p - start:x2}\n");
        }
        Table("metadata/" + output, rows.ToString());
    }
}
