using System;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadTileFallbacks()
    {
        var rows = new StringBuilder("# kind\ttext-id\ttreasure-object\ttreasure-id\tsubid\tparameter\tgraphic\tamount\tmessage-base64\tsource\n");
        string Message(int id) => Base64(_ages ? System.Text.RegularExpressions.Regex.Replace(RawDialogue(id), @"\\pos\(\d\)", "") : Dialogue(id));
        void Text(string key, string symbol, int offset)
        {
            int id = Word(_symbols[symbol] + offset);
            rows.Append($"{key}\t{id:x4}\t\t\t\t\t\t\t{Message(id)}\tcode/interactableTiles.s:{symbol}/TX_{id:x4}\n");
        }
        Text("chest-wrong-side", "nextToChestTile", 6);
        Text("sign-wrong-side", "nextToSignTile", 4);
        Text("sign-no-match", "nextToSignTile@noMatch", 1);

        int key = Word(_symbols["getChestData@chestNotFound"] + 1);
        string name = _symbols.Treasures[(ushort)key];
        int reward = _symbols["treasureObjectData"] + (key >> 8) * 4;
        if ((_rom[reward] & 0x80) != 0) reward = Pointer(reward + 1, 0) + (key & 255) * 4;
        int parameter = _rom[reward + 1], text = _rom[reward + 2], graphic = _rom[reward + 3];
        int bcd = Word(_symbols["getRupeeValue@rupeeValues"] + parameter * 2);
        int amount = (bcd >> 8) * 100 + ((bcd >> 4) & 15) * 10 + (bcd & 15);
        rows.Append($"chest-no-match\t{text:x4}\t{name}\t{key >> 8:x2}\t{key & 255:x2}\t{parameter:x2}\t{graphic:x2}\t{amount}\t{Message(text)}\t" +
            $"code/bank0.s:getChestData@chestNotFound+data/{_game}/treasureObjectData.s:{name}\n");
        Table("objects/tile_interaction_fallbacks", rows.ToString());
    }
}
