using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledWarpSurfaces
{
    internal static WarpSurfaces Import(byte[] rom, Game game)
    {
        var (start, end, facing) = game switch
        {
            Game.Ages => (0x6238, 0x626e, 0x4a88),
            Game.Seasons => (0x60e8, 0x613a, 0x4a41),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        return new(game, CompiledCollisionTiles.Import(rom, 1, start, end, maximumValue: 1),
            CompiledCollisionTiles.Import(rom, 5, facing, facing + 0x13, maximumValue: 3));
    }
}
