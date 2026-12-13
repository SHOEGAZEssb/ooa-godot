namespace Oracles;

/// <summary>Object.angle uses $00-$1f clockwise from up (constants/common/directions.s).</summary>
public static class ObjectAngle
{
    public const int FullTurn = 0x20;
    public const int Mask = FullTurn - 1;
    public const int CardinalMask = 0x18;
    public const int HalfTurn = FullTurn / 2;
    // constants/common/directions.s: ANGLE_UP
    public const int Up = 0x00;
    // constants/common/directions.s: ANGLE_RIGHT
    public const int Right = 0x08;
    // constants/common/directions.s: ANGLE_DOWN
    public const int Down = 0x10;
    // constants/common/directions.s: ANGLE_LEFT
    public const int Left = 0x18;
}
