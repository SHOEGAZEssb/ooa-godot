using System.IO.Compression;
using Oracle.Core;

internal static class StatusBarChecks
{
    internal static void Verify(string assets)
    {
        Span<byte> header = stackalloc byte[6];
        foreach (var game in Enum.GetValues<Game>())
        {
            var name = game.ToString().ToLowerInvariant();
            using var packed = File.OpenRead(Path.Combine(assets, $"{name}-hud.orhb"));
            var art = StatusBarArt.Read(packed, game);
            using var reference = File.OpenRead(Path.Combine(assets, $"{name}-hud-test.orht"));
            reference.ReadExactly(header);
            if (!header[..5].SequenceEqual("ORHT\x01"u8) || header[5] != (byte)game)
                throw new InvalidDataException("Invalid native status bar test captures.");
            using var frames = new ZLibStream(reference, CompressionMode.Decompress);
            StatusBarState[] scenarios =
            [
                new(12, 12, 0, InventoryItem.None, 0, InventoryItem.None, 0),
                new(10, 12, 123, InventoryItem.Sword, 1, InventoryItem.Shield, 1),
                new(38, 60, 456, InventoryItem.Sword, 1, InventoryItem.Shield, 1),
                new(12, 12, 987, InventoryItem.Bomb, 1, InventoryItem.SeedSatchel, 1, 0, 47, 3, 47),
            ];
            var expected = new byte[160 * 16 * 2];
            var actual = new byte[expected.Length];
            foreach (var state in scenarios)
            {
                frames.ReadExactly(expected);
                art.Draw(actual, state);
                for (var index = 0; index < expected.Length; index += 2)
                    if (expected[index] != actual[index] || expected[index + 1] != actual[index + 1])
                        throw new InvalidDataException($"{game} native status pixels differ for {state} at ({index / 2 % 160}, {index / 320}): expected {expected[index]:x2}{expected[index + 1]:x2}, got {actual[index]:x2}{actual[index + 1]:x2}.");
            }
            if (frames.ReadByte() >= 0)
                throw new InvalidDataException("Unexpected native status-bar test captures.");
        }
    }
}
