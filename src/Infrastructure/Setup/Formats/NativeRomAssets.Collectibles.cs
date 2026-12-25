using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadCollectibles()
    {
        const int rupees = 0x28, rewardBytes = 4, signGroup = 0x2e00;
        var rows = new StringBuilder("# index\tamount\n");
        var amounts = new int[21];
        for (int index = 0; index < amounts.Length; index++)
        {
            int bcd = Word(_symbols["getRupeeValue@rupeeValues"] + index * sizeof(ushort));
            amounts[index] = (bcd >> 8) * 100 + ((bcd >> 4) & 15) * 10 + (bcd & 15);
            rows.Append($"{index:x2}\t{amounts[index]}\n");
        }
        Table("metadata/rupee_values", rows.ToString());
        // Preserve initial textbox commands from the ROM; initTextbox and
        // checkInitialTextCommands determine the actual displayed side.
        string Payload(int id) => Base64(_ages ? RawDialogue(id) : Dialogue(id));
        var rewards = new Dictionary<int, (string Fields, int Amount, string Text)>();
        rows.Clear().Append("# treasure-object\ttreasure-id\tsubid\tparameter\ttext-id\tgraphic\tmessage-base64\tflags\n");
        foreach (var (key, name) in _symbols.Treasures)
        {
            int id = key >> 8, subid = key & 255;
            int at = _symbols["treasureObjectData"] + id * rewardBytes;
            if ((_rom[at] & 0x80) != 0) at = Pointer(at + 1, 0) + subid * rewardBytes;
            int parameter = _rom[at + 1], text = _rom[at + 2];
            string body = text == byte.MaxValue ? "" : Payload(text);
            string fields = $"{name}\t{id:x2}\t{subid:x2}\t{parameter:x2}\t{text:x2}\t{_rom[at + 3]:x2}";
            rows.Append($"{fields}\t{body}\t{_rom[at]:x2}\n");
            rewards.Add(key, (fields, id == rupees ? amounts[parameter] : 0, body));
        }
        Table("metadata/treasure_objects", rows.ToString());
        var signs = new StringBuilder("# group\troom\tposition\ttext-id\tutf8-base64\n");
        var chests = new StringBuilder("# group\troom\tposition\ttreasure-object\ttreasure-id\tsubid\tparameter\ttext-id\tgraphic\tamount\tutf8-base64\n");
        for (int group = 0; group < WorldGroups; group++)
        {
            for (int p = Pointer(_symbols["signTextGroupTable"], group); _rom[p] != 0; p += 3)
                signs.Append($"{group}\t{_rom[p + 1]:x2}\t{_rom[p]:x2}\t{_rom[p + 2]:x2}\t{Payload(signGroup + _rom[p + 2])}\n");
            for (int p = Pointer(_symbols["chestDataGroupTable"], group); _rom[p] != byte.MaxValue; p += 4)
            {
                var reward = rewards[BigWord(p + 2)];
                chests.Append($"{group}\t{_rom[p + 1]:x2}\t{_rom[p]:x2}\t{reward.Fields}\t{reward.Amount}\t{reward.Text}\n");
            }
        }
        Table("objects/signs", signs.ToString());
        Table("objects/chests", chests.ToString());
        ReadSecretAlphabet();
    }

    private void ReadSecretAlphabet()
    {
        var glyphs = new StringBuilder("# index\tglyph\n");
        var names = new StringBuilder("# index\tutf8-base64\n");
        var cipher = new StringBuilder("# index\txor\n");
        const int alphabetLength = 64, cipherLength = 48;
        for (int index = 0; index < cipherLength; index++)
            cipher.Append($"{index}\t{_rom[_symbols["secretXorCipher"] + index]:x2}\n");
        for (int index = 0; index < alphabetLength; index++)
        {
            byte value = _rom[_symbols["secretSymbols"] + index];
            string label = value switch
            {
                0x10 => _ages ? @"\circle" : @"\club", 0x11 => _ages ? @"\club" : @"\heart",
                0x12 => @"\diamond", 0x13 => @"\spade", 0x15 => @"\up", 0x16 => @"\down",
                0x17 => @"\left", 0x18 => @"\right", 0x5c => "~", 0x7e => @"\triangle", 0x7f => @"\rectangle",
                0xbd => @"\heart", >= 0x20 and <= 0x7d => ((char)value).ToString(),
                _ => throw new InvalidDataException($"Invalid secret glyph {value:x2}.")
            };
            glyphs.Append($"{index}\t{value:x2}\n");
            names.Append($"{index}\t{Base64(label)}\n");
        }
        Table("objects/linked_secret_symbols", names.ToString());
        Table("objects/linked_secret_cipher", cipher.ToString());
        Table("menu/secret_glyphs", glyphs.ToString());
    }

    private void ReadStaticObjects()
    {
        int count = _ages ? 16 : 12;
        const int slotBytes = 8, recordBytes = 6;
        int clear = _symbols["clearStaticObjects"], slots = _rom[clear + 4] / slotBytes;
        Table("objects/static_object_layout", "# start`tslots`tdungeons`tsource\n" +
            $"{Word(clear + 1):x4}\t{slots}\t{count}\tinclude/wram.s:wStaticObjects;code/bank0.s:clearStaticObjects\n");
        var rows = new StringBuilder("# dungeon`trecords-base64`tsource\n");
        for (int id = 0; id < count; id++)
        {
            int start = Pointer(_symbols["staticDungeonObjects"], id);
            int length = 0;
            while (_rom[start + length] != byte.MaxValue)
            {
                length += recordBytes;
                if (length > slots * recordBytes) throw new InvalidDataException($"Excess static objects in dungeon {id:x2}.");
            }
            string records = length == 0 ? "-" : Convert.ToBase64String(_rom, start, length);
            string label = id.ToString(_ages ? "x" : "X", CultureInfo.InvariantCulture);
            rows.Append($"{id:x2}\t{records}\tdata/{_game}/staticDungeonObjects.s:dungeon{label}StaticObjects\n");
        }
        Table("objects/dungeon_static_objects", rows.ToString());
    }
}
