namespace Oracle.Core;

/// <summary>The linked sword part's native center and radii for the current body pose.</summary>
internal readonly record struct SwordEnemyWeaponShape(WalkingPosition Center, byte Y, byte X)
{
    internal const int TableBytes = 20;

    internal static SwordEnemyWeaponShape At(ReadOnlySpan<byte> table, WalkingPosition body, int angle, int frame)
    {
        var direction = ((angle + 4) & 24) >> 3;
        var offset = direction * 4 + frame * 2;
        var x = (body.X >> 8) + unchecked((sbyte)table[offset + 1]);
        var y = (body.Y >> 8) + unchecked((sbyte)table[offset]);
        var radii = 16 + (direction & 1) * 2;
        return new(new(unchecked((ushort)(x << 8)), unchecked((ushort)(y << 8))), table[radii], table[radii + 1]);
    }
}
