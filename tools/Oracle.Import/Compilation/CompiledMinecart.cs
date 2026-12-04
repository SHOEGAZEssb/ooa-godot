using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledMinecart
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        // Original interactionCode16 states 0/1/2 and minecartCheckCollisions@trackData.
        var (parked, push, mount, track) = game switch
        {
            Game.Ages => (0x2058d, 0x205bc, 0x20605, 0x19783),
            Game.Seasons => (0x20447, 0x20476, 0x204bf, 0x196cd),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        var airborne = CompiledFeatherMotion.Import(rom, game);
        var impulse = rom.AsSpan(push, mount - push).IndexOf(new byte[] { 0x2e, 0x14, 0x36 });
        if (impulse < 0)
            throw new InvalidDataException("Could not locate the native minecart jump impulse.");
        using var pack = new MemoryStream();
        pack.Write("ORMC\x02"u8);
        pack.WriteByte((byte)game);
        pack.WriteByte(rom[parked + 14]);
        pack.WriteByte(rom[parked + 7]);
        pack.WriteByte(rom[parked + 16]);
        pack.WriteByte(rom[push + impulse + 3]);
        pack.WriteByte(rom[push + impulse + 6]);
        pack.WriteByte(rom[mount + 5]);
        pack.WriteByte(airborne[8]);
        // The native next-tile check recognizes a contiguous run of minecart doors.
        pack.WriteByte(rom[track + 66]);
        pack.WriteByte(rom[track + 68]);
        pack.Write(rom.AsSpan(track, 64));
        return pack.ToArray();
    }
}
