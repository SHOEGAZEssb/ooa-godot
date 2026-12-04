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
        VerifyLine(Game.Seasons, 0x0c04, "I", 832, "2e94f657940312a8ef6ab99774227bb0d25140d08c7272b2b301f143ad4cefe9");
        VerifyLine(Game.Seasons, 0x0c04, "Tim", 840, "37f1037258d4fb96d62279224e23ec2656c8800706e5d7682f28cd106b91930a");
        VerifyLine(Game.Seasons, 0x0c06, "Tim", 1154, "4a143a0b540e0735044c257058adc4275a99770ec13d4d516bba9e54d3bf881a");
        VerifyLine(Game.Seasons, 0x0c06, "WWWWW", 1178, "b22d1f77e2b10adaaf3a34d7df3aba6fb4b1612d67499fe1e0c14436b87022d2");

        void VerifyLine(Game game, ushort line, string player, int frames, string hash)
        {
            var name = game.ToString().ToLowerInvariant();
            using var fontBytes = File.OpenRead(Path.Combine(directory, name + ".ornf"));
            using var template = File.OpenRead(Path.Combine(directory, $"{name}-text-{line:x4}-name-{player.Length}.ordg"));
            var font = DialogueFont.Read(fontBytes, game);
            var textbox = NativeTextbox.Read(template, (byte)line, font, player);
            if (textbox.FollowsPlayer != (game == Game.Seasons && line is 0x0c04 or 0x0c06))
                throw new InvalidDataException($"Named {game} text {line:x4} uses the wrong placement rule.");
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
                throw new InvalidDataException($"Named {game} text {line:x4}/{player.Length} differs: {ticks} native frames, hash {actual}.");
        }
    }
}
