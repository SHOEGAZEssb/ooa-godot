using Oracle.Core;

namespace Oracle.Import;

/// <summary>Extract the Level 1 top-down jump impulse and gravity from the pinned games.</summary>
internal static class CompiledFeatherMotion
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        var (item, air) = game switch
        {
            Game.Ages => (0x52f3, 0x5af3),
            Game.Seasons => (0x5134, 0x59e2),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        var feather = rom.AsSpan(5 * 0x4000 + item, 0x60);
        var airborne = rom.AsSpan(4 * 0x4000 + air, 0x90);
        var impulse = feather.IndexOf(new byte[] { 0x01, 0x20, 0xfe });
        var gravity = airborne.IndexOf(new byte[] { 0x0e, 0x20 });
        if (impulse < 0 || gravity < 0)
            throw new InvalidDataException($"{game}: could not locate the native Level 1 jump rules.");
        using var pack = new MemoryStream();
        pack.Write("ORJM\x01"u8);
        pack.WriteByte((byte)game);
        pack.Write(feather.Slice(impulse + 1, 2));
        pack.WriteByte(airborne[gravity + 1]);
        for (byte speed = 5; speed <= 40; speed += 5)
            CompiledWalkingData.WriteOffsets(pack, rom, speed);
        return pack.ToArray();
    }
}
