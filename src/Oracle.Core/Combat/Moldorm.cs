namespace Oracle.Core;

/// <summary>An ordinary Moldorm head and its two delayed followers.</summary>
public sealed class Moldorm
{
    private readonly Follower[] _tails;
    private readonly EnemyDamageResponse _damage;
    private readonly BodyContact _body;
    private readonly ActorMotion _motion;
    private int _turn = 2;

    internal Moldorm(WalkingPosition start, MoldormResources resources, ActorMotion motion, byte placementBit)
    {
        Position = start;
        _tails = [new(start), new(start)];
        _damage = new(resources.Health, placementBit);
        _body = resources.Body;
        _motion = motion;
    }

    public WalkingPosition Position { get; private set; }
    public byte State { get; private set; }
    public byte Angle { get; private set; }
    public byte Pose { get; private set; }
    internal byte Countdown { get; private set; }
    public bool Visible => State >= 8 && Defeat.Age < 0;
    internal int Health => _damage.Health;
    public EnemyDefeatPuff Defeat => _damage.Defeat;
    public WalkingPosition TailPosition(int index) => _tails[index].Position;

    internal bool TrySword(SwordBlade blade, WalkingPosition target)
        => Visible && _damage.TryStrike(blade, Position, target, _body, _motion.ContactAngles);

    internal void TryContact(WalkingPosition target, LinkVitality link)
    {
        if (Visible && _damage.Health > 0 && link.CanBeHit &&
            _body.Hit(Position, target, _motion.ContactAngles) is { } hit)
        {
            link.QueueHit(hit);
            _damage.ContactLanded();
        }
    }

    internal void Tick(OracleRandom random, ReadOnlySpan<byte> collision)
    {
        switch (State)
        {
            case 0:
                // Native object initialization consumes RNG for the spawner
                // and the three newly allocated enemies.
                for (var index = 0; index < 4; index++)
                    random.Next();
                State = 8;
                return;
            case 8:
                State = 9;
                Countdown = 8;
                Angle = (byte)(random.Next().Output & 31);
                UpdatePose();
                return;
        }

        var position = Position;
        if (_damage.Advance(ref position, _motion, collision, grounded: true))
            Position = position;
        else
            AdvanceHead(random, collision);

        if (!Visible)
            return;
        var parent = Position;
        foreach (var tail in _tails)
            parent = tail.Follow(parent);
    }

    private void AdvanceHead(OracleRandom random, ReadOnlySpan<byte> collision)
    {
        if (--Countdown == 0)
        {
            Countdown = 8;
            Angle = (byte)((Angle + _turn) & 31);
            if ((random.Next().Output & 15) == 0)
                _turn = -_turn;
        }

        (Position, Angle) = _motion.BounceAndWalk(Position, Angle, collision, onePixelSpeed: true);
        UpdatePose();
    }

    private void UpdatePose() => Pose = (byte)(((Angle + 2) & 28) >> 2);

    private sealed class Follower(WalkingPosition start)
    {
        private readonly (int X, int Y)[] _deltas = new (int, int)[8];
        private WalkingPosition _parent = start;
        private int _index;
        internal WalkingPosition Position { get; private set; } = start;

        internal WalkingPosition Follow(WalkingPosition parent)
        {
            _deltas[_index] = ((parent.X >> 8) - (_parent.X >> 8), (parent.Y >> 8) - (_parent.Y >> 8));
            _index = (_index + 1) & 7;
            _parent = parent;
            var (dx, dy) = _deltas[_index];
            Position = new(unchecked((ushort)(Position.X + (dx << 8))), unchecked((ushort)(Position.Y + (dy << 8))));
            return Position;
        }
    }
}
