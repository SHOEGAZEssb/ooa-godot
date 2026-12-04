using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledIceMotion
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        var linkSpeeds = game switch
        {
            Game.Ages => 0x15d3b,
            Game.Seasons => 0x15c34,
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        using var pack = new MemoryStream();
        pack.Write("ORIC\x01"u8);
        pack.WriteByte((byte)game);
        // Normal and slippery rows of updateLinkSpeed_withParam's native table.
        pack.Write(rom.AsSpan(linkSpeeds, 16));
        var maximumSpeed = rom[linkSpeeds + 15];
        for (byte speed = 5; speed <= maximumSpeed; speed += 5)
            CompiledWalkingData.WriteOffsets(pack, rom, speed);
        return pack.ToArray();
    }
}
