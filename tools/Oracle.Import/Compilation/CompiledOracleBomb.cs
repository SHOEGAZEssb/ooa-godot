using Oracle.Core;

namespace Oracle.Import;

/// <summary>Extract item movement and tile sweep data for the Oracle games' inventory bomb.</summary>
internal static class CompiledOracleBomb
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        var (weight, release, sweep, animation, aim) = game switch
        {
            Game.Ages => (0x64ba, 0x6402, 0x5682, 0x6798, 0x1f05),
            Game.Seasons => (0x6258, 0x61a0, 0x551f, 0x6536, 0x1ec3),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        const int Bank = 6 * 0x4000;
        var pack = new byte[42 + 35 + 64];
        "ORBU\x02"u8.CopyTo(pack);
        pack[5] = (byte)game;
        pack[6] = rom[Bank + weight];
        // The native table uses overlapping pairs, indexed by facing rather than facing * 2.
        for (var facing = 0; facing < 4; facing++)
            rom.AsSpan(Bank + release + facing, 2).CopyTo(pack.AsSpan(7 + facing * 2));
        rom.AsSpan(Bank + sweep, 27).CopyTo(pack.AsSpan(15));
        // Animation $01 first installs the explosion; the original radius is still four.
        // Subsequent animation parameters update the radius, or disable collision with bit 6.
        var radius = pack.AsSpan(42, 35);
        radius[0] = 4;
        var frame = 1;
        var program = 7 * 0x4000 + animation - 0x4000;
        while (frame < radius.Length)
        {
            var duration = rom[program];
            var parameter = rom[program + 2];
            if (duration == 0 || duration > radius.Length - frame || (parameter & 0x80) != 0)
                throw new InvalidDataException("Bomb collision animation does not match the fixed explosion length.");
            radius.Slice(frame, duration).Fill((byte)((parameter & 0x40) != 0 ? 0 : parameter & 0x1f));
            frame += duration;
            program += 3;
        }
        rom.AsSpan(aim, 64).CopyTo(pack.AsSpan(77));
        return pack;
    }
}
