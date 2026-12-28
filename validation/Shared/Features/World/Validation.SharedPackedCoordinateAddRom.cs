namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateSharedPackedCoordinateAddRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            var native = new LinkCollisionRom(game: game);
            int entry = game == OracleGame.Ages ? 0x23a7 : 0x2362;
            foreach (int x in new[] { 0, 0x48, 0x58, 0xff })
            foreach (int y in new[] { 0, 0x08, 0x38, 0xf0, 0xff })
            foreach (byte dx in new byte[] { 0, 1, 0x10, 0xf0, 0xff })
            foreach (byte dy in new byte[] { 0, 1, 0x10, 0xf0, 0xff })
            {
                native.Word(0xd0b2, (x << 8) | y);
                native.Word(0xc2a0, (dx << 8) | dy);
                native.Call(entry, bank: 0, objectOffset: 0xb2, dataAddress: 0xc2a0);
                Vector2 actual = OracleObjectMath.AddPackedPosition(new(x, y), dy, dx);
                FailIf(actual != new Vector2(native[0xd0b3], native[0xd0b2]),
                    $"{game}: add16BitRefs at ({x},{y}) + ${dx:x2},${dy:x2} returned {actual}, native ({native[0xd0b3]},{native[0xd0b2]}).");
            }
        }
    }
}
