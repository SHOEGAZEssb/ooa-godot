using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledObjectWaterHazards
{
    internal static ObjectWaterHazards Import(byte[] rom, Game game)
    {
        var (start, end) = game switch
        {
            Game.Ages => (0x2408, 0x2461),
            Game.Seasons => (0x23c3, 0x244d),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        var native = CompiledCollisionTiles.Import(rom, 0, start, end, maximumValue: 0x42);
        for (var index = 0; index < native.Length; index++)
            native[index] = native[index] != 0 && ((native[index] - 1) & 1) != 0 ? (byte)1 : (byte)0;
        return new(game, native);
    }
}
