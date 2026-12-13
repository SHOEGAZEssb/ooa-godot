
namespace Oracles;

/// <summary>Inputs to initTextbox describe the displayed scene, which can lack a live Link object.</summary>
internal readonly record struct DialogueScreenContext(
    byte LinkY, byte CameraY, byte ScreenOffsetY, byte ScrollY)
{
    internal bool IsGameplay { get; init; }

    internal static DialogueScreenContext Gameplay(float linkY, float cameraY = 0) =>
        new(ToByte(linkY), ToByte(cameraY), 0,
            unchecked((byte)(ToByte(cameraY) - OracleRoomData.GameplayScreenTop))) { IsGameplay = true };

    internal static DialogueScreenContext FullScreen(float linkY) =>
        new(ToByte(linkY), 0, 0, 0);

    internal int AutomaticPosition => ((LinkY - CameraY) & 0xff) < 0x48 ? 2 : 0;

    internal int ScreenY(int tilemapY) =>
        (tilemapY + ((CameraY + ScreenOffsetY + 4) & 0xf8) - ScrollY) & 0xff;

    private static byte ToByte(float coordinate) =>
        unchecked((byte)Mathf.FloorToInt(coordinate));
}
