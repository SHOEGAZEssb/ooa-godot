using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private readonly record struct RoomPlacement(int Group, int Room, int Order, int Line, int Op, int Id, int Sub, int Y, int X, int Parameter, int Position, int Address, int Next)
    {
        internal string Label => $"group{Group}Map{Room:x2}ObjectData";
    }
    private readonly List<RoomPlacement> _placements = [];
    private readonly List<(int Group, int Room, int Address)> _roomRoots = [];
    private readonly Dictionary<int, RoomPlacement> _objectInstructions = [];

    private void ReadObjectStreams()
    {
        int table = _symbols["objectDataGroupTable"];
        int bank = _symbols["parseObjectData"] / BankSize;
        var roots = new StringBuilder("# group`troom`taddress`tsource\n");
        var roomLabels = new Dictionary<string, int>(StringComparer.Ordinal);
        var groups = new Dictionary<int, int>();
        for (int group = 0; group < WorldGroups; group++)
        {
            int entries = Pointer(table, group);
            groups.TryAdd(entries, group);
            int owner = groups[entries];
            for (int room = 0; room < RoomsPerGroup; room++)
            {
                string name = $"group{owner}Map{room:x2}ObjectData";
                int target = Word(entries + room * sizeof(ushort));
                roomLabels.TryAdd(name, target);
                roots.Append($"{group}\t{room:x2}\t{target:x4}\tobjects/{_game}/pointers.s:group{owner}ObjectDataTable:{name}\n");
            }
        }
        Table("objects/room_object_roots", roots.ToString());

        var labels = new StringBuilder("# label`taddress`tsource\n");
        var rows = new StringBuilder("# address`tnext`topcode`theader`tflags`tid`tsubid`ty`tx`tposition`tvar03`ttarget`tmask`tsource\n");
        const int runPrefix = 0xf0, ignored = 0xfd, endPointer = 0xfe, end = 0xff;
        int previous = -1, runFlags = 0;
        var addresses = new HashSet<int>();
        foreach (var (file, blocks) in _symbols.Files)
        {
            if (!file.StartsWith("objects/", StringComparison.Ordinal)) continue;
            foreach (var block in blocks)
            {
                _token.ThrowIfCancellationRequested();
                string label = block.Label;
                int cursor = roomLabels.TryGetValue(label, out int pointer)
                    ? Address(bank, pointer) : _symbols[label];
                int local = BankSize + (cursor & BankMask);
                labels.Append($"{label}\t{local:x4}\t{file}:{label}\n");
                string global = label.Split('@')[0];
                bool mainRoom = file.EndsWith("/mainData.s", StringComparison.Ordinal) && roomLabels.ContainsKey(global);
                int group = mainRoom ? global[5] - '0' : -1;
                int room = mainRoom ? Convert.ToInt32(global.Substring(9, 2), 16) : -1;
                if (mainRoom) _roomRoots.Add((group, room, cursor));
                int order = 0;
                foreach (int line in block.Lines)
                {
                    int start = cursor, address = BankSize + (start & BankMask);
                    if (start / BankSize != bank || !addresses.Add(address))
                        throw new InvalidDataException($"Invalid object address {file}:{line} at ${address:x4}.");
                    int first = _rom[cursor];
                    bool header = first >= runPrefix;
                    int op = header ? first >= endPointer ? first : first & 15 : previous;
                    int flags = 0, id = 0, sub = 0, y = 0, x = 0, pos = 0, parameter = 0, target = 0, mask = byte.MaxValue;
                    if (header) cursor++;
                    // Seasons has empty enemy and part runs, including two unprefixed part selectors.
                    if (!_ages && (header && (op == 7 && _rom[cursor + 1] >= runPrefix || op == 8 && _rom[cursor] >= runPrefix)
                        || !header && previous == 6 && (first & 15) == 8 && (_rom[cursor + 1] & 15) == 8))
                    {
                        cursor = start + (op == 8 ? 1 : 2);
                        header = false;
                        op = ignored;
                    }
                    switch (op)
                    {
                        case 0:
                            mask = _rom[cursor++];
                            break;
                        case 1:
                        case 2:
                            id = _rom[cursor++]; sub = _rom[cursor++];
                            if (op == 2) { y = _rom[cursor++]; x = _rom[cursor++]; }
                            break;
                        case 3 or 4 or 5:
                            target = Word(cursor);
                            cursor += sizeof(ushort);
                            break;
                        case 6 or 7:
                            if (header) runFlags = _rom[cursor++];
                            flags = runFlags;
                            id = _rom[cursor++]; sub = _rom[cursor++];
                            if (op == 7) { y = _rom[cursor++]; x = _rom[cursor++]; }
                            break;
                        case 8:
                            id = _rom[cursor++]; sub = _rom[cursor++]; pos = _rom[cursor++];
                            break;
                        case 9:
                            flags = _rom[cursor++]; id = _rom[cursor++]; sub = _rom[cursor++];
                            parameter = _rom[cursor++]; y = _rom[cursor++]; x = _rom[cursor++];
                            break;
                        case 10 when _ages:
                            if (header) runFlags = _rom[cursor++];
                            flags = runFlags;
                            id = _rom[cursor++]; pos = _rom[cursor++];
                            break;
                        case end or endPointer or ignored:
                            break;
                        default:
                            throw new InvalidDataException($"Unexpected object opcode ${op:x2} at ${address:x4}.");
                    }
                    if (op != ignored) previous = op >= endPointer ? -1 : op;
                    var placement = new RoomPlacement(group, room, order, line, op, id, sub, y, x, parameter, op is 3 or 4 or 5 ? Address(bank, target) : pos, start, cursor);
                    if (mainRoom) _placements.Add(placement);
                    _objectInstructions.Add(start, placement);
                    order++;
                    rows.Append($"{address:x4}\t{address + cursor - start:x4}\t{op:x2}\t{(header ? 1 : 0)}\t{flags:x2}\t{id:x2}\t{sub:x2}\t{y:x2}\t{x:x2}\t{pos:x2}\t{parameter:x2}\t{target:x4}\t{mask:x2}\t{file}:{line}:{global}\n");
                }
            }
        }
        foreach (int pointer in roomLabels.Values)
            if (!addresses.Contains(pointer)) throw new InvalidDataException($"Missing object root ${pointer:x4}.");
        Table("objects/room_object_labels", labels.ToString());
        Table("objects/room_object_streams", rows.ToString());

        int init = _symbols["initializeRoom"];
        int pointerMask = _ages ? BitMask(_symbols["checkSkipPointer"] + 4) : 0;
        int initial = _ages ? _rom[_symbols["initializeGame"] + 173] : 0;
        int restore = _ages ? BitMask(_symbols["cutscene00"] + 26) : 0;
        int root = _ages ? BitMask(init + 94) : 0;
        int companion = _ages ? BitMask(init + 71) : 0;
        int maple = _ages ? BitMask(init + 79) : 0;
        Table("metadata/object_stream_policy",
            "# pointer-load-mask`tinitial-load-flags`trestore-load-mask`troot-load-mask`tremembered-companion-load-mask`tmaple-load-mask`tsource\n" +
            $"{pointerMask:x2}\t{initial:x2}\t{restore:x2}\t{root:x2}\t{companion:x2}\t{maple:x2}\tcode/objectLoading.s:checkSkipPointer;code/bank1.s:initializeGame,cutscene00;code/bank0.s:initializeRoom\n");
    }
}
