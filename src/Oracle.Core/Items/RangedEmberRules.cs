namespace Oracle.Core;

/// <summary>Original ranged seed trajectories, bounce geometry, and item-terrain exceptions.</summary>
public sealed class RangedEmberRules
{
    private const int VelocityStart = 6;
    private const int BurnStart = VelocityStart + 32 * 4;
    private const int RecoverAfter = BurnStart + 1;
    private const int AimPeriod = RecoverAfter + 1;
    private const int CollisionLimit = AimPeriod + 1;
    private const int LaunchStart = CollisionLimit + 1;
    private const int TerrainSize = 32 * 256 + 32;
    private readonly byte[] _data;

    public bool CanAim => _data[CollisionLimit] != 0;
    internal int RecoveryFrames => _data[RecoverAfter];
    internal int TurnPeriod => _data[AimPeriod];
    internal int FlameDuration => _data[BurnStart];
    internal int ImpactsUntilBurn => _data[CollisionLimit];
    private int TerrainStart => LaunchStart + (CanAim ? 8 * 3 + 16 + 8 : 4 * 3);

    private RangedEmberRules(byte[] data) => _data = data;

    public static RangedEmberRules Read(Stream source, Game game)
    {
        var data = new byte[LaunchStart + (game == Game.Ages ? 48 : 12) + 6 * TerrainSize];
        source.ReadExactly(data);
        if (!data.AsSpan(0, 5).SequenceEqual("ORER\x02"u8) || data[5] != (byte)game ||
            data[BurnStart] == 0 || (data[CollisionLimit] != 0) != (game == Game.Ages) || source.ReadByte() != -1)
            throw new InvalidDataException("Invalid ranged Ember Seed rules.");
        return new(data);
    }

    internal (WalkingPosition Position, short Z) Launch(WalkingPosition position, int angle)
    {
        var offset = LaunchStart + (CanAim ? angle / 4 : angle / 8) * 3;
        return (Offset(position, offset), (short)((sbyte)_data[offset + 2] << 8));
    }

    internal WalkingPosition Step(WalkingPosition position, int angle)
        => ActorMotion.AddVelocity(position, _data.AsSpan(VelocityStart + angle * 4, 4));

    internal WalkingPosition DiagonalProbe(WalkingPosition position, int angle, bool vertical)
        => Offset(position, LaunchStart + 8 * 3 + angle / 8 * 4 + (vertical ? 0 : 2));

    internal int Bounce(int angle, int collision)
        => collision == 3 ? angle ^ 16 : _data[LaunchStart + 8 * 3 + 16 + angle / 8 * 2 + collision - 1];

    internal sbyte TerrainElevation(byte profile, int angle, byte tile)
        => (sbyte)_data[TerrainStart + profile * TerrainSize + angle * 256 + tile];

    internal bool BurnsOn(byte profile, byte tile)
        => (_data[TerrainStart + profile * TerrainSize + 32 * 256 + tile / 8] & (1 << (tile & 7))) != 0;

    private WalkingPosition Offset(WalkingPosition position, int offset)
        => new(unchecked((ushort)(position.X + ((sbyte)_data[offset + 1] << 8))),
            unchecked((ushort)(position.Y + ((sbyte)_data[offset] << 8))));
}
