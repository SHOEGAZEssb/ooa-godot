using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledWarpSurfaces
{
    internal static WarpSurfaces Import(byte[] rom, Game game)
    {
        var (start, end) = game switch
        {
            Game.Ages => (0x6238, 0x626e),
            Game.Seasons => (0x60e8, 0x613a),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        return new(game, CompiledCollisionTiles.Import(rom, 1, start, end, maximumValue: 1));
    }
}
