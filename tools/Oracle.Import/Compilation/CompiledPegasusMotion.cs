using Oracle.Core;

namespace Oracle.Import;

/// <summary>Extract the native Pegasus Satchel duration and boosted ground velocities.</summary>
internal static class CompiledPegasusMotion
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        var (seed, movement) = game switch
        {
            Game.Ages => (0x4f67, 0x15d3b),
            Game.Seasons => (0x4d99, 0x15c34),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
        var activation = rom.AsSpan(5 * 0x4000 + seed, 24);
        var setCounter = activation.IndexOf(new byte[] { 0x3e, 0x03, 0x32, 0x36, 0xc0 });
        if (setCounter < 0)
            throw new InvalidDataException($"{game}: could not find the native Pegasus counter.");
        using var pack = new MemoryStream();
        pack.Write("ORPG\x01"u8);
        pack.WriteByte((byte)game);
        pack.WriteByte(activation[setCounter + 4]);
        pack.WriteByte(activation[setCounter + 1]);
        for (var index = 5; index <= 7; index++)
            CompiledWalkingData.WriteOffsets(pack, rom, rom[movement + index]);
        return pack.ToArray();
    }
}
