namespace Oracle.Core;

/// <summary>A native center-limited blade trap, placed from a room's fixed enemy data.</summary>
public sealed class BlueBladeTrap(WalkingPosition position, ActorMotion motion)
{
    private static readonly BodyContact Body = new(4, 4, 0xfc, 0x22, 0x0f);

    public WalkingPosition Position { get; private set; } = position;
    public byte State { get; private set; }
    public byte Angle { get; private set; }
    public byte Cooldown { get; private set; }
    public bool Visible => State != 0;

    internal void Tick(OracleRandom random, WalkingPosition target, ReadOnlySpan<byte> collision)
    {
        switch (State)
        {
            case 0:
                random.Next(); // Shared native enemy initialization.
                State = 8;
                break;
            case 8:
                State = 9;
                goto case 9;
            case 9:
                var dx = (target.X >> 8) - (Position.X >> 8);
                var dy = (target.Y >> 8) - (Position.Y >> 8);
                if (Math.Abs(dx) <= 13)
                    Angle = (byte)(dy < 0 ? 0 : 16);
                else if (Math.Abs(dy) <= 13)
                    Angle = (byte)(dx < 0 ? 24 : 8);
                else
                    break;

                if (!Obstructed(dx, dy, collision) && !motion.TopDownBlocked(Position, Angle, collision))
                    State = 10;
                break;
            case 10:
                Position = motion.MoveTopDown(Position, Angle, ActorMotion.Speed180, collision, out var advanced);
                // The original uses the large-room center even if the trap is placed in a smaller room.
                var distance = (Angle & 8) == 0 ? (Position.Y >> 8) - 88 : (Position.X >> 8) - 120;
                if (!advanced || Math.Abs(distance) <= 7)
                {
                    Angle ^= 16;
                    State = 11;
                }
                break;
            case 11:
                Position = motion.MoveTopDown(Position, Angle, ActorMotion.SpeedC0, collision, out var returned);
                if (!returned)
                    (State, Cooldown) = (12, 16);
                break;
            case 12:
                if (--Cooldown == 0)
                    State = 9;
                break;
        }
    }

    internal void TryContact(WalkingPosition target, LinkVitality link, byte? activeRing = null)
    {
        if (Visible && link.CanBeHit && Body.Hit(Position, target, motion.ContactAngles) is { } hit)
            link.QueueHit(RingContactEffects.BladeTrap(hit, activeRing));
    }

    private bool Obstructed(int dx, int dy, ReadOnlySpan<byte> collision)
    {
        if (Math.Abs(dx) <= 4 && Math.Abs(dy) <= 4)
            return false;

        var horizontal = (Angle & 8) != 0;
        var count = Math.Max(1, Math.Abs(horizontal ? dx : dy) / 16);
        var x = Position.X >> 8;
        var y = Position.Y >> 8;
        for (var index = 0; index < count; index++)
        {
            x = (x + (Angle == 8 ? 16 : Angle == 24 ? -16 : 0)) & 255;
            y = (y + (Angle == 16 ? 16 : Angle == 0 ? -16 : 0)) & 255;
            if (ActorMotion.TileCollision(new((ushort)(x << 8), (ushort)(y << 8)), collision) != 0)
                return true;
        }

        return false;
    }
}
