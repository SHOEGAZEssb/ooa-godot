
namespace Oracles;

public sealed partial class ValidationRoot
{
    [Godot.IgnoreMember]
    private void ValidateNativeScreenBoundaryRom()
    {
        foreach (var game in new[] { OracleGame.Ages, OracleGame.Seasons })
        {
            bool ages = game == OracleGame.Ages;
            int cameraY = ages ? 0xffaa : 0xffa8;
            int cameraX = ages ? 0xffac : 0xffaa;
            int activeType = ages ? 0xffae : 0xffac;
            var rom = new LinkCollisionRom(game:game);
            foreach (int pool in new[] { 0x00, 0x40 })
            foreach (int camera in new[] { 0, 8, 80, 248 })
            foreach (bool horizontal in new[] { false, true })
            for (int coordinate = 0; coordinate < 256; coordinate++)
            {
                int x = horizontal ? coordinate : (camera + 32) & 255;
                int y = horizontal ? (camera + 32) & 255 : coordinate;
                rom[cameraY] = rom[cameraX] = (byte)camera;
                rom[activeType] = (byte)pool;
                rom.Word(0xd10a + pool, y * 256 + 0x80);
                rom.Word(0xd10c + pool, x * 256 + 0x40);
                rom.Call(ages ? 0x2184 : 0x2142, bank: 0, objectPage: 0xd1);
                Vector2 screen = new(x - camera + 0.25f, y - camera + 0.5f);
                FailIf(OracleObjectMath.IsInsideOriginalScreenBoundary(screen) != ((rom[0xc201] & 0x10) != 0),
                    $"{game} bank0.objectCheckWithinScreenBoundary pool {pool:x2}, camera {camera:x2}/YX={y:x2}{x:x2}: shared predicate differs from native unsigned bounds.");
            }
        }
    }
}
