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
        ReadSeasonsWaterfallWarps();
        const string indexed = "specialWarp_subidC", table = "table_52a4";
        const string dive = "specialWarp_subidD", fade = "specialWarp_subidC@fadeoutTransition";
        const string trap = "interactionCode9b@state1";
        const string path = "object_code/seasons/interactions/";
        var rows = new StringBuilder("# id\tsubid\tdest-group\tdest-room\ttransition\tposition\twarp-transition-2\tsource\tdive-radius\n");
        // $1f:$08-$0c subtract the first subid and double it to select a room/position pair.
        const int pairBytes = 2, firstSubOperand = 0x1a, groupOperand = 0x28, transitionOperand = 0x2d;
        int first = Operand(indexed, firstSubOperand), start = _symbols[table], request = Operand(fade, 1);
        if (first != 0x08 || _symbols[dive] - start != 5 * pairBytes)
            throw new InvalidDataException($"specialWarp.s:{table} expected five $1f:$08-$0c dive destinations.");
        int DiveRadius(string label)
        {
            int at = _symbols[label];
            if (_rom[at + 8] != 0x3e || _rom[at + 10] != 0xcd ||
                Word(at + 11) != _symbols["objectSetCollideRadius"])
                throw new InvalidDataException($"specialWarp.s:{label} expected an immediate objectSetCollideRadius call.");
            return _rom[at + 9];
        }
        int indexedRadius = DiveRadius(indexed), directRadius = DiveRadius(dive);
        for (int at = start; at < _symbols[dive]; at += pairBytes)
        {
            int subId = first + (at - start) / pairBytes;
            rows.Append($"1f\t{subId:x2}\t{Operand(indexed, groupOperand):x2}\t{_rom[at]:x2}\t{Operand(indexed, transitionOperand):x2}\t{_rom[at + 1]:x2}\t{request:x2}\t{path}specialWarp.s:{indexed};{table}+{at - start:x2}\t{indexedRadius}\n");
        }
        // $1f:$0d and $9b:$00 write four immediate bytes. Only $1f:$0d shares the fade request.
        Append(0x1f, 0x0d, dive, 0x1a, request, $"{path}specialWarp.s:{dive};{fade}", directRadius);
        AppendDestination(0x6b, 0x03, "miscellaneous1.s", "d4KeyHole@warpDestVariables");
        AppendDestination(0x6d, 0x00, "subrosiansHiding.s", "strangeBrothersSubId0State3@warpDestVariables");
        Append(0x9b, 0, trap, 0x15, Operand(trap, 0x21), $"{path}9b.s:{trap}");
        Table("objects/interaction_warps", rows.ToString());

        void AppendDestination(int id, int subId, string file, string label)
        {
            const int warpBytes = 5;
            rows.Append($"{id:x2}\t{subId:x2}\t{HexFields(_symbols[label], warpBytes)}\t{path}{file}:{label}\t-\n");
        }

        void Append(int id, int subId, string label, int firstOperand, int request, string source, int? radius = null)
        {
            // ld (hl),n / inc l and ld a,n / ldi (hl),a both span three bytes.
            int Field(int index) => Operand(label, firstOperand + 3 * index);
            rows.Append($"{id:x2}\t{subId:x2}\t{Field(0):x2}\t{Field(1):x2}\t{Field(2):x2}\t{Field(3):x2}\t{request:x2}\t{source}\t{radius?.ToString() ?? "-"}\n");
        }
    }

    private void ReadSeasonsWaterfallWarps()
    {
        const string init = "specialWarp_subid4@state0", table = "specialWarp_subid4@table_51e5";
        const int rowBytes = 4, firstSubOperand = 4, radiusYOperand = 0x17;
        int first = Operand(init, firstSubOperand), radiusY = Operand(init, radiusYOperand);
        int start = _symbols[table], end = _symbols["specialWarp_subid4@state1"];
        if (first != 2 || radiusY != 10 || end - start != 6 * rowBytes)
            throw new InvalidDataException($"specialWarp.s:{table} expected six $1f:$02-$07 waterfall destinations.");
        var rows = new StringBuilder("# subid\tdest-group\tdest-room\tposition\tradius-y\tradius-x\tsource\n");
        for (int at = start; at < end; at += rowBytes)
        {
            int subId = first + (at - start) / rowBytes;
            rows.Append($"{subId:x2}\t{_rom[at]:x2}\t{_rom[at + 1]:x2}\t{_rom[at + 2]:x2}\t{radiusY}\t{_rom[at + 3]}\tobject_code/seasons/interactions/specialWarp.s:{table}+{at - start:x2}\n");
        }
        Table("objects/waterfall_warps", rows.ToString());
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
