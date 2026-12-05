using Oracle.Core;
using System.Security.Cryptography;

internal static class NamedDialogueChecks
{
    internal static void Verify(string directory)
    {
        // Hash each visible publication in order, independently captured with
        // real name letters in the original ROM before template compilation.
        VerifyLine(Game.Ages, 0x0102, "I", 1466, "d3c90970d7f8cd07e6ff4f24e79de4db5afa1d33c2e7836ce4ca7280833209d6");
        VerifyLine(Game.Ages, 0x0102, "Tim", 1482, "472d247a0d22828e864211f491b122dc8d6bcc6016c5b3d459252fc61504fc29");
        VerifyLine(Game.Ages, 0x0102, "iiiii", 1498, "9d5f248075b9d6618b0b6f5347f51fd3770720ddc310f1101c5753df5aa78f58");
        VerifyLine(Game.Ages, 0x0106, "A", 147, "94de62dd38848284c9c5c788cabaae1a83d6d2a656a58a4c82c5de9f99fe5c5b");
        VerifyLine(Game.Seasons, 0x0c04, "I", 832, "2e94f657940312a8ef6ab99774227bb0d25140d08c7272b2b301f143ad4cefe9");
        VerifyLine(Game.Seasons, 0x0c04, "Tim", 840, "37f1037258d4fb96d62279224e23ec2656c8800706e5d7682f28cd106b91930a");
        VerifyLine(Game.Seasons, 0x0c06, "Tim", 1154, "4a143a0b540e0735044c257058adc4275a99770ec13d4d516bba9e54d3bf881a", fastInput: true);
        VerifyLine(Game.Seasons, 0x0c06, "WWWWW", 1178, "b22d1f77e2b10adaaf3a34d7df3aba6fb4b1612d67499fe1e0c14436b87022d2");

        VerifyLine(Game.Seasons, 0x0c14, "Tim", 43, "c53038a66c7a645fe981217fb4e8413be59e399d02c808e925abcbcdc4093489");
        VerifyLine(Game.Ages, 0x2a00, "A", 714, "394a4abc583b9d591b877d3db71f486ff638b2347b9286cbeb2dc89788b007e2", fastInput: true);
        VerifyLine(Game.Seasons, 0x0c17, "A", 1140, "e77894b310fb8d2145145e26a06282bbda30ff3ee5cfa29cb8a03515280bdc66", fastInput: true);
        VerifyLine(Game.Ages, 0x2a00, "ABCDE", 384, "bf71c985c04798a3671187b5b7d042a7290931bca9a904e378dde55ea69900d4", speed: 4);
        VerifyLine(Game.Seasons, 0x0c17, "ABCDE", 618, "61969ea85cbd7feae305def615fdf329e7c2a08d7637b1a6ee8d9448f4637bde", speed: 4);
        VerifyLine(Game.Ages, 0x2a22, "A", 483, "b2472c0df07f91e407c36204a2bd35af17ca428ee0fa8562eccee3649a19bd07", fastInput: true);
        VerifyLine(Game.Ages, 0x1d22, "A", 559, "2cd9f37849bc08a3385066bde4a3431597c2b4c034949125ca2472f7d0b88c77");
        VerifyLine(Game.Ages, 0x5601, "A", 553, "0b69773caedfcd6eb26d169b7b5c17a83fa226aa7142c2069475ecf46bb12783");

        void VerifyLine(Game game, ushort line, string player, int frames, string hash, bool fastInput = false, int speed = 2)
        {
            var name = game.ToString().ToLowerInvariant();
            var suffix = speed == 2 ? "" : $"-speed-{speed}";
            using var fontBytes = File.OpenRead(Path.Combine(directory, name + ".ornf"));
            using var template = File.OpenRead(Path.Combine(directory, $"{name}-text-{line:x4}-name-{player.Length}{suffix}.ordg"));
            var font = DialogueFont.Read(fontBytes, game);
            var textbox = NativeTextbox.Read(template, (byte)line, font, player);
            if (textbox.FollowsPlayer != (game == Game.Seasons && line is 0x0c04 or 0x0c06))
                throw new InvalidDataException($"Named {game} text {line:x4} uses the wrong placement rule.");
            VerifyFrames(textbox, frames, hash, $"Named {game} text {line:x4}/{player.Length}");
            if (!fastInput)
                return;

            textbox.Open();
            while (textbox.IsOpen && !textbox.AwaitsInput)
                textbox.Tick(false);
            var prompt = textbox.PublicationIndex;
            var promptImage = textbox.ImageIndex;
            textbox.Open();
            for (var age = 0; age < 10; age++)
                textbox.Tick(false);
            var updates = 0;
            while (!textbox.AwaitsInput && updates < 32)
                textbox.Tick(updates++ == 0);
            if (!textbox.AwaitsInput || textbox.PublicationIndex != prompt || textbox.ImageIndex != promptImage ||
                prompt <= 10 + updates)
                throw new InvalidDataException($"Named {game} text {line:x4} doesn't preserve its native prompt shortcut.");
        }
    }

