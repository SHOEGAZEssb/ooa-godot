using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadPlatforms()
    {
        const string phases = "interactionCodea3@subidData";
        // state 3 calls state 1 for the same flicker countdown.
        Table("objects/disappearing_platform", "# initial-pairs\tflicker\thidden\tsolid\tsource\n" +
            $"{string.Join(',', Bytes(phases, 6))}\t{Operand("interactionCodea3@state1", 5)}\t" +
            $"{Operand("interactionCodea3@state2", 6)}\t{Operand("interactionCodea3@state4", 6)}\t{phases}\n");

        var rows = new StringBuilder("# name`tvalue`tsource\n");
        void Value(string name, int value, string source) => rows.Append($"{name}\t{value:x2}\t{source}\n");
        const string tracks = "minecartCheckCollisions@trackData", mount = "interactionCode16@state0",
            cart = "specialObjectCode_minecart@state0", display = "specialObjectSetOamVariables@data";
        void Tile(string name, int value) =>
            Value(name, value, "constants/common/tileIndices.s:TILEINDEX_" + name.Replace('-', '_').ToUpperInvariant());
        Tile("track-tl", Operand(tracks, 5));
        Tile("track-br", Operand(tracks, 8));
        Tile("track-bl", Operand(tracks, 13));
        Tile("track-tr", Operand(tracks, 10));
        Tile("track-horizontal", Operand(tracks, 16));
        Tile("track-vertical", Operand(tracks, 0));
        Tile("minecart-platform", Operand(mount, 16));
        Tile("minecart-door-up", Operand("minecartCheckCollisions", 0xb9));
        Value("minecart-speed", Operand(cart, 15), "object_code/common:" + cart);
        Value("minecart-mount-push", Operand(mount, 14), "object_code/common:" + mount);
        const string oam = "object_code/common/specialObjects/commonCode.s:specialObjectSetOamVariables[0a]";
        Value("mounted-tile-base", Operand(display, 20), oam);
        Value("mounted-oam-flags", Operand(display, 21), oam);
        // Seasons ends the scan when adding a slot wraps the low address byte.
        const string freeSlot = "findFreeStaticObjectSlot";
        int slots = _ages ? Operand(freeSlot, 4) : (256 - Operand(freeSlot, 1)) / Operand(freeSlot, 7);
        Value("static-slots", slots, "include/wram.s:wStaticObjects;code/bank0.s:findFreeStaticObjectSlot");
        string[] labels = ["type", "radii", "damage", "health"];
        for (int i = 0; i < labels.Length; i++)
            Value("collision-" + labels[i], Operand("itemAttributes", 0x1d * 4 + i), $"data/{_game}/itemAttributes.s:itemAttributes[1d]");
        Table("objects/minecart_behavior", rows.ToString());
        rows.Clear().Append("# direction`torder`ttile`toffset`tlinked0`tlinked1`tlinked2`tsource\n");
        for (int d = 0; d < 4; d++)
        for (int j = 0; j < 3; j++)
        {
            int offset = d * 16 + j * 5;
            rows.Append($"{d}\t{j}\t");
            for (int i = 0; i < 5; i++) rows.Append($"{Operand(tracks, offset + i):x2}\t");
            rows.Append($"object_code/common/specialObjects/minecart.s:{tracks}+{offset:x2}\n");
        }
        Table("objects/minecart_tracks", rows.ToString());

        rows.Clear().Append("# dungeon\tscript\tcommands\tsource\tstart-address\tentry-index\n");
        const string directory = "movingPlatform_scriptTable";
        void ReadPrograms(int dungeon, int programs, int count, string label)
        {
            for (int index = 0; index < count; index++)
            {
                string number = index.ToString(!_ages && dungeon is 3 or 4 or 6 or 7 or 8 or 0xff ? "d2" : "d");
                string source = $"data/{_game}/movingPlatformScriptTable.s:{label}{number}";
                rows.Append($"{dungeon:x2}\t{index:x2}\t");
                int entry = Pointer(programs, index), p = entry;
                // A source entry may fall into a shared loop whose start is
                // before that entry (Ancient Ruins platform 09 -> 08).
                for (int offset = 0; ; offset += 2)
                {
                    if (offset >= 128) throw new System.IO.InvalidDataException($"Missing loop in {source}.");
                    if (_rom[p + offset] != 4) continue;
                    int target = offset + 1 + (sbyte)_rom[p + offset + 1];
                    if (target >= 0) break;
                    if ((target & 1) != 0 || p + target < entry - 128)
                        throw new System.IO.InvalidDataException($"Invalid shared-loop prefix in {source}.");
                    p += target;
                    break;
                }
                for (int offset = 0; ; offset += 2)
                {
                    if (offset >= 128) throw new System.IO.InvalidDataException($"Missing loop in {source}.");
                    int op = _rom[p + offset], arg = _rom[p + offset + 1];
                    if (op == 4)
                    {
                        int target = offset + 1 + (sbyte)arg;
                        if (target < 0 || target >= offset || (target & 1) != 0)
                            throw new System.IO.InvalidDataException($"Invalid loop in {source} at ${offset:x2}.");
                        arg = target / 2;
                    }
                    else if (op is not (0 or 3 or 8 or 9 or 10 or 11))
                        throw new System.IO.InvalidDataException($"Unknown {source} opcode ${op:x2}.");
                    if (offset != 0) rows.Append(',');
                    rows.Append($"{op:x2}:{arg:x2}");
                    if (op == 4) break;
                }
                rows.Append($"\t{source}\t{Word(programs + index * 2) - (entry - p):x4}\t{(entry - p) / 2:x2}\n");
            }
        }
        for (int dungeon = _ages ? 0 : 2; dungeon <= 4; dungeon++)
        {
            int count = _ages ? dungeon < 2 ? 2 : 6 : dungeon switch { 2 => 7, 3 => 3, _ => 1 };
            int alias = _ages ? dungeon < 2 ? 1 : 4 : dungeon == 2 ? 5 : dungeon;
            ReadPrograms(dungeon, Pointer(_symbols[directory], dungeon), count, $"{directory}@dungeon{alias:x2}@platform");
        }
        if (!_ages)
        {
            ReadPrograms(6, Pointer(_symbols[directory], 6), 10, $"{directory}@dungeon06@platform");
            ReadPrograms(7, Pointer(_symbols[directory], 7), 6, $"{directory}@dungeon07@platform");
            ReadPrograms(8, Pointer(_symbols[directory], 8), 4, $"{directory}@dungeon08@platform");
            // movingPlatform_loadScript indexes this table directly when wDungeonIndex is $ff.
            int outside = _symbols["movingPlatform_nonDungeonScriptTable"];
            ReadPrograms(0xff, outside, (_symbols[directory] - outside) / sizeof(ushort), "movingPlatform_nonDungeon");
        }
        Table("objects/moving_platform_scripts", rows.ToString());

        ReadSidePlatforms("movingSidescrollPlatformScriptTable", _ages ? 15 : 21, false);
        if (!_ages) ReadSidePlatforms("movingSidescrollConveyorScriptTable", 5, true);

        void ReadSidePlatforms(string label, int scriptCount, bool conveyor)
        {
            rows.Clear().Append("# subid\tspeed\tdirection\tradius-y\tradius-x\tcommands\n");
            int scripts = _symbols[label];
            if (Pointer(scripts, 0) != scripts + scriptCount * sizeof(ushort))
                throw new System.IO.InvalidDataException($"Unexpected {_game} {label} script table length.");
            string[] moves = ["up", "right", "down", "left", "wait"];
            for (int subid = 0; subid < scriptCount; subid++)
            {
                int p = Pointer(scripts, subid);
                int radius = _symbols["interactionCodea1@collisionRadii"] + _rom[p + 1] * 2;
                rows.Append($"{subid:x2}\t{_rom[p]}\t{_rom[p + 1]}\t{(conveyor ? 8 : _rom[radius])}\t{(conveyor ? 12 : _rom[radius + 1])}\t");
                int firstCommand = p + 2;
                int i = firstCommand;
                for (; _rom[i] != 0; i += 2)
                {
                    if ((i / BankSize != p / BankSize) || _rom[i] > moves.Length)
                        throw new System.IO.InvalidDataException($"Invalid {_game} side-scroll platform ${subid:x2} command at ${i:x}.");
                    if (i > firstCommand) rows.Append(',');
                    rows.Append($"{moves[_rom[i] - 1]}:{_rom[i + 1]:x2}");
                }
                if (i == firstCommand || Pointer(i + 1, 0) != firstCommand)
                    throw new System.IO.InvalidDataException($"Invalid {_game} {label}:${subid:x2} loop at ${i:x}.");
                rows.Append('\n');
            }
            Table(conveyor ? "objects/moving_side_scroll_conveyors" : "objects/moving_side_scroll_platforms", rows.ToString());
        }

        if (!_ages)
        {
            int check = _symbols["D3StatuePuzzleCheck"];
            rows.Clear().Append("# position\ttile\n");
            for (int i = 0; i < 6; i++)
                rows.Append($"{_rom[check + 5] + i:x2}\t{_rom[check + 10 + i * 4]:x2}\n");
            Table("objects/poison_moth_statues", rows.ToString());
            return;
        }

        string Pose(int index)
        {
            int frame = Pointer(_symbols["interaction61Animations"], index);
            int pointers = _symbols["interaction61OamDataPointers"];
            int bank = _symbols["interactionOamData50205"] & ~BankMask;
            int cells = bank + (Word(pointers + _rom[frame + 1]) & BankMask);
            return $"{_rom[frame]}@" + string.Join(';', Enumerable.Range(0, _rom[cells])
                .Select(i => string.Join(',', _rom.AsSpan(cells + 1 + i * 4, 4).ToArray())));
        }
        string connections = string.Join('^', Enumerable.Range(2, 5).Select(Pose));
        rows.Clear().Append("# subid\tsprite\ttile-base\tpalette\tanimation\tconnections\tlength\tspeed\tradius-y\tradius-x\tlink-y-offset\tconnection-step\tmove-sound\tfull-sound\tsource\n");
        int header = _symbols["interactionData"] + 0x61 * 3;
        int lever = _symbols["interactionCode61"];
        foreach (int subid in new[] { 0x30, 0x31, 0x06, 0x46 })
        {
            int d = subid & 1;
            int length = Operand("interactionCode61@leverLengths", subid >> 4 & 3);
            rows.Append($"{subid:x2}\tspr_dungeon_sprites\t{_rom[header + 1]:x2}\t{_rom[header + 2] >> 4:x2}\t{Pose(d)}\t{connections}\t");
            rows.Append($"{length:x2}\t{_rom[lever + 0xca]:x2}\t{_rom[lever + 0x46]:x2}\t{_rom[lever + 0x49]:x2}\t{_rom[lever + 0x73 + d * 4]:x2}\t");
            rows.Append($"{_rom[lever + 0x17f]:x2}\t{_rom[lever + 0x102]:x2}\t{_rom[lever + 0x1bc]:x2}\tobject_code/ages/interactions/lever.s:interactionCode61\n");
        }
        Table("objects/dungeon_levers", rows.ToString());
    }
}
