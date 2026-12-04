namespace Oracle.Core;

/// <summary>Native Darknut movement, sword combat and the ordinary defeat sequence.</summary>
public sealed class DarknutPatrol
{
    private readonly DarknutMotion _motion;
    private readonly RoomCollision _room;
    private readonly OracleRandom _rng;
    private readonly SwordEnemyGait _gait;
    private bool _justStruck;
    private int _swordProtection;
    private int? _queuedSwordAngle;

    internal DarknutPatrol(DarknutMotion motion, RoomCollision room, WalkingPosition position, OracleRandom random,
        byte subtype, byte roomSlot, byte? startingHealth = null)
    {
        (_motion, _room, _rng, Subtype, RoomSlot) = (motion, room, random, subtype, roomSlot);
        _gait = new(motion.Kinematics, random, position, 20 - 4 * subtype, turnMask: 1);
        Health = startingHealth ?? (subtype == 0 ? 6 : motion.InitialHealth);
    }

    public byte Subtype { get; }
    internal byte RoomSlot { get; }

    public WalkingPosition Position { get => _gait.Position; private set => _gait.Position = value; }
    public int State => _gait.State;
    public int Direction => _gait.Direction;
    public int Angle => _gait.Angle;
    public int Frame => _gait.Frame;
    public int PoseTicks => _gait.PoseTicks;
    public int Countdown => _gait.Countdown;
    public int ChaseCooldown => _gait.ChaseCooldown;
    public ushort RngState => _rng.State;
    public int Health { get; private set; }
    public int Protection { get; private set; }
    public int KnockbackTicks { get; private set; }
    public int KnockbackAngle { get; private set; }
    public bool Defeated => Health == 0;
    public bool Removed => PuffAge >= 0;
    public bool CountsAsEnemy => _defeat.CountsAsEnemy;
    private readonly EnemyDefeatPuff _defeat = new();
    internal EnemyDefeatPuff Defeat => _defeat;
    public int PuffAge => _defeat.Age;
    public int? PuffFrame => _defeat.Frame;
    public int PuffPalette(int frameCounter) => _defeat.Palette(frameCounter);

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
    public void Tick(WalkingPosition link, ReadOnlySpan<byte> collision = default)
    {
        if (AdvanceDefeat())
            return;
        if (collision.IsEmpty)
            collision = _room.Tiles;
        if (_justStruck || KnockbackTicks > 0)
            Recoil(collision);
        else
            _gait.Tick(link, collision);

        FinishTick();
    }

    /// <summary>Advance the damage response without autonomous movement, for collision fixtures.</summary>
    public void TickRecoil()
    {
        if (AdvanceDefeat())
            return;
        Recoil(_room.Tiles);
        FinishTick();
    }

    private bool AdvanceDefeat()
    {
        if (!Defeated || _justStruck || KnockbackTicks > 0)
            return false;
        _defeat.Advance();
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

    private void Recoil(ReadOnlySpan<byte> collision)
    {
        if (_justStruck)
        {
            _justStruck = false;
            return;
        }

        if (KnockbackTicks == 0)
            return;
        KnockbackTicks--;
        var moved = _motion.Move(Position, KnockbackAngle, chasing: false, collision, recoiling: true);
        Position = moved.Position;
        if (!moved.Moved)
            KnockbackTicks = 0;
    }

}
