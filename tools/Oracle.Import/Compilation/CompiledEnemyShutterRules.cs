using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledEnemyShutterRules
{
    internal static EnemyShutterRules ImportAges(ReadOnlySpan<byte> rom)
    {
        var rules = new EnemyShutterRule[4];
        for (var direction = 0; direction < rules.Length; direction++)
        {
            var tiles = rom.Slice(0x20828 + direction * 2, 2);
            var script = rom.Slice(0x306fe + direction * 10, 5);
            if (tiles[0] != 0xa0 || tiles[1] != 0x78 + direction ||
                script[0] != 0x8d || script[3] != 0x89 || script[4] != 0x10 + direction * 2)
                throw new InvalidDataException("Ages: unexpected directional enemy shutter controller.");
            rules[direction] = new(tiles[1], tiles[0], script[1], script[2]);
        }
        return new(rules);
    }
}
