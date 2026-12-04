namespace Oracle.Core;

/// <summary>Shared cardinal patrol, notice delay and timed chase used by sword enemies.</summary>
internal sealed class SwordEnemyGait(SwordPatrolKinematics motion, OracleRandom random, WalkingPosition position,
    int initialChaseCooldown, int turnMask)
{
    internal WalkingPosition Position { get; set; } = position;
    internal int State { get; private set; }
    internal int Direction { get; private set; }
    internal int Angle { get; private set; }
    internal int Frame { get; private set; }
    internal int PoseTicks { get; private set; } = 1;
    internal int Countdown { get; private set; }
    internal int ChaseCooldown { get; private set; }

    internal void Tick(WalkingPosition link, ReadOnlySpan<byte> collision)
    {
        switch (State)
        {
            case 0:
                // Standard initialization consumes one draw before choosing a heading.
                random.Next();
                Angle = random.Next().Output & 0x18;
                FaceAngle();
                State = 8;
                Countdown = 1;
                ChaseCooldown = initialChaseCooldown;
                return;
            case 8:
                Wander(link, collision);
                return;
            case 9:
                if (--Countdown == 0)
                {
                    Countdown = 96;
                    State = 10;
                }
                return;
            case 10:
                Chase(link, collision);
                return;
        }
    }

    private void Wander(WalkingPosition link, ReadOnlySpan<byte> collision)
    {
        if (ChaseCooldown > 0)
            ChaseCooldown--;
        if (ChaseCooldown == 0 && Math.Abs((Position.X >> 8) - (link.X >> 8)) <= 40 &&
            Math.Abs((Position.Y >> 8) - (link.Y >> 8)) <= 40)
        {
            State = 9;
            Countdown = 16;
            Angle = motion.AngleToward(Position, link);
            FaceAngle();
            return;
        }

        Countdown = (Countdown - 1) & 255;
        if (Countdown == 0)
        {
            var draw = random.Next();
            Countdown = 80 + (draw.High & 63);
            Angle = (draw.Low & 7) == 0 ? (motion.AngleToward(Position, link) + 4) & 24
                : random.Next().Output & 24;
            FaceAngle();
            return;
        }

        var moved = motion.Move(Position, Angle, chasing: false, collision);
        Position = moved.Position;
        if (!moved.Moved)
        {
            var walls = motion.Walls(Position, Angle, collision);
            if (walls != 0)
            {
                Angle = ((walls & 3) != 0, (walls & 12) != 0) switch
                {
                    (true, true) => (Angle + 16) & 31,
                    (true, false) => -Angle & 31,
                    _ => (16 - Angle) & 31,
                };
                FaceAngle();
                return;
            }
        }

        Animate();
    }

    private void Chase(WalkingPosition link, ReadOnlySpan<byte> collision)
    {
        if (--Countdown == 0)
        {
            State = 8;
            Angle = (Angle + 4) & 24;
            FaceAngle();
            ChaseCooldown = initialChaseCooldown;
            Animate();
            return;
        }

        if ((Countdown & turnMask) == 0)
        {
            var target = motion.AngleToward(Position, link);
            if (Angle != target)
                Angle = (Angle + (((Angle - target) & 31) < 16 ? -1 : 1)) & 31;
            FaceAngle();
        }

        Position = motion.Move(Position, Angle, chasing: true, collision).Position;
        Animate();
        Animate();
    }

    private void FaceAngle()
    {
        var direction = motion.Animation(Angle);
        if (direction >= 4)
        {
            var difference = unchecked((byte)(direction - Direction));
            if (difference == 7 || unchecked((byte)(difference - 3)) < 2)
                return;
            direction = ((Angle + 4) & 24) >> 3;
        }

        if (Direction == direction)
            return;
        Direction = direction;
        Frame = 0;
        PoseTicks = 12;
    }

    private void Animate()
    {
        if (--PoseTicks == 0)
        {
            Frame ^= 1;
            PoseTicks = 12;
        }
    }
}
