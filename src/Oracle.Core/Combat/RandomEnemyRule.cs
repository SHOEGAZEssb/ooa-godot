namespace Oracle.Core;

/// <summary>A native random-enemy object record.</summary>
public readonly record struct RandomEnemyRule(byte Room, byte Flags, byte Enemy, byte Subtype)
{
    public int Count => Flags >> 5;
    public bool RemembersDefeat => (Flags & 1) == 0;
    public bool CanSpawnOnSolids => (Flags & 4) != 0;
}
