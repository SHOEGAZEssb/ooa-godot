using Oracle.Core;

namespace Oracle.Import;

/// <summary>Extract the native spinner's common tables from each game's pinned ROM.</summary>
internal static class CompiledDungeonSpinners
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        var (turn, animation, script, release) = game switch
        {
            Game.Ages => (0x09 * 0x4000 + 0x4412, 0x15 * 0x4000 + 0x62b7, 0x0b * 0x4000 + 0x49b8, 0x09 * 0x4000 + 0x435b),
            Game.Seasons => (0x08 * 0x4000 + 0x4825, 0x13 * 0x4000 + 0x5c08, 0x0a * 0x4000 + 0x49bc, 0x08 * 0x4000 + 0x476e),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };

        // setcollisionradii and wait 30, immediately before checkcollidedwithlink_onground.
        if (rom[script] != 0x8d || rom[script + 3] != 0xf6)
            throw new InvalidDataException($"{game}: unexpected spinner script setup.");
        // ld l,Interaction.counter1 ; ld (hl),$10 in the turning-to-release handoff.
        var timerOffset = rom.AsSpan(release, 0x2e).IndexOf(new byte[] { 0x2e, 0x46, 0x36, 0x10 });
        if (timerOffset < 0)
            throw new InvalidDataException($"{game}: unexpected forced spinner release.");
        var seeds = new byte[16];
        if (game == Game.Ages)
            rom.AsSpan(0x07 * 0x4000 + 0x4330, 16).CopyTo(seeds);
        else
        {
            // Seasons dungeon setup clears all spinners except the red entrance seed for dungeon 8.
            var setup = rom.AsSpan(0x07 * 0x4000 + 0x415f, 0x38);
            var overrideOffset = setup.IndexOf(new byte[] { 0xfe, 0x08, 0x20, 0x05, 0x3e, 0x01 });
            if (overrideOffset < 0)
                throw new InvalidDataException("Seasons: missing native initial spinner override.");
            seeds[setup[overrideOffset + 1]] = setup[overrideOffset + 5];
        }
        using var pack = new MemoryStream();
        pack.Write("ORSU\x01"u8);
        pack.WriteByte((byte)game);
        pack.Write(seeds);
        pack.Write([rom[script + 1], rom[script + 2], 30, rom[release + timerOffset + 3]]);
        for (var pose = 0; pose < 12; pose++)
            pack.Write([rom[animation + pose * 3], rom[animation + pose * 3 + 2]]);
        pack.Write(rom.AsSpan(turn, 64));
        return pack.ToArray();
    }
}