    internal static void VerifyOpeningShortcuts(string directory)
    {
        Verify(Game.Ages, 0x0106, 9, 113, [0x66], "6dc94c3c86d49598751e4b50040c51ebdd8bad578595f0f003d9e941191dd3b3");
        Verify(Game.Seasons, 0x0c06, 1, 65, [], "39cbc3510caabd9f74b03e27a85c11867ba82494260db87474c99b47639dd861");

        void Verify(Game game, ushort line, int updates, int prompt, byte[] cues, string pixels)
        {
            var name = game.ToString().ToLowerInvariant();
            using var font = File.OpenRead(Path.Combine(directory, name + ".ornf"));
            using var template = File.OpenRead(Path.Combine(directory, $"{name}-text-{line:x4}-name-1.ordg"));
            var sounds = new List<byte>();
            var textbox = NativeTextbox.Read(template, (byte)line, DialogueFont.Read(font, game), "A", sounds.Add);
            textbox.Open();
            for (var age = 0; age < 10; age++)
                textbox.Tick(false);
            sounds.Clear();
            if (textbox.AwaitsInput)
                throw new InvalidDataException($"Named {game} text {line:x4} reached its prompt before the press.");
            for (var age = 0; age < updates; age++)
            {
                textbox.Tick(age == 0);
                if (textbox.AwaitsInput != (age == updates - 1))
                    throw new InvalidDataException($"Named {game} text {line:x4} missed the original shortcut timing.");
            }
            if (textbox.PublicationIndex != prompt || !sounds.SequenceEqual(cues) || textbox.ImageIndex is not int image ||
                Convert.ToHexStringLower(SHA256.HashData(textbox.RenderRgb(image))) != pixels)
                throw new InvalidDataException($"Named {game} text {line:x4} reached the wrong native prompt.");
        }
    }

    internal static void VerifySlowOpeningDialogue(string directory)
    {
        VerifyFallback("ages", 0x0110, 354, "e99b3340da8c1c551b870d3e9091c1a6e2cb1818315c8d3de6a29e9879964763");
        VerifyFallback("seasons", 0x2500, 5431, "6dd6136f1e1eb32b6377f49a0464f003c476c8ccbd0ba480559dc3f8ff7cfc13");

        using var fontBytes = File.OpenRead(Path.Combine(directory, "seasons.ornf"));
        using var namedSource = File.OpenRead(Path.Combine(directory, "seasons-text-2500-name-3-speed-0.ordg"));
        var named = NativeTextbox.Read(namedSource, 0, DialogueFont.Read(fontBytes, Game.Seasons), "Tim");
        VerifyFrames(named, 5417, "4a535fdba102850d7d49d2c3ea823c4991e182e0d49526bb2dc2b7f2e9daabee",
            "Seasons slow named dialogue $2500");

        void VerifyFallback(string game, ushort line, int frames, string hash)
        {
            using var source = File.OpenRead(Path.Combine(directory, $"{game}-text-{line:x4}-speed-0.ordg"));
            VerifyFrames(NativeTextbox.Read(source, (byte)line), frames, hash, $"{game} slow fallback ${line:x4}");
        }
    }

    private static void VerifyFrames(NativeTextbox textbox, int frames, string hash, string name)
    {
        using var trace = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        textbox.Open();
        var ticks = 0;
        while (textbox.ImageIndex is int index)
        {
            trace.AppendData(textbox.RenderRgb(index));
            textbox.Tick(textbox.AwaitsInput);
            ticks++;
        }
        var actual = Convert.ToHexStringLower(trace.GetHashAndReset());
        if (ticks != frames || actual != hash)
            throw new InvalidDataException($"{name} differs: {ticks} native frames, hash {actual}.");
    }
}
