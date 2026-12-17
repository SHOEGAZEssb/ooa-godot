using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadMakuAdvice()
    {
        if (!_ages)
        {
            var tables = new StringBuilder("# profile\tindex\tvalue\tsource\n");
            foreach (var (profile, label, count) in new[]
            {
                ("leaf-delays", "interactionCode48@table_700e", 4), ("leaf-positions", "interactionCode48@table_701e", 14),
                ("leaf-motion", "interactionCode48@table_702c", 73), ("maku-map-text", "makuTreeTextIndices", 13)
            })
                for (int i = 0; i < count; i++) tables.Append($"{profile}\t{i}\t{_rom[_symbols[label] + i]}\t{label}\n");
            Table("objects/root_dungeon_maku_tables", tables.ToString());
            var remote = new StringBuilder("# subid\tlinked\ttext-id\ttext-base64\n");
            for (int i = 0; i < 3; i++)
            for (int linked = 0; linked < 2; linked++)
            {
                int id = 0x1700 + _rom[_symbols[$"script4e25@outsideDungeon{i + 1}"] + 3] + linked * 0x1b;
                remote.Append($"{i}\t{linked}\t{id:x4}\t{Base64(RawDialogue(id))}\n");
            }
            Table("objects/remote_maku_advice", remote.ToString());
            return;
        }
        ReadSproutRoom();
        var rewards = new StringBuilder("# group\troom\tsubid\tessence-mask\tposition\tsource\n");
        for (int room = 0xe0; room <= 0xe2; room++)
        {
            string label = $"tileReplacement_group0Map{room:x2}";
            int sub = _rom[_symbols[label] + (room == 0xe0 ? 11 : 1)];
            string puzzle = $"miscPuzzles_subid{sub:x2}";
            int at = _symbols[puzzle];
            rewards.Append($"0\t{room:x2}\t{sub:x2}\t{_rom[at + 2]:x2}\t{_rom[at + 1]:x2}" +
                $"\tcode/ages/roomSpecificTileChanges.s:{label}->{puzzle}\n");
        }
        Table("objects/maku_gasha_rewards", rewards.ToString());

        var advice = new StringBuilder("# state\tstandard-mode\tlinked-mode\tstandard-first-text-id\tstandard-first-position\tstandard-first-text-base64\tstandard-repeat-text-id\tstandard-repeat-position\tstandard-repeat-text-base64\tlinked-first-text-id\tlinked-first-position\tlinked-first-text-base64\tlinked-repeat-text-id\tlinked-repeat-position\tlinked-repeat-text-base64\n");
        int handlers = _symbols["interactionCode88@initSubid0"] + 4;
        for (int state = 0; state <= 0x10; state++)
        {
            if (state is 1 or 2) continue;
            // State zero starts with cleared fields. Only the last handler branches on linked status.
            int handler = Pointer(handlers, state);
            int standard = state == 0 ? 0 : _rom[handler + (state == 0x10 ? 11 : 1)];
            int mode = state == 0 ? 0 : _rom[handler + (state == 0x10 ? 12 : 2)];
            int linked = (state == 0x10 ? _rom[handler + 6] : standard) + 0x20;
            int linkedMode = state == 0x10 ? _rom[handler + 7] : mode;
            advice.Append($"{state:x2}\t{mode}\t{linkedMode}");
            void Message(int index)
            {
                int id = 0x500 + index;
                string message = RawDialogue(id);
                if (!message.StartsWith(@"\pos(", StringComparison.Ordinal))
                    throw new InvalidDataException($"Missing sprout position in TX_{id:x4}.");
                advice.Append($"\t{id:x4}\t{message[5]}\t{Base64(message[7..])}");
            }
            Message(standard);
            Message(mode == 1 ? standard : standard + 1);
            Message(linked);
            Message(linkedMode == 1 ? linked : linked + 1);
            advice.Append('\n');
        }
        Table("objects/maku_sprout_advice", advice.ToString());
    }
}
