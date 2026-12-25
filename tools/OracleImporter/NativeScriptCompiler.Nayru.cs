using System.Collections;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal static partial class NativeIndexCompiler
{
    // the port interleaves independently running actors in one timeline. Each range
    // maps the first host step to the corresponding span of the actor's script.
    private static List<ScriptSite> NayruIntro(
        Dictionary<string, Dictionary<int, ScriptPosition>> maps, Hashtable symbols)
    {
        var main = maps["ages/scripts"];
        var helper = maps["ages/scriptHelper"];
        var positions = new Dictionary<int, (ScriptPosition Code, int Speed)>();
        void Range(int step, int first, int last, bool bank15 = false)
        {
            var commands = bank15 ? helper : main;
            int speed = 0;
            foreach (var (line, command) in commands)
            {
                if (line > last) break;
                if (command.Macro == "setspeed") speed = command.Address;
                if (line < first || command.Macro is "setspeed" or "setangle") continue;
                positions.Add(step++, (command, speed));
            }
        }

        // Ralph and Nayru synchronize with the controller and Impa via cfd0.
        Range(2, 1985, 1989);
        Range(7, 1991, 1991);
        Range(35, 1004, 1004);
        Range(8, 1734, 1734);
        Range(9, 1737, 1743);
        Range(14, 1994, 1999);
        Range(19, 2001, 2001);
        Range(20, 1746, 1746);
        Range(21, 1750, 1751);
        Range(23, 1753, 1753);
        Range(24, 989, 1003);
        Range(36, 1004, 1018);

        // ghost motion repeats one speed-controlled block per change of heading.
        Range(49, 1924, 1924, true);
        Range(50, 1926, 1926, true);
        for (int i = 0; i < 6; i++)
        {
            int line = 1931 + i * 11;
            Range(51 + i * 3, line, line + 1, true);
            Range(53 + i * 3, line + 9, line + 9, true);
        }
        Range(69, 1996, 1996, true);
        Range(81, 1997, 2014, true);
        Range(90, 2017, 2017, true);
        Range(91, 2022, 2022, true);
        Range(92, 2026, 2026, true);
        Range(122, 3160, 3160);
        Range(128, 1791, 1797);
        Range(132, 1799, 1799);
        Range(133, 1800, 1800);
        Range(134, 1802, 1802);

        // the aftermath uses scriptHelp's Ralph and the unlinked gift branch.
        Range(155, 1420, 1470, true);
        Range(185, 1472, 1472, true);
        Range(187, 1024, 1024);
        Range(188, 1026, 1044);
        Range(207, 1045, 1045);
        Range(208, 1048, 1048);
        Range(211, 1054, 1065);
        Range(222, 1068, 1068);

        int Symbol(string name) => (int)symbols[name]!;
        int State(string state) => Symbol("nayruSingingCutsceneHandler@state" + state);
        var sites = new List<ScriptSite>();
        const int timelineLength = 223;
        for (int step = 0; step < timelineLength; step++)
        {
            // Human Veran has an independent interactionRunScript lane.
            // Its dialogue, animation and wait instructions are imported
            // from humanVeranScript, not flattened into the ghost script.
            if (step is >= 72 and <= 77 or 95 or 96 or >= 100 and <= 116 or >= 125 and <= 127)
                continue;
            var (program, line) = step switch
            {
                5 or 17 or 100 or 103 or 105 or 108 or 110 or 112 or 115 or 125 or 127 => ("ralphSubid00Script", 1984),
                8 or 10 or 12 or 21 => ("nayruScript00_part1", 1732),
                48 => ("runVeranGhostSubid0", 98),
                90 => ("ghostVeranSubid0Script_part1", 2017),
                129 or 131 => ("nayruScript00_part2", 1788),
                _ => ("nayruSingingCutsceneHandler", 290)
            };
            string actor = step switch
            {
                3 or 15 or 100 or 103 or 105 or 112 or 113 or 125 or 127 => "Ralph",
                10 or 123 or 131 or 133 => "Nayru",
                27 or 29 or 32 or 38 or 42 or 43 => "Impa",
                48 or 52 or 55 or 58 or 61 or 64 or 67 or 70 or 79 or 82 or 88 => "GhostVeran",
                72 or 76 => "HumanVeran",
                158 or 159 or 163 or 165 or 167 or 168 or 174 or 177 or 178 or 183 => "AftermathRalph",
                186 => "Player",
                190 or 192 or 194 or 196 or 200 or 204 or 216 or 218 => "AftermathImpa",
                _ => ""
            };
            var (receiver, callback) = step switch
            {
                0 => (Receiver.NativeYield, "SetupNayruPossessionScene"),
                1 => (Receiver.Native, "BeginNayruRoomReturnFade"),
                97 => (Receiver.IntroBlock, "FadePossessionIn"),
                142 or 146 or 150 or 154 => (Receiver.IntroBlock, "FadeIn"),
                93 or 140 or 144 or 148 or 152 => (Receiver.IntroBlock, "FadeOut"),
                3 or 15 => (Receiver.IntroBlock, "Jump"),
                5 or 6 or 17 or 18 or 21 or 22 or 24 or 26 or 28 or 30 or 33 or 34 or 37 or 39 or 40 or 41 or 49 => (Receiver.Default, ""),
                7 => (Receiver.NativeYield, "SignalNayruGreeting"),
                8 => (Receiver.Default, "wram:{w}"),
                19 or 23 => (Receiver.NativeYield, "StorySignal:{w}:{c}"),
                20 => (Receiver.Default, "wram:{w}"),
                10 or 27 => (Receiver.IntroBlock, "ObjectMovementWithSpeedSetup"),
                29 or 82 or 88 or 100 or 103 or 113 or 125 or 127 or 131 or 158 or 167 or 168 or 177 or 183 or 216 or 218 => (Receiver.IntroBlock, "ObjectMovement"),
                14 => (Receiver.Native, "SetLinkAnimation:{c}"),
                25 => (Receiver.NativeYield, "FastMusicFadeOut"),
                31 => (Receiver.NativeYield, "PlaySideviewMusic"),
                35 => (Receiver.Native, "SignalImpaReveal"),
                36 => (Receiver.Native, "AlarmNayruAudience"),
                43 => (Receiver.IntroBlock, "ObjectMovementWithAngleAndSpeedSetup"),
                44 => (Receiver.NativeYield, "SpawnGhostVeran"),
                45 => (Receiver.IntroBlock, "RoomPalette"),
                46 => (Receiver.NativeYield, "BeginNayruAudienceEscape"),
                47 => (Receiver.IntroBlock, "WaitForGhostAppearance"),
                48 => (Receiver.IntroBlock, "GhostInitialRise"),
                50 => (Receiver.IntroBlock, "VeranReaction"),
                52 or 55 or 58 or 61 or 64 or 67 => (Receiver.IntroBlock, "GhostFlight"),
                69 => (Receiver.NativeYield, "SpawnHumanVeran"),
                70 => (Receiver.IntroBlock, "Flicker"),
                71 => (Receiver.IntroBlock, "WaitForHumanVeranSignal"),
                79 => (Receiver.IntroBlock, "FlickerSwordCue"),
                133 => (Receiver.IntroBlock, "FlickerDelay"),
                80 => (Receiver.NativeYield, "ResumeGhostScript"),
                86 => (Receiver.NativeYield, "BeginGhostRumble"),
                90 => (Receiver.NativeYield, "BeginGhostCharge:{b}"),
                91 => (Receiver.IntroBlock, "ParallelObjectMovement"),
                92 => (Receiver.NativeYield, "FinishGhostCharge"),
                94 => (Receiver.IntroBlock, "PossessionWhiteHold"),
                98 => (Receiver.IntroBlock, "WaitForPossessionRecovery"),
                99 => (Receiver.IntroBlock, "WaitForRalphPortalSignal"),
                124 => (Receiver.IntroBlock, "WaitForRalphCliffSignal"),
                102 => (Receiver.NativeYield, "SpawnRalphSword"),
                117 => (Receiver.NativeYield, "SpawnPortalLightning"),
                119 => (Receiver.NativeYield, "ActivateNayruPortal"),
                120 => (Receiver.IntroBlock, "WaitForGhostDeparture"),
                121 => (Receiver.NativeYield, "BeginNayruPortalWait"),
                123 => (Receiver.IntroBlock, "PortalFlight"),
                134 => (Receiver.NativeYield, "HideNayru"),
                136 => (Receiver.NativeYield, "MediumMusicFadeOut"),
                141 => (Receiver.NativeYield, "BeginNayruVignette0"),
                143 or 147 or 151 => (Receiver.IntroBlock, "WaitForVignetteCompletion"),
                145 => (Receiver.NativeYield, "BeginNayruVignette1"),
                149 => (Receiver.NativeYield, "BeginNayruVignette2"),
                153 => (Receiver.NativeYield, "BeginNayruAftermath"),
                172 => (Receiver.NativeYield, "RestoreAftermathPalette"),
                185 => (Receiver.NativeYield, "FinishAftermathRalphDeparture"),
                186 => (Receiver.IntroBlock, "LinkAftermathMotion"),
                187 => (Receiver.IntroBlock, "WaitForImpaRecovery"),
                188 => (Receiver.NativeYield, "RestoreAftermathImpa"),
                207 => (Receiver.NativeYield, "BeginNayruSwordGift"),
                208 => (Receiver.NativeYield, "GrantNayruSword"),
                210 => (Receiver.NativeYield, "RemoveNayruSwordEffect"),
                212 => (Receiver.NativeYield, "FacePlayerLeft"),
                220 => (Receiver.NativeYield, "RestoreRoomMusic"),
                78 => (Receiver.Intro, "GhostSound"),
                118 => (Receiver.Intro, "LightningSignalWait"),
                135 => (Receiver.Intro, "VignettePause"),
                137 or 139 => (Receiver.Intro, "VignetteShortPause"),
                138 => (Receiver.Intro, "VignetteText"),
                209 => (Receiver.Intro, "GiftText"),
                _ => (Receiver.Intro, "")
            };
            var (script, speed) = positions.GetValueOrDefault(step);
            int address = step switch
            {
                48 => Symbol("runVeranGhostSubid0@substate0"),
                50 => Symbol("linkCutscene3@substate4"),
                70 or 78 or 79 => Symbol("runVeranGhostSubid0@substate2"),
                71 => Symbol("runVeranGhostSubid0@substate4"),
                80 => Symbol("runVeranGhostSubid0@substate6"),
                94 => State("6"),
                97 => State("7"),
                99 => State("8"),
                124 => Symbol("nayruSubid00@substate8"),
                135 => State("A"),
                137 or 138 or 139 => State("B"),
                186 => Symbol("linkCutscene4@substate1"),
                209 => Symbol("treasureObjectData05"),
                _ => script?.Address ?? State(step switch
                {
                    < 45 => "3", < 49 => "4", < 93 => "5", < 97 => "6", < 117 => "7",
                    < 119 => "8", < 134 => "9", < 141 => "C", _ => "D"
                })
            };
            int length = script?.Length ?? 1;
            if (callback == "VeranReaction") speed = script!.Address;
            if (callback == "GhostInitialRise") speed = Symbol("interactionCode3e@subid0Init");
            if (receiver == Receiver.IntroBlock && callback == "ParallelObjectMovement") speed = main[1760].Address;
            if (receiver == Receiver.IntroBlock && callback is ("ObjectMovement" or "ObjectMovementWithAngleAndSpeedSetup") && script!.Macro == "applyspeed")
            {
                var instructions = address / 0x4000 == 0x15 ? helper : main;
                int angle = instructions.Values.Last(x => x.Address < address && x.Macro == "setangle").Address;
                length += address - angle;
                address = angle;
            }
            sites.Add(new ScriptSite(program, program, line, address, length,
                actor, receiver, callback, receiver == Receiver.IntroBlock ? speed : 0, MessageStyle.None, null));
            if (step == 90)
            {
                // writeobjectbyte xh has yielded. The original sound, speed
                // and angle each yield before the phase-$13 write carries
                // into applyspeed on the same ghost visit.
                foreach (var (sourceLine, bindingActor, handler) in new[]
                {
                    (2018, "", ""),
                    (2019, "GhostVeran", ""),
                    (2020, "GhostVeran", ""),
                    (2021, "", "NayruGhostChargeSignal")
                })
                {
                    var code = helper[sourceLine];
                    sites.Add(new ScriptSite("ghostVeranSubid0Script_part1", "ghostVeranSubid0Script_part1",
                        sourceLine, code.Address, code.Length, bindingActor, Receiver.Default, handler, 0,
                        MessageStyle.None, null));
                }
            }
            if (step == 49)
            {
                var code = helper[1925];
                sites.Add(new ScriptSite("ghostVeranSubid0Script_part1", "ghostVeranSubid0Script_part1",
                    1925, code.Address, code.Length, "", Receiver.NativeYield, "StorySignal:{w}:{c}", 0,
                    MessageStyle.None, null));
            }
            if (step == 23)
            {
                var code = main[988];
                sites.Add(new ScriptSite("impaScript_revealPossession", "impaScript_revealPossession",
                    988, code.Address, code.Length, "", Receiver.Default, "wram:{w}", 0,
                    MessageStyle.None, null));
            }
            if (step == 20)
            {
                // Ralph signals on his own slot; Nayru's check yields on her next
                // visit, then the native asm call carries into wait on one visit.
                foreach (var (sourceLine, host, handler) in new[]
                {
                    (1747, Receiver.Native, "SetLinkAnimation:{c}"),
                    (1748, Receiver.Default, "")
                })
                {
                    var code = main[sourceLine];
                    sites.Add(new ScriptSite("nayruScript00_part1", "nayruScript00_part1",
                        sourceLine, code.Address, code.Length, "", host, handler, 0,
                        MessageStyle.None, null));
                }
            }
        }
        return sites;
    }
}
