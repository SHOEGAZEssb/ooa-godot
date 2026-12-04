using Oracle.Core;

namespace Oracle.Import;

internal static class CompiledWalkingData
{
    internal static byte[] Import(byte[] rom, Game game)
    {
        // Pinned symbols in object_code/common/specialObjects/link.s and code/bank0.s.
        var (speedRow, walls, slide, directions, collisionStripes) = game switch
        {
            Game.Ages => (0x15d3b, 0x15def, 0x2461, 0x140fe, 0x14e8),
            Game.Seasons => (0x15c34, 0x15ce0, 0x244d, 0x140e2, 0x14d6),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };

        // getPositionOffsetForVelocity indexes the bank 3 objectSpeedTable.
        // updateLinkSpeed_standard picks entry 4 for normal, unboosted ground.
        using var pack = new MemoryStream();
        pack.Write("ORWK"u8);
        pack.WriteByte(6);
        pack.WriteByte((byte)game);
        pack.Write(rom.AsSpan(walls, 32));
        pack.Write(rom.AsSpan(slide, 32));
        WriteOffsets(pack, rom, rom[speedRow + 4]);

        // The native decoder reads all 16 indices, even opposite directions.
        // On these builds the last index falls through to $af, also a stop angle.
        pack.Write(rom.AsSpan(directions, 16));
        pack.Write(rom.AsSpan(collisionStripes, 16));
        // The slow entries apply to pits and ordinary slopes/stairs.
        WriteOffsets(pack, rom, rom[speedRow + 2]);
        WriteOffsets(pack, rom, rom[speedRow + 3]);
        WriteOffsets(pack, rom, 0x32); // Native Link knockback speed $140.
        return pack.ToArray();
    }
    internal static byte[] ImportActorMotion(byte[] rom, Game game)
    {
        using var pack = new MemoryStream();
        pack.Write("ORFL"u8);
        pack.WriteByte(6);
        pack.WriteByte((byte)game);
        // Shared side-view enemy shape, used by native flying boundary reflection.
        pack.Write(rom.AsSpan(0x3425e, 64));
        foreach (var speed in new byte[] { 5, 10, 20, 30, 0x50, 0x28, 0x3c })
            WriteOffsets(pack, rom, speed);
        pack.Write(rom.AsSpan(game == Game.Ages ? 0x1f05 : 0x1ec3, 64));
        pack.Write(rom.AsSpan(game == Game.Ages ? 0x14e8 : 0x14d6, 16));
        pack.Write(rom.AsSpan(game == Game.Ages ? 0x1519 : 0x1507, 16));
        pack.Write(rom.AsSpan(0x3429e, 64)); // Common top-down terrain probe offsets.
        return pack.ToArray();
    }

    internal static byte[] ImportFlipperMotion(byte[] rom, Game game)
    {
        using var pack = new MemoryStream();
        pack.Write("ORFI\x01"u8);
        pack.WriteByte((byte)game);
        for (byte speed = 5; speed <= 20; speed += 5)
            WriteOffsets(pack, rom, speed);
        return pack.ToArray();
    }

    internal static void WriteOffsets(Stream pack, byte[] rom, byte speed)
    {
        var baseOffset = 0xc09b - 0x50 + speed * 16;
        for (var angle = 0; angle < 32; angle++)
        {
            var index = baseOffset + angle * 2;
            pack.Write(rom.AsSpan(index, 2));
            pack.Write(rom.AsSpan(index + 16, 2));
        }
    }
}
