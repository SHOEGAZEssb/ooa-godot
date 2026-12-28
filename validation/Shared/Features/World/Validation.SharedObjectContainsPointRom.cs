namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private static void ValidateSharedObjectContainsPointRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            var native = new LinkCollisionRom(bankedStack: true, game: game);
            int entry = game == OracleGame.Ages ? 0x1be1 : 0x1ba7;
            const int slot = 0xd040;
            foreach (var center in new[] { new Vector2(72.5f, 88.75f), new Vector2(3.75f, 252.5f) })
            foreach (var radius in new[] { new Vector2I(10, 10), new Vector2I(6, 12) })
            {
                native[slot + 0x0b] = (byte)Mathf.FloorToInt(center.Y);
                native[slot + 0x0d] = (byte)Mathf.FloorToInt(center.X);
                native[slot + 0x26] = (byte)radius.Y;
                native[slot + 0x27] = (byte)radius.X;
                for (int dy = -radius.Y - 1; dy <= radius.Y + 1; dy++)
                for (int dx = -radius.X - 1; dx <= radius.X + 1; dx++)
                {
                    var point = center + new Vector2(dx + 0.125f, dy + 0.125f);
                    native.Call(entry, bank: 0, speed: Mathf.FloorToInt(point.Y) & 0xff,
                        angle: Mathf.FloorToInt(point.X) & 0xff);
                    bool expected = (native[0xc201] & 0x10) != 0;
                    FailIf(OracleObjectMath.ObjectContainsPoint(center, point, radius.X, radius.Y) != expected,
                        $"{game}: native point containment at {center}/{point}, radii {radius} differs.");
                }
            }
        }
    }
}
