namespace Oracle.Core;

/// <summary>Native fixed Sword Masked Moblin body, sword, and directional walk poses.</summary>
public sealed class SwordMoblinResources
{
    public const int Size = 32;
    private const int PoseCount = 8;
    private const int PoseBytes = Size * Size * 4;
    internal const int MovementBytes = SwordPatrolKinematics.ByteCount, TableBytes = MovementBytes + SwordEnemyWeaponShape.TableBytes + 16;
    private readonly byte[] _poses;
    private readonly byte[] _tables;

    private SwordMoblinResources(byte[] header, byte[] tables, byte[] poses)
    {
        (RadiusY, RadiusX, BodyDamage, Health, SwordDamage) = (header[6], header[7], header[8], header[9], header[10]);
        (_tables, _poses) = (tables, poses);
    }

    public byte RadiusY { get; }
    public byte RadiusX { get; }
    public byte BodyDamage { get; }
    public byte Health { get; }
    public byte SwordDamage { get; }
    internal SwordPatrolKinematics Kinematics => new(_tables);
    internal ReadOnlySpan<byte> SwordShape => _tables.AsSpan(MovementBytes, SwordEnemyWeaponShape.TableBytes);
    internal ReadOnlySpan<byte> Guard => _tables.AsSpan(MovementBytes + SwordEnemyWeaponShape.TableBytes, 16);

    /// <summary>Read the native sprite and motion pack for the selected game.</summary>
    public static SwordMoblinResources Read(Stream source, Game game)
    {
        var header = new byte[11];
        source.ReadExactly(header);
        if (!header.AsSpan(0, 4).SequenceEqual("ORSM"u8) || header[4] != 1 || header[5] != (byte)game)
            throw new InvalidDataException("Invalid Sword Masked Moblin pack.");
        var tables = new byte[TableBytes];
        var poses = new byte[PoseCount * PoseBytes];
        source.ReadExactly(tables);
        source.ReadExactly(poses);
        if (source.ReadByte() != -1)
            throw new InvalidDataException("Unexpected bytes after the Sword Masked Moblin pack.");
        return new(header, tables, poses);
    }

    /// <summary>Return the original body-and-sword pixels for a cardinal direction and walk frame.</summary>
    public byte[] Pose(int direction, int frame)
    {
        if ((uint)direction >= 4 || (uint)frame >= 2)
            throw new ArgumentOutOfRangeException(direction is < 0 or > 3 ? nameof(direction) : nameof(frame));
        return _poses.AsSpan((direction * 2 + frame) * PoseBytes, PoseBytes).ToArray();
    }
}
