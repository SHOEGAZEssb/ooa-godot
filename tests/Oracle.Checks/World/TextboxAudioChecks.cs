using Oracle.Core;
using System.Security.Cryptography;

internal static class TextboxAudioChecks
{
    internal static void Verify(string directory)
    {
        foreach (var game in new[] { Game.Ages, Game.Seasons })
        {
            var ages = game == Game.Ages;
            var name = game.ToString().ToLowerInvariant();
            var id = ages ? 0x0436 : 0x0470;
            var events = new List<(int Update, byte Command)>();
            var frame = 0;
            using var source = File.OpenRead(Path.Combine(directory, $"{name}-text-{id:x4}.ordg"));
            var box = NativeTextbox.Read(source, (byte)id, playSound: sound => events.Add((frame, sound)));
            box.Open();
            var gates = new List<int>();
            while (box.IsOpen)
            {
                if (box.AwaitsInput)
                {
                    gates.Add(box.PublicationIndex);
                    var prior = events.Count;
                    for (var held = 0; held < 32; held++)
                        box.Tick(false, frameCounter: held);
                    Check(events.Count == prior && box.PublicationIndex == gates[^1], "the page wait must remain silent");
                }
                frame++;
                box.Tick(box.AwaitsInput);
                Check(frame <= 800, "native text closes");
            }
            Check(events[0] == (8, 0x66) && events.Count(evt => evt.Command == 0x66) == (ages ? 79 : 41),
                "native letter cadence");
            Check(events.Where(evt => evt.Command == 0x89).Select(evt => evt.Update)
                .SequenceEqual(ages ? new[] { 163, 402, 634 } : new[] { 198 }), "native page-confirm sounds");
            Check(gates.SequenceEqual(ages ? new[] { 162, 401, 633, 756 } : new[] { 197, 354 }) && events[^1].Update < frame - 1,
                "ordinary textbox closing does not play a page click");
            foreach (var cue in new byte[] { 0x66, 0x89, 0x84, 0x56 })
            {
                using var sound = File.OpenRead(Path.Combine(directory, $"{name}-sound-{cue:x2}.orau"));
                Check(!NativeSoundClip.Read(sound, game, cue).Loops, "textbox sounds must not loop");
            }

            using var fontBytes = File.OpenRead(Path.Combine(directory, name + ".ornf"));
            var font = DialogueFont.Read(fontBytes, game);
            var namedId = ages ? 0x0102 : 0x0c04;
            Check(NamedBlips("Link") == (ages ? 280 : 163) && NamedBlips("Li k") == (ages ? 278 : 162),
                "the original name's spaces alter the voice cues without changing layout");

            var resource = ages ? "ages-text-0100" : "seasons-npc-0098-0c00-2918";
            var nativeClock = ages ? new[] { 73, 53, 43, 33, 23 } : new[] { 557, 403, 326, 249, 172 };
            for (var speed = 0; speed < nativeClock.Length; speed++)
            {
                var suffix = speed == 2 ? "" : $"-speed-{speed}";
                Check(PublicationLength(resource + suffix, ages ? (ushort)0x0100 : (ushort)0x0c00) == nativeClock[speed],
                    $"native opening dialogue speed {speed + 1}");
            }
            var shortcutGates = ages ? new[] { 71, 51, 41, 31, 21 } : new[] { 92, 66, 53, 40, 27 };
            for (var speed = 0; speed < shortcutGates.Length; speed++)
            {
                var suffix = speed == 2 ? "" : $"-speed-{speed}";
                var path = Path.Combine(directory, resource + suffix + ".ordg");
                var original = OpenShortcutTextbox(path);
                for (var update = 0; update < shortcutGates[speed]; update++)
                    original.Tick(false);
                Check(original.AwaitsInput, $"native initial input gate at speed {speed + 1}");

                var shortcutEvents = new List<byte>();
                var shortcut = OpenShortcutTextbox(path, shortcutEvents.Add);
                for (var update = 0; update < 10; update++)
                    shortcut.Tick(false);
                Check(!shortcut.AwaitsInput, "a shortcut begins while text is printing");
                shortcutEvents.Clear();
                shortcut.Tick(true);
                Check(shortcut.AwaitsInput && shortcut.PublicationIndex == shortcutGates[speed] &&
                    shortcut.ImageIndex == original.ImageIndex, $"original completed first line at speed {speed + 1}");
                Check(shortcutEvents.SequenceEqual(speed is 1 or 4 ? new byte[] { 0x66 } : []),
                    "a shortcut emits the original input cue instead of skipped letter sounds");
                for (var held = 0; held < 8; held++)
                    shortcut.Tick(false);
                Check(shortcut.AwaitsInput && shortcut.PublicationIndex == shortcutGates[speed],
                    "one press cannot dismiss the new input stop");
                shortcut.Tick(true);
                Check(shortcut.PublicationIndex != shortcutGates[speed], "the next fresh press advances");
            }

            if (!ages)
            {
                var cues = new List<byte>();
                var camp = OpenShortcutTextbox(Path.Combine(directory, resource + ".ordg"), cues.Add);
                for (var update = 0; update < 90; update++)
                    camp.Tick(camp.AwaitsInput);
                Check(camp.PublicationIndex == 90 && !camp.AwaitsInput, "native camp second passage printing");
                cues.Clear();
                camp.Tick(true);
                for (var age = 1; age < 8; age++)
                    camp.Tick(false);
                Check(!camp.AwaitsInput && camp.PublicationIndex == 90 && cues.SequenceEqual(new byte[] { 0x66 }),
                    "native automatic line transition keeps its own timing and cue");
                camp.Tick(false);
                Check(camp.AwaitsInput && camp.PublicationIndex == 180 && cues.SequenceEqual(new byte[] { 0x66, 0x66 }),
                    "the native shortcut stops at the next page, not at an automatic line boundary");
            }

            // The first native prompt follows an automatic line change in these conversations.
            var npcLine = ages ? (byte)0x14 : (byte)0x02;
            var npcPath = Path.Combine(directory, ages ? "ages-npc-0039-3214-2c48.ordg" : "seasons-npc-0098-0c02-4974.ordg");
            var npcCues = new List<byte>();
            var acceleratedNpc = OpenShortcutTextbox(npcPath, npcCues.Add, npcLine);
            var unacceleratedNpc = OpenShortcutTextbox(npcPath, line: npcLine);
            for (var update = 0; update < 10; update++)
                acceleratedNpc.Tick(false);
            npcCues.Clear();
            acceleratedNpc.Tick(true);
            for (var elapsed = 1; elapsed < 9; elapsed++)
            {
                Check(!acceleratedNpc.AwaitsInput, "an NPC shortcut must still show the original automatic line change");
                acceleratedNpc.Tick(false);
            }
            var expectedGate = ages ? 105 : 109;
            for (var update = 0; update < expectedGate; update++)
                unacceleratedNpc.Tick(false);
            Check(acceleratedNpc.AwaitsInput && acceleratedNpc.PublicationIndex == expectedGate && unacceleratedNpc.AwaitsInput &&
                acceleratedNpc.ImageIndex == unacceleratedNpc.ImageIndex && npcCues.SequenceEqual(new byte[] { 0x66 }),
                "the NPC shortcut reaches the original first prompt with its native pixels and sound");
            for (var held = 0; held < 8; held++)
                acceleratedNpc.Tick(false);
            Check(acceleratedNpc.PublicationIndex == expectedGate, "the NPC prompt waits for another fresh press");
            acceleratedNpc.Tick(true);
            Check(acceleratedNpc.PublicationIndex == expectedGate + 1, "the fresh press advances to the next page");

            NativeTextbox OpenShortcutTextbox(string path, Action<byte>? sound = null, byte line = 0)
            {
                using var source = File.OpenRead(path);
                var textbox = NativeTextbox.Read(source, line, playSound: sound);
                textbox.Open();
                return textbox;
            }

            Check(PublicationLength($"{name}-text-{namedId:x4}-name-2-speed-3", (ushort)namedId, "Al") == (ages ? 1125 : 638),
                "native named opening dialogue at speed 4");

            // The same native prompt has different ink and a different input
            // blip when the pending name character was a space.
            var shortcutSource = ages ? 383 : 379;
            var shortcutTarget = ages ? 419 : 415;
            foreach (var player in new[] { "Link", "Li k" })
            {
                var cues = new List<byte>();
                using var pack = File.OpenRead(Path.Combine(directory, $"{name}-text-{namedId:x4}-name-4.ordg"));
                var named = NativeTextbox.Read(pack, (byte)namedId, font, player, cues.Add);
                named.Open();
                for (var update = 0; update < shortcutSource; update++)
                    named.Tick(named.AwaitsInput);
                Check(!named.AwaitsInput, "the native name is still printing");
                cues.Clear();
                named.Tick(true);
                Check(named.AwaitsInput && named.PublicationIndex == shortcutTarget && named.ImageIndex is not null,
                    "named shortcut stops at the original prompt");
                var pixels = named.RenderRgb(named.ImageIndex!.Value);
                var actual = Convert.ToHexStringLower(SHA256.HashData(pixels));
                var expected = (ages, player) switch
                {
                    (true, "Link") => "8cbabcbcae579968e84a2c1ed0f0ca03d70cbd0469dad9b12f0509fac9c45b62",
                    (true, _) => "13844829c70c9b1a097d672092e9bddee45224b8e232b0d68dc25e46d184e369",
                    (false, "Link") => "84be3990908a7351a5a4ae9596a163ff15e1267424deec0d6781a0e27ec9169f",
                    _ => "0f4ee526d84190f7fee5297a01d3a7a2c91d8de3da152af90f91d2528e055e65",
                };
                Check(actual == expected && cues.SequenceEqual(player.Contains(' ') ? new byte[] { 0x66 } : []),
                    "named shortcut matches original glyphs and space-sensitive cue");
                named.Tick(false);
                Check(named.PublicationIndex == shortcutTarget, "named shortcut cannot dismiss the prompt");
            }

            int PublicationLength(string key, ushort line, string? player = null)
            {
                using var pack = File.OpenRead(Path.Combine(directory, key + ".ordg"));
                var text = NativeTextbox.Read(pack, (byte)line, font, player);
                text.Open();
                var updates = 0;
                for (; updates < 4096 && text.IsOpen; updates++)
                    text.Tick(text.AwaitsInput);
                Check(!text.IsOpen, $"native {key} finishes");
                return updates;
            }

            int NamedBlips(string player)
            {
                var count = 0;
                using var line = File.OpenRead(Path.Combine(directory, $"{name}-text-{namedId:x4}-name-4.ordg"));
                var named = NativeTextbox.Read(line, (byte)namedId, font, player, cue => count += cue == 0x66 ? 1 : 0);
                named.Open();
                for (var update = 0; update < 4096 && named.IsOpen; update++)
                    named.Tick(named.AwaitsInput);
                Check(!named.IsOpen, "native named dialogue closes");
                return count;
            }

            void Check(bool success, string detail)
            {
                if (!success)
                    throw new InvalidDataException($"Native {game} textbox audio mismatch: {detail}.");
            }
        }
    }
}
