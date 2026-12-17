using System;
using System.IO;
using System.Linq;
using System.Text;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    internal static readonly string[] ConversationSymbols =
    [
        "interactionCode44@subid4", "interactionCode58@subid02@state0", "interactionCode52@baseVariables",
        "interactionCode52@textIndices", "companionScript_subid09@data1", "companionScript_subid0a@textIndices",
        "companionScript_subid09@animationWhenNoticingLink", "companionScript_companionBarrierText",
        "interactionCoded0@rooms", "interactionCoded0@xRanges", "interactionCoded0@tutorialTextToShow",
        "interactionCoded0@flagNumbers", "interactionCoded0@setFlagAndDelete", "linkedNpc_generateSecret",
        "linkedNpc_initHighTextIndex", "linkedNpc_checkHasExtraTextBox@data"
    ];

    private void ReadConversations()
    {
        int man = _symbols["interactionCode44@subid4"], worker = _symbols["interactionCode58@subid02@state0"];
        Table("objects/npc_positions", "# id\tsubid\tvar03\tkind\tvalue\ty\tx\tsource\n" +
            $"44\t04\t*\tgame-progress-2\t{_rom[man + 15]:x2}\t{_rom[man + 20]:x2}\t{_rom[man + 19]:x2}\tmiscMan2.s:@subid4\n" +
            $"58\t02\t*\tcurrent-room-flag\t{BitMask(worker + 12):x2}\t{_rom[worker + 17]:x2}\t{_rom[worker + 16]:x2}\thardhatWorker.s:@@state0\n");
        var library = new StringBuilder("# subid\tradius-y\tpalette\tanimation\tpolluted-text\tclean-text\tpolluted-message\tclean-message\n");
        for (int i = 0; i < 4; i++)
        {
            int p = _symbols["interactionCode52@baseVariables"] + i * 3;
            int text = _symbols["interactionCode52@textIndices"] + i * 2;
            int a = 0x3300 | _rom[text], b = 0x3300 | _rom[text + 1];
            library.Append($"{i + 3:x2}\t{_rom[p]:x2}\t{_rom[p + 1]}\t{_rom[p + 2]}\t{a:x4}\t{b:x4}\t{Base64(Dialogue(a))}\t{Base64(Dialogue(b))}\n");
        }
        Table("objects/library_npcs", library.ToString());
        var dialogue = new StringBuilder("# id\tsubid\tvar03\tkind\tvalue\tlinked\ttext-id\tsource\tutf8-base64\n");
        foreach (var binding in _symbols.Files["npc-dialogue"])
        {
            string[] key = binding.Label.Split('|');
            int id = binding.Lines[1] << 8 | _rom[binding.Lines[0]];
            string text = id >> 8 == 0x34 ? Dialogue(id) : RawDialogue(id);
            dialogue.Append($"{key[0]}\t{id:x4}\t{key[1]}\t{Base64(text)}\n");
        }
        Table("objects/npc_dialogue", dialogue.ToString());

        var secrets = new StringBuilder("# group\troom\tid\tsubid\tsecret-index\tshort-secret-index\tbegan-flag\thas-extra-text\toffer-text-id\trefusal-text-id\texplanation-text-id\tsecret-text-id\tfinal-text-id\toffer-utf8-base64\trefusal-utf8-base64\texplanation-utf8-base64\tsecret-utf8-base64\tfinal-utf8-base64\tsource\n");
        foreach (var binding in _symbols.Files["secret-npcs"])
        {
            var p = _placements.Single(x => x.Label == binding.Label.Split('|')[0] && x.Id == binding.Lines[1] && x.Sub == binding.Lines[2]);
            int secret = _rom[binding.Lines[0]];
            int generator = _symbols["linkedNpc_generateSecret"];
            int started = secret + _rom[generator + 5], shortIndex = secret + _rom[generator + 11];
            int extra = _rom[_symbols["linkedNpc_checkHasExtraTextBox@data"] + secret];
            int text = (_rom[_symbols["linkedNpc_initHighTextIndex"] + 1] << 8) | (secret * 5);
            secrets.Append($"{p.Group}\t{p.Room:x2}\t{p.Id:x2}\t{p.Sub:x2}\t{secret:x2}\t{shortIndex:x2}\t{started:x2}\t{extra}");
            for (int i = 0; i < 5; i++) secrets.Append($"\t{text + i:x4}");
            for (int i = 0; i < 5; i++) secrets.Append('\t').Append(Base64(RawDialogue(text + i)));
            secrets.Append('\t').Append(binding.Label.Split('|')[1]).Append('\n');
        }
        Table("objects/linked_game_npcs", secrets.ToString());
        ReadCompanionConversations();
    }

    private void ReadCompanionConversations()
    {
        Scene("companion_forest_companions", "companion\trescue-first\trescue-unlinked\trescue-linked\treward-after\treward-unlinked\treward-linked\tnotice-animation\tsource",
            Enumerable.Range(0, 3).Select(i =>
            {
                string MessageIds(string source) => string.Join('\t',
                    Enumerable.Range(0, 3).Select(j => $"11{_rom[_symbols[source] + i * 4 + j]:x2}"));
                int anim = _rom[_symbols["companionScript_subid09@animationWhenNoticingLink"] + i];
                return $"{i + 0x0b:x2}\t{MessageIds("companionScript_subid09@data1")}\t{MessageIds("companionScript_subid0a@textIndices")}\t{anim:x2}\tcompanionScripts.s:subid09/subid0a";
            }));
        var barriers = new StringBuilder("# group\troom\torder\tid\tsubid\ty\tx\tricky-state-address\tdimitri-state-address\tmoosh-state-address\tricky-text-id\tdimitri-text-id\tmoosh-text-id\tricky-utf8-base64\tdimitri-utf8-base64\tmoosh-utf8-base64\tsource\n");
        var tutorials = new StringBuilder("# group\troom\torder\tid\tsubid\ty\tx\trequired-companion\ttext-id\tflag-address\tflag-bit\tcompletion\tlink-x-min\tlink-x-max\tutf8-base64\tsource\n");
        int flags = Word(_symbols["interactionCoded0@setFlagAndDelete"] + 9);
        foreach (var binding in _symbols.Files["companion-gates"])
        {
            var p = _placements.First(x => x.Line == binding.Lines[0]);
            string start = $"{p.Group}\t{p.Room:x2}\t{p.Order}\t{p.Id:x2}\t{p.Sub:x2}\t{p.Y:x2}\t{p.X:x2}";
            if (p.Id == 0x71)
            {
                barriers.Append(start);
                for (int i = 0; i < 3; i++) barriers.Append($"\t{flags - 3 + i:x4}");
                int table = _symbols["companionScript_companionBarrierText"];
                for (int i = 0; i < 3; i++) barriers.Append($"\t{Word(table + i * 2):x4}");
                for (int i = 0; i < 3; i++) barriers.Append('\t').Append(Base64(RawDialogue(Word(table + i * 2))));
                barriers.Append('\t').Append(binding.Label).Append('\n');
            }
            else
            {
                int id = Word(_symbols["interactionCoded0@tutorialTextToShow"] + p.Sub * 2);
                int companion = 0x0b + p.Sub / 2;
                int bit = _rom[_symbols["interactionCoded0@flagNumbers"] + p.Sub];
                int range = _rom.AsSpan(_symbols["interactionCoded0@rooms"], 3).IndexOf((byte)p.Room);
                string x = range < 0 ? "00\t00" : HexFields(_symbols["interactionCoded0@xRanges"] + 2 * range, 2);
                string completion = p.Sub switch
                {
                    0 => "companion-below-or-left", 1 => "companion-above", 3 => "above-link-range",
                    4 => "companion-right", _ => throw new InvalidDataException($"Unsupported tutorial {p.Sub:x2}.")
                };
                tutorials.Append($"{start}\t{companion:x2}\t{id:x4}\t{flags:x4}\t{bit}\t{completion}\t{x}\t{Base64(RawDialogue(id))}\t{binding.Label}\n");
            }
        }
        Table("objects/companion_barriers", barriers.ToString());
        Table("objects/companion_tutorials", tutorials.ToString());
    }
}
