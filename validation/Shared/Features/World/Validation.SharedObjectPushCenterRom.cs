namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private static void ValidateSharedObjectPushCenterRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            bool ages = game == OracleGame.Ages;
            var native = new LinkCollisionRom(bankedStack: true, game: game);
            int centeredEntry = ages ? 0x1fee : 0x1fac;
            int directionEntry = ages ? 0x1fa2 : 0x1f60;
            native[ages ? 0xffae : 0xffac] = 0x40;
            const int slot = 0xd040;
            foreach (var center in new[] { new Vector2(72.5f, 120.5f), new Vector2(3.75f, 252.5f) })
            {
                native[slot + 0x0b] = (byte)Mathf.FloorToInt(center.Y);
                native[slot + 0x0d] = (byte)Mathf.FloorToInt(center.X);
                for (int dy = -42; dy <= 42; dy++)
                for (int dx = -42; dx <= 42; dx++)
                {
                    var point = center + new Vector2(dx + 0.125f, dy + 0.125f);
                    native[0xd00b] = (byte)(Mathf.FloorToInt(point.Y) & 0xff);
                    native[0xd00d] = (byte)(Mathf.FloorToInt(point.X) & 0xff);
                    native.Call(centeredEntry, bank: 0, speed: 4);
                    bool centered = (native[0xc201] & 0x10) != 0;
                    FailIf(OracleObjectMath.ObjectCenteredOnEitherAxis(center, point, 4) != centered,
                        $"{game}: native push centering {center}/{point} differs.");
                    native.Call(directionEntry, bank: 0, angle: 0x28);
                    bool within = (native[0xc201] & 0x10) != 0;
                    bool actual = OracleObjectMath.TryObjectDirectionWithinDistance(center, point, 0x28, out int direction);
                    FailIf(actual != within || actual && direction * 2 != native[0xc200],
                        $"{game}: native push direction {center}/{point} differs.");
                }
            }
        }
    }
}
