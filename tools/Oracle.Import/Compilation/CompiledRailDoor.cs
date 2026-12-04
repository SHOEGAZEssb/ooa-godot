using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledRailDoor
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        // interactionCode1e@shutterTiles, @interleaveDoorTile, and the four native door scripts.
        var (table, timing, scripts) = game switch
        {
            Game.Ages => (0x20818, 0x20749, 0x30742),
            Game.Seasons => (0x2074e, 0x20686, 0x2c72b),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        var countdown = rom.AsSpan(timing, 45).IndexOf(new byte[] { 0x2e, 0x46, 0x36, 0x06 });
        if (countdown < 0)
            throw new InvalidDataException("Missing the native shutter interleave delay.");
        using var pack = new MemoryStream();
        pack.Write("ORRD\x01"u8);
        pack.WriteByte((byte)game);
        pack.WriteByte(rom[timing + countdown + 3]);
        for (var direction = 0; direction < 4; direction++)
        {
            pack.Write(rom.AsSpan(table + 24 + direction * 2, 2));
            pack.Write(rom.AsSpan(scripts + direction * 7 + 1, 2));
        }
        return pack.ToArray();
    }
}
