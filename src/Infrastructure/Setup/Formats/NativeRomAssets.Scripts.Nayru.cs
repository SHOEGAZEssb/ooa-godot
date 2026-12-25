using System;
using System.Globalization;
using System.IO;
using static Oracles.Importer.NativeSymbols;

namespace Oracles.Importer;

internal sealed partial class NativeRomAssets
{
    // the opening timeline projects concurrent actor scripts and the Link state machine
    // onto the shared interpreter. Native effects keep the timing of the port's host.
    private (string Operation, string Parameter, string Body) IntroCommand(ScriptSite site)
    {
        int at = site.Offset;
        int Read(int offset) => _rom[at + offset];
        string Dec(int n) => n.ToString(CultureInfo.InvariantCulture);
        (string, string, string) Wait(int frames) => ("waitframes", Dec(frames), "");
        (string, string, string) Block(int frames, string detail = "") =>
            ("nativeblock", Dec(frames), site.Handler + (detail.Length == 0 ? "" : "\0" + detail));
        string Parameters(params int[] offsets) => string.Join(',', Array.ConvertAll(offsets, p => Dec(Read(p))));
        int op = Read(0);
        if (site.Host == Receiver.Intro)
        {
            return site.Handler switch
            {
                "GhostSound" => ("nativeyield", "", $"BeginGhostReturnFlicker:{Read(34):x2}"),
                "LightningSignalWait" => Wait(2), // the lightning actor signals on its second update.
                "VignettePause" => Wait(Read(10)),
                "VignetteShortPause" => Wait(Read(5)),
                "VignetteText" => ("dialogue", Word(at + 10).ToString("x4"), ""),
                "GiftText" => ("dialogue", Read(2).ToString("x4"), ""),
                _ => op switch
                {
                    0 => ("scriptend", "", ""),
                    0x8f => ("setanimation", Read(1).ToString("x2"), ""),
                    0x98 or 0x9f => ("dialogue", BigWord(at + 1).ToString("x4"), ""),
                    0xe3 => ("playsound", Read(1).ToString("x2"), ""),
                    0xd7 => Wait(Read(1)),
                    >= 0xf0 and <= 0xfc => Wait(DelayFrames[op - 0xf0]),
                    _ => throw new InvalidDataException($"Unsupported intro command {site.Program}, opcode {op:x2} at {at:x}.")
                }
            };
        }

        switch (site.Handler)
        {
            case "ObjectMovement":
            case "ObjectMovementWithSpeedSetup":
            case "ObjectMovementWithAngleAndSpeedSetup":
                int direction = op == 0x89 ? -1 : op - 0xec;
                int angle = direction == -1 ? Read(1) : direction * 8;
                int frames = Read(site.Size - 1);
                int setupVisits = 1;
                if (site.Handler == "ObjectMovementWithSpeedSetup")
                {
                    if (_rom[site.Group] != 0x8b || site.Group + 2 != at)
                        throw new InvalidDataException("A separate native setspeed command must directly precede movement.");
                    // setspeed yields before movedown installs its own counter.
                    setupVisits++;
                }
                else if (site.Handler == "ObjectMovementWithAngleAndSpeedSetup")
                {
                    if (op != 0x89 || _rom[site.Group] != 0x8b || site.Group != at + 2 ||
                        Read(4) != 0x8c)
                        throw new InvalidDataException("A native setangle and setspeed must precede applyspeed.");
                    setupVisits += 2;
                }
                return ("nativeblock", Dec(frames + setupVisits),
                    $"ObjectMovement\0{_rom[site.Group + 1]},{angle},{direction},1,1,{setupVisits}");
            case "GhostFlight":
                return Block(Read(2) * 2 + 1, $"{_rom[site.Group + 1]},{Read(-3)},-1,2,1,0");
            case "ParallelObjectMovement":
                // applyspeed installs counter2 on its first visit. Nayru
                // observes the signal, then speed, angle and counter setup.
                int ghost = Read(1) + 1, nayru = _rom[site.Group + 5] + 4;
                return Block(Math.Max(ghost, nayru),
                    $"GhostVeran;{ghost};{Read(-7)},{Read(-5)},-1,1,1,1|Nayru;{nayru};{_rom[site.Group + 1]},{_rom[site.Group + 3]},-1,1,1,4");
            case "GhostInitialRise":
                // ld a,Interaction.var38 is the actual page-relative byte
                // ($78), not the low offset within the interaction struct.
                if (_rom[site.Group] != 0x1e || _rom[site.Group + 2] != 0x3e)
                    throw new InvalidDataException("Ghost reveal initializer no longer loads counter1 immediately.");
                return Block(Read(6), $"{Read(14):x2},{_rom[site.Group + 3]:x2}");
            case "VeranReaction":
                return Block(DelayFrames[_rom[site.Group] - 0xf0] + 1, Parameters(16, 12, 20, 43, 54, 50));
            case "LinkAftermathMotion":
                return Block(Read(14) + Read(21) + Read(38) + Read(47), Parameters(14, 25, 27, 21, 38, 49, 47, 60, 65, 75));
            case "Flicker": return Block(Read(25));
            case "FlickerSwordCue": return ("nativeblock", Dec(Read(25)), "Flicker\0PlaySwordObtained");
            case "FlickerDelay": return ("nativeblock", Dec(DelayFrames[op - 0xf0]), "Flicker");
            case "PossessionWhiteHold":
                // cutscene state 6 initializes wTmpcbb3 with the native
                // white-hold duration once cfd0=$14.
                if (Read(12) != 0x36)
                    throw new InvalidDataException("Nayru possession hold no longer loads wTmpcbb3.");
                return Block(Read(13));
            case "FadePossessionIn": return ("nativeblock", Dec(1 + 32 * Read(13)), "Fade\0in");
            case "FadeIn": return ("nativeblock", Dec(32), "Fade\0in");
            case "FadeOut": return ("nativeblock", Dec(32), "Fade\0out");
            case "RoomPalette": return Block(32);
            case "Jump" or "PortalFlight" or "WaitForGhostAppearance" or "WaitForPossessionRecovery" or
                "WaitForGhostDeparture" or "WaitForVignetteCompletion" or "WaitForImpaRecovery" or
                "WaitForHumanVeranSignal" or "WaitForRalphPortalSignal" or "WaitForRalphCliffSignal":
                return Block(1);
            default: throw new InvalidDataException($"Unsupported intro callback {site.Handler}.");
        }
    }
}
