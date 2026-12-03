namespace Oracle.Core;

/// <summary>Native Darknut movement, sword combat and the ordinary defeat sequence.</summary>
public sealed class DarknutPatrol
{
    private readonly DarknutMotion _motion;
    private readonly RoomCollision _room;
    private ushort _rng;
    private bool _justStruck;
    private int _swordProtection;
    private int? _queuedSwordAngle;

    internal DarknutPatrol(DarknutMotion motion, RoomCollision room, DarknutSpawn spawn, ushort seed, byte? startingHealth = null)
    {
        _motion = motion;
        _room = room;
        Position = new WalkingPosition((ushort)(spawn.X << 8), (ushort)(spawn.Y << 8));
        _rng = seed;
        Health = startingHealth ?? motion.InitialHealth;
    }

    public WalkingPosition Position { get; private set; }
    public int State { get; private set; }
    public int Direction { get; private set; }
    public int Angle { get; private set; }
    public int Frame { get; private set; }
    public int PoseTicks { get; private set; } = 1;
    public int Countdown { get; private set; }
    public int ChaseCooldown { get; private set; }
    public ushort RngState => _rng;
    public int Health { get; private set; }
    public int Protection { get; private set; }
    public int KnockbackTicks { get; private set; }
    public int KnockbackAngle { get; private set; }
    public bool Defeated => Health == 0;
    public bool Removed => PuffAge >= 0;
    public int PuffAge { get; private set; } = -1;
    public int? PuffFrame => PuffAge switch
    {
        < 0 or >= 19 => null,
        0 => 0,
        < 3 => 1,
        < 5 => 2,
        < 9 => 3,
        < 13 => 4,
        < 17 => 5,
        _ => 6,
    };

    // The part starts with palette bit zero and toggles on even native ticks.
    public int PuffPalette(int frameCounter)
        => ((frameCounter / 2) - ((frameCounter - PuffAge - 1) / 2)) & 1;

    public LinkHit? ContactWith(WalkingPosition link, SwordImpact outgoing = SwordImpact.None) => State == 0 || Defeated ? null
        : _motion.ContactHit(Position, Angle, Frame, link, outgoing);

    public SwordImpact ReceiveSword(SwordBlade blade, WalkingPosition link, out byte recoilTicks, out byte recoilAngle)
    {
        recoilTicks = 0;
        recoilAngle = 0;
        if (State == 0 || Defeated)
            return SwordImpact.None;

        var result = SwordImpact.None;
        if (Protection == 0 && !_justStruck && KnockbackTicks == 0 &&
            !_motion.Guards(Direction, _motion.AngleToward(Position, link)) &&
            _motion.DamageFromSword(blade, Position) is var damage && damage != 0)
        {
            Health = Math.Max(0, Health - (256 - damage));
            Protection = _motion.HurtProtection;
            KnockbackTicks = _motion.HurtKnockback;
            KnockbackAngle = _motion.AngleToward(Position, link) ^ 16;
            _justStruck = true;
            result |= SwordImpact.Hit;
        }

        if (_swordProtection == 0 && !Defeated &&
            _motion.ClashAngle(Position, Angle, Frame, link, blade) is { } clash)
        {
            _swordProtection = _motion.ClashProtection;
            _queuedSwordAngle = clash ^ 16;
            recoilAngle = (byte)clash;
            recoilTicks = _motion.LinkClashKnockback;
            result |= SwordImpact.Clash;
        }

        return result;
    }

    /// <summary>Advance the enemy and then its sword part, in native order.</summary>
    public void Tick(WalkingPosition link)
    {
        if (AdvanceDefeat())
            return;
        if (_justStruck || KnockbackTicks > 0)
            Recoil();
        else
            TickMovement(link);

        FinishTick();
    }

    /// <summary>Advance the damage response without autonomous movement, for collision fixtures.</summary>
    public void TickRecoil()
    {
        if (AdvanceDefeat())
            return;
        Recoil();
        FinishTick();
    }

