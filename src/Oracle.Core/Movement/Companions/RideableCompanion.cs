namespace Oracle.Core;

public enum CompanionRidePhase { Waiting, Mounting, Riding, Dismounting, Recovering }

/// <summary>Grounded approach and mounted movement driven by the original special-object rules.</summary>
public sealed class RideableCompanion
{
    private static ReadOnlySpan<sbyte> ProbeOffsets => [-5, -3, 0, 7, 13, -7, 0, 7, -11, -9, 9, 0, -9, 11, 9, 0];
    private static ReadOnlySpan<byte> SpecialCollision => [0, 0xff, 3, 0xc0, 0xc3, 0xc3, 0xc3, 0, 0, 0xff, 3, 0xc0, 0xc1, 0xc1, 0xff, 0];
    private short _verticalSpeed;
    private byte _angle = 0xff;
    private byte _mountFraction;
    private bool _dismountRequested;

    internal RideableCompanion(WalkingPosition position) => Position = position;

    public CompanionRidePhase Phase { get; private set; }
    public WalkingPosition Position { get; private set; }
    public int Direction { get; private set; } = 2;
    public int AirAge { get; private set; }
    public short LinkElevation { get; private set; }
    public bool InWater { get; private set; }
    public int AnimationAge { get; private set; }

    internal static RideableCompanion RiddenFixture(WalkingPosition position, int facing)
        => new(position) { Phase = CompanionRidePhase.Riding, Direction = facing };

    internal void Relocate(WalkingPosition position) => Position = position;

    internal bool TryMount(WalkingPosition rider)
    {
        if (Phase != CompanionRidePhase.Waiting || !WithinMountDistance(rider))
            return false;
        Phase = CompanionRidePhase.Mounting;
        AirAge = 0;
        _verticalSpeed = LinkElevation = -0x1c0;
        return true;
    }

    internal WalkingPosition AdvanceMount(WalkingPosition rider)
    {
        if (_verticalSpeed >= 0 && (LinkElevation >> 8) >= -4)
        {
            Phase = CompanionRidePhase.Riding;
            _angle = 0xff;
            AnimationAge = 0;
            _mountFraction = unchecked((byte)LinkElevation);
            LinkElevation = 0;
            return Position;
        }
        AirAge++;
        // The native mount nudges the integral bytes independently without changing the fractions.
        static ushort Nudge(ushort from, ushort to) => (ushort)(from + 0x100 * Math.Sign((to >> 8) - (from >> 8)));
        _verticalSpeed += 0x20;
        LinkElevation += _verticalSpeed;
        return new(Nudge(rider.X, Position.X), Nudge(rider.Y, Position.Y));
    }

    internal void RequestDismount() => _dismountRequested = !InWater;

    internal bool TryDismount(out WalkingPosition rider)
    {
        rider = default;
        if (!_dismountRequested)
            return false;
        _dismountRequested = false;
        Phase = CompanionRidePhase.Dismounting;
        AirAge = 0;
        _verticalSpeed = -0x1e0;
        LinkElevation = (short)(-0x800 + _mountFraction);
        rider = new((ushort)(Position.X & 0xff00), (ushort)(Position.Y & 0xff00));
        return true;
    }

    internal bool AdvanceDismount()
    {
        if (LinkElevation == 0)
        {
            Phase = CompanionRidePhase.Recovering;
            return false;
        }
        _verticalSpeed += 0x20;
        LinkElevation = (short)Math.Min(0, LinkElevation + _verticalSpeed);
        AirAge++;
        return true;
    }

    internal void AllowRemountWhenClear(WalkingPosition rider)
    {
        if (Phase == CompanionRidePhase.Recovering && !WithinMountDistance(rider))
            Phase = CompanionRidePhase.Waiting;
    }

    private bool WithinMountDistance(WalkingPosition rider) =>
        Math.Abs((Position.X >> 8) - (rider.X >> 8)) + Math.Abs((Position.Y >> 8) - (rider.Y >> 8)) < 9;

    internal void Ride(byte angle, GroundWalking walking, ActorMotion motion, ReadOnlySpan<byte> collisions,
        Func<int, byte> metatileAt, ObjectWaterHazards hazards, byte collisionProfile, Func<WalkingPosition, WalkingPosition> clamp)
    {
        if (angle < 32)
        {
            var direction = angle >> 3;
            if (angle != _angle)
            {
                _angle = angle;
                AnimationAge = direction == Direction ? AnimationAge + 1 : 0;
                Direction = direction;
                return;
            }

            var walls = ScanWalls(Position, motion.Game, collisions, metatileAt);
            Position = clamp(walking.StepAtVelocity(Position, angle, walls,
                motion.VelocityAtNativeSpeed(InWater ? (byte)0x28 : (byte)0x1e)).Position);
            AnimationAge++;
        }

        var water = hazards.IsWater(collisionProfile, metatileAt(RoomTerrain.TileUnder(Position)));
        if (water && metatileAt(RoomTerrain.TileAt(Position)) is 0xfe or 0xff)
            Position = clamp(Position with { Y = (ushort)(Position.Y + 0xc0) });
        if (water != InWater)
        {
            InWater = water;
            Direction = (_angle >> 3) & 3;
            AnimationAge = 0;
        }
    }

    private static byte ScanWalls(WalkingPosition position, Game game, ReadOnlySpan<byte> collisions, Func<int, byte> metatileAt)
    {
        var y = position.Y >> 8;
        var x = position.X >> 8;
        var result = 0;
        var offsets = ProbeOffsets;
        var vines = game == Game.Ages ? 0xd4 : 0xdd;
        for (var index = 0; index < offsets.Length; index += 2)
        {
            y = (y + offsets[index]) & 255;
            x = (x + offsets[index + 1]) & 255;
            var cell = (y & 0xf0) | (x >> 4);
            var blocked = true;
            if ((uint)cell < collisions.Length)
            {
                var tile = metatileAt(cell);
                blocked = tile is < 0xfe && (tile == vines + 1 || tile == vines + 2 ||
                    RoomCollision.BlocksProbe(tile == vines ? (byte)3 : collisions[cell], x, y, SpecialCollision));
            }
            result = (result << 1) | (blocked ? 1 : 0);
        }
        return (byte)result;
    }
}
