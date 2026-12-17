using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadNewGameIntro()
    {
        int start = _symbols[_ages ? "linkCutsceneB@state0" : "linkCutsceneA@state0"];
        int initial = _rom[start + 9] | (_rom[start + 12] << 8), id = Word(start + 88);
        int wait = _ages ? _rom[_symbols["pregameIntroCutsceneHandler@stateB"] + 13] : _rom[start + 73];
        int flag = _ages ? _rom[_symbols["pregameIntroCutsceneHandler@stateC"] + 16] : 0x2a;
        int animations = _symbols["specialObject08AnimationDataPointers"];
        int spin = Pointer(animations, _rom[start + 22]), vanish = Pointer(animations, 5);
        string Sequence(int p, int count) => string.Join(',', Enumerable.Range(0, count).Select(i => _rom[p + i * 3].ToString("x2")));
        string Oscillation(int index) => HexFields(_symbols["linkCutscene_zOscillation" + index], 8).Replace('\t', ',');
        string message = RawDialogue(id);
        if (_ages) message = Regex.Replace(message, @"\\pos\(\d\)", "");
        Table("cutscenes/new_game_intro", "# initial-wait`tvoice-wait`tpost-vanish-wait`tsummon-frames`tlink-x`tlink-y`tlink-summoned-flag`tpregame-done-flag`ttextbox-position`ttext-id`tspin-duration`tspin-graphics`tvanish-durations`tvanish-graphics`tdescend-oscillation`thover-oscillation`ttext-base64\n" +
            $"{initial}\t{_rom[start + 73]}\t{wait}\t128\t{_rom[start + 20]}\t{_rom[start + 16]}\t{flag:x2}\t21\t2\t{id}\t{_rom[spin]}\t" +
            $"{Sequence(spin + 1, 8)}\t{Sequence(vanish, 4)}\t{Sequence(vanish + 1, 4)}\t{Oscillation(2)}\t{Oscillation(1)}\t{Base64(message)}\n");
    }
}
