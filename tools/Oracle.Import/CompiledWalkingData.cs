using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledWalkingData
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        // Pinned symbols in object_code/common/specialObjects/link.s and code/bank0.s.
        var (speedRow, walls, slide) = game switch
        {
            Game.Ages => (0x15d3b, 0x15def, 0x2461),
            Game.Seasons => (0x15c34, 0x15ce0, 0x244d),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };

        // getPositionOffsetForVelocity indexes the bank 3 objectSpeedTable.
        // updateLinkSpeed_standard picks entry 4 for normal, unboosted ground.
        var speed = rom[speedRow + 4];
        var baseOffset = 0xc09b - 0x50 + speed * 16;
        using var pack = new MemoryStream();
        pack.Write("ORWK"u8);
        pack.WriteByte(1);
        pack.WriteByte((byte)game);
        pack.Write(rom.AsSpan(walls, 32));
        pack.Write(rom.AsSpan(slide, 32));
        for (var angle = 0; angle < 32; angle++)
        {
            var index = baseOffset + angle * 2;
            pack.Write(rom.AsSpan(index, 2));
            pack.Write(rom.AsSpan(index + 16, 2));
        }

        return pack.ToArray();
    }
}