    private bool AdvanceDefeat()
    {
        if (!Defeated || _justStruck || KnockbackTicks > 0)
            return false;
        PuffAge = Math.Min(19, PuffAge + 1);
        return true;
    }

    private void FinishTick()
    {
        Protection = Decay(Protection);
        _swordProtection = Decay(_swordProtection);
        if (_queuedSwordAngle is { } angle)
        {
            if (Protection == 0)
                Protection = _swordProtection;
            KnockbackAngle = angle;
            KnockbackTicks = _motion.ClashKnockback;
            _queuedSwordAngle = null;
        }
    }

    private static int Decay(int value) => value >= 128 ? (value + 1) & 255 : Math.Max(0, value - 1);

    private void Recoil()
    {
        if (_justStruck)
        {
            _justStruck = false;
            return;
        }

        if (KnockbackTicks == 0)
            return;
        KnockbackTicks--;
        var moved = _motion.Move(Position, KnockbackAngle, chasing: false, _room.Tiles, recoiling: true);
        Position = moved.Position;
        if (!moved.Moved)
            KnockbackTicks = 0;
    }

    private void TickMovement(WalkingPosition link)
    {
        switch (State)
        {
            case 0:
                // The room's item-drop producer and Darknut each draw once in
                // enemyStandardUpdate before the Darknut chooses its heading.
                NextRandom();
                NextRandom();
                Angle = NextRandom().Output & 0x18;
                FaceAngle();
                State = 8;
                Countdown = 1;
                ChaseCooldown = 16;
                return;
            case 8:
                Wander(link);
                return;
            case 9:
                if (--Countdown == 0)
                {
                    Countdown = 96;
                    State = 10;
                }
                return;
            case 10:
                Chase(link);
                return;
        }
    }

    private void Wander(WalkingPosition link)
    {
        if (ChaseCooldown > 0)
            ChaseCooldown--;
        if (ChaseCooldown == 0 && Math.Abs((Position.X >> 8) - (link.X >> 8)) <= 40 &&
            Math.Abs((Position.Y >> 8) - (link.Y >> 8)) <= 40)
        {
            State = 9;
            Countdown = 16;
            Angle = _motion.AngleToward(Position, link);
            FaceAngle();
            return;
        }

        Countdown = (Countdown - 1) & 255;
        if (Countdown == 0)
        {
            var random = NextRandom();
            Countdown = 80 + (random.High & 63);
            Angle = (random.Low & 7) == 0 ? (_motion.AngleToward(Position, link) + 4) & 24
                : NextRandom().Output & 24;
            FaceAngle();
            return;
        }

        var moved = _motion.Move(Position, Angle, chasing: false, _room.Tiles);
        Position = moved.Position;
        if (!moved.Moved)
        {
            var walls = _motion.Walls(Position, Angle, _room.Tiles);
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

    private void Chase(WalkingPosition link)
    {
        if (--Countdown == 0)
        {
            State = 8;
            Angle = (Angle + 4) & 24;
            FaceAngle();
            ChaseCooldown = 16;
            Animate();
            return;
        }

        if ((Countdown & 1) == 0)
        {
            var target = _motion.AngleToward(Position, link);
            if (Angle != target)
                Angle = (Angle + (((Angle - target) & 31) < 16 ? -1 : 1)) & 31;
            FaceAngle();
        }

        Position = _motion.Move(Position, Angle, chasing: true, _room.Tiles).Position;
        Animate();
        Animate();
    }

    private void FaceAngle()
    {
        var direction = _motion.Animation(Angle);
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

    private (int Output, int High, int Low) NextRandom()
    {
        var triple = unchecked((ushort)(_rng * 3));
        var high = triple >> 8;
        var output = (high + (_rng & 255)) & 255;
        _rng = (ushort)((high << 8) | output);
        return (output, high, triple & 255);
    }
}
