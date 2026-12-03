using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledEnemySpawnSurfaces
{
    internal static EnemySpawnSurfaces Import(byte[] rom, Game game)
    {
        var (bank, table, limit) = game switch
        {
            Game.Ages => (2, 0x791f, 0x7959),
            Game.Seasons => (0x10, 0x6127, 0x6159),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        var excluded = CompiledCollisionTiles.Import(rom, bank, table, limit, maximumValue: 1);
        for (var index = 0; index < excluded.Length; index++)
            excluded[index] = excluded[index] == 0 ? (byte)0 : (byte)1;
        return new(game, excluded);
    }
}
