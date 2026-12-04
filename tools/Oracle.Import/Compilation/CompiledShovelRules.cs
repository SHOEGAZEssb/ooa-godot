using Oracle.Core;

namespace Oracle.Import;

/// <summary>Extract the native four-way shovel tile probes.</summary>
internal static class CompiledShovelRules
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        var address = game switch
        {
            Game.Ages => 0x4fd5,
            Game.Seasons => 0x4e07,
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        var pack = new byte[14];
        "ORSJ\x01"u8.CopyTo(pack);
        pack[5] = (byte)game;
        rom.AsSpan(5 * 0x4000 + address, 8).CopyTo(pack.AsSpan(6));
        return pack;
    }
}
