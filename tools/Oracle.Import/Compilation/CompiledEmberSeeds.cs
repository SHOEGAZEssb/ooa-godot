using Oracle.Core;

namespace Oracle.Import;

/// <summary>Compile the native Satchel offsets and Ember/torch hitbox profiles in either game.</summary>
internal static class CompiledEmberSeeds
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        var (offsets, init, fall, attributes, partData) = game switch
        {
            Game.Ages => (0x4d69, 0x4ced, 0x4dab, 0x65b3, 0x60cd),
            Game.Seasons => (0x4d30, 0x4cc3, 0x4d55, 0x6351, 0x6103),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        const int itemBank = 6 * 0x4000;
        const int partBank = 0x3e * 0x4000;
        var initializer = rom.AsSpan(itemBank + init, offsets - init);
        var falling = rom.AsSpan(itemBank + fall, 38);
        var velocity = initializer.IndexOf(new byte[] { 0x01, 0xe0, 0xff });
        var gravity = falling.IndexOf(new byte[] { 0x0e, 0x1c });
        if (velocity < 0 || gravity < 0)
            throw new InvalidDataException($"{game}: missing native Ember Seed elevation constants.");
        using var pack = new MemoryStream();
        pack.Write("ORET\x01"u8);
        pack.WriteByte((byte)game);
        pack.Write(rom.AsSpan(itemBank + offsets, 12));
        pack.Write(initializer.Slice(velocity + 1, 2));
        pack.WriteByte(falling[gravity + 1]);
        pack.WriteByte(rom[itemBank + attributes + 0x20 * 4 + 1]);
        pack.WriteByte(rom[partBank + partData + 6 * 7]);
        return pack.ToArray();
    }
}
