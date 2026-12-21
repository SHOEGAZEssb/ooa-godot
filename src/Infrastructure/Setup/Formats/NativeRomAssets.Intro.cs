using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    private void ReadIntro()
    {
        const string bank = "code/bank3Cutscenes.s:", temple = "introCinematic_inTemple_state0";
        const string riding = "introCinematic_ridingHorse_state", title = "introCinematic_preTitlescreen_";
        const string input = "templeIntro_simulatedInput", birds = "interactionCoded3@birdPositionsAndAppearanceDelays";
        const string introSprite = "object_code/ages/interactions/introSprite.s:";
        string timing = _ages ? "bank3f.data_5951" : "bank3Cutscenes.data_5951";
        int data = _symbols["data_5951"];
        var rows = new StringBuilder("# sequence`tindex`tvalue-a`tvalue-b`tsource\n");
        void Step(string name, int i, int a, int b, string source) => rows.Append($"{name}\t{i}\t{a}\t{b}\t{source}\n");
        void Series(string name, string label, int count, string source)
        {
            for (int i = 0; i < count; i++) Step(name, i, _rom[_symbols[label] + i], 0, source);
        }
        Step("temple-background-animation", 0, _rom[_symbols[temple] + 31], 0, bank + temple + "/loadAnimationData");
        for (int i = 0, p = _symbols[input]; i < 18; i++, p += 3)
            Step("temple-input", i, Word(p), _rom[p + 2] >> 6, (_ages ? "code/ages/cutscenes/bank10.s:" : bank) + input);
        Series("triforce-timing", "data_5951", 12, (_ages ? "ages.s:" : bank) + "data_5951");
        for (int i = 0; i < 2; i++)
            Series("temple-link-z-" + i, "linkCutscene_zOscillation" + i, 8,
                $"object_code/{_game}/specialObjects/linkInCutscene.s:linkCutscene_zOscillation{i}");
        int create = _symbols[temple + "@nextTriforce"], motion = _symbols["introSpriteTriforceSubid@substate1"];
        for (int i = 0; i < 3; i++)
        {
            Step("triforce-position", i, _rom[create + 14], _rom[create - 1] + (2 - i) * _rom[create + 20], bank + temple + "@nextTriforce");
            int angle = _rom[motion + (i == 0 ? 27 : i == 1 ? 16 : 31)];
            int phase = _rom[motion + (i == 1 ? 22 : 40)];
            Step("triforce-motion", i, _rom[data + phase - 1], angle | _rom[data + phase] << 8,
                "object_code/common/interactions/introSprites1.s:introSpriteTriforceSubid/" + timing);
        }
        const string sine = "initWaveScrollValues_body@sineWave";
        Series("temple-wave-sine", sine, 32, "code/bank1.s:" + sine);
        Series("title-size", title + "titleSizeData", 8, bank + title + "titleSizeData");
        for (int i = 0, p = _symbols[birds]; i < 8; i++, p += 3)
            Step("bird-position", i, _rom[p], Word(p + 1), "object_code/common/interactions/introBird.s:@birdPositionsAndAppearanceDelays");
        for (int i = 0, p = _symbols["interactionCoded2@positions"]; i < 4; i++, p += 2)
            Step("cloud-position", i, _rom[p], _rom[p + 1], "object_code/common/interactions/titlescreenClouds.s:@positions");

        int registers = _symbols["gfxRegisterStates"];
        int openingHorse = registers + (_ages ? 0x17 : 0x08) * 12;
        const string barsIn = "introCinematic_moveBlackBarsIn";
        int moveBars = _symbols[barsIn];
        // wGfxRegs1.LYC marks the last top scanline; wGfxRegs2.WINY starts the bottom window.
        Step("horse-opening-bars", 0, _rom[openingHorse + 5], _rom[openingHorse + 9],
            "code/bank0.s:gfxRegisterStates");
        Step("horse-opening-bars", 1, _rom[moveBars + 7], _rom[moveBars + 19], bank + barsIn);
        if (_ages)
        {
            const string bars = "introCinematic_moveBlackBarsOut";
            int face = registers + 0x19 * 12, start = _symbols[riding + "4"], end = _symbols[riding + "5"];
            int sparkle = _symbols["interactionCode75@subid4Init"];
            Step("horse-face-registers", 0, _rom[face + 1], 1, "code/bank0.s:gfxRegisterStates `$19 phase 1");
            Step("horse-face-registers", 1, _rom[face + 7], 0, "code/bank0.s:gfxRegisterStates `$19 phase 2");
            Step("horse-face-bars", 0, _rom[start + 34], _rom[start + 34], bank + riding + "4");
            Step("horse-face-bars", 1, _rom[_symbols[bars] + 7], _rom[_symbols[bars] + 19], bank + bars);
            Step("horse-face-motion", 0, 2, _rom[end + 8], bank + bars + "/state5");
            Step("horse-face-motion", 1, _rom[end + 11], 288, bank + riding + "5/uncmpGfxHeader36");
            Step("horse-face-sparkle", 0, _rom[sparkle + 2], _rom[sparkle + 1], introSprite + "@subid4Init");
            Step("horse-face-sparkle", 1, 2, 0, "data/ages/interactionData.s:interaction75SubidData subid `$04");
        }
        string Castle(string suffix) => _ages ? introSprite + suffix : "object_code/seasons/interactions/75.s";
        int actor = _symbols[_ages ? "interactionCode75@initSpeedToScrollLeft" : "interactionCode75"];
        Step("castle-actor-position", 0, _rom[actor + (_ages ? 10 : 33)], _rom[actor + (_ages ? 9 : 37)], Castle("@initSpeedToScrollLeft"));
        Step("castle-actor-motion", 0, _rom[actor + (_ages ? 7 : 45)], _rom[actor + (_ages ? 3 : 41)], Castle("SPEED_20/ANGLE_LEFT"));
        Step("castle-animation", 0, 4, 5, Castle("@runSubid1"));
        Step("castle-animation", 1, 5, 0, Castle("@runSubid2"));
        Table("intro/sequences", rows.ToString());

        rows.Clear().Append("# key`tvalue`tsource\n");
        void Timer(string key, int duration, string source) => rows.Append($"{key}\t{duration}\t{source}\n");
        void Phase(string key, string label, int offset) => Timer(key, _rom[_symbols[label] + offset], bank + label);
        void Horse(string key, int state, int offset)
        {
            int p = _symbols[riding + state] + offset;
            Timer(key, _rom[p] | _rom[p + 3] << 8, bank + riding + state);
        }
        Phase("capcom-hold", "intro_capcomScreen@state0", 20);
        Timer("palette-fade", 32, "code/bank1.s:paletteFadeHandler01/02");
        if (_ages)
        {
            Horse("horse-sunset", 0, 59);
            Phase("horse-fade-divisor", riding + "0", 53);
            Phase("horse-ground-step", riding + "2", 8);
            Phase("horse-ground-target", riding + "2", 17);
            Phase("horse-pause", riding + "2", 20);
            Horse("horse-front", 3, 8);
            Phase("horse-face-linger", riding + "5", 22);
        }
        Timer("horse-closeup-scroll", _rom[registers + 0x79], "code/bank0.s:gfxRegisterStates+$78");
        Phase("horse-closeup-linger", riding + "7", 7);
        Horse("castle-hold", 8, 35);
        Phase("castle-scroll", riding + "8", 40);
        Timer("temple-fade-input-block", 33, "code/bank0.s:getSimulatedInput/paletteFadeHandler02");
        Timer("triforce-converge", 377, timing + "/retail WRAM trace");
        Timer("triforce-link-rise", _rom[data + 4] + _rom[data + 5] + _rom[data + 7], timing + ":indices 4,5,7");
        Phase("temple-wave-hold", "introCinematic_inTemple_state4", 12);
        Timer("temple-flash", 15, bank + "screenFlashingData@data0");
        Timer("temple-link-fall", 62, $"data/{_game}/specialObjectAnimationData.s:linkCutscene0/60 animation + 2 observer updates");
        Timer("temple-wait", _rom[data + 8], timing + ":indices 8-9");
        Phase("tree-scroll-step", title + "state0", 61);
        Timer("tree-scroll-count", 232, bank + title + "updateScrollingTree");
        Phase("title-sound-wait", title + "state1", 19);
        Timer("title-idle", 2400, bank + "intro_titlescreen_state0");
        if (!_ages)
        {
            Horse("horse-riding", 0, 30);
            Phase("horse-fade-divisor", riding + "0", 75);
            Horse("horse-bobbing", 1, 42);
        }
        Table("intro/timing", rows.ToString());
    }
}
