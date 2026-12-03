namespace Oracle.Core;

/// <summary>A native fixed-position enemy record, in room object order.</summary>
public readonly record struct PositionedEnemyPlacement(byte Room, byte Flags, byte Enemy, byte Subtype, byte Y, byte X)
{
    public WalkingPosition Position => new((ushort)(X << 8), (ushort)(Y << 8));
}
