namespace Oracle.Core;

/// <summary>Ordinary Octorok stone (native part $18), separate from the creature that emits it.</summary>
public sealed class OctorokStone : IEnemyRoomProjectile
{
    private bool _hitLink;
    private ProjectileBounce _bounce;
    public WalkingPosition Position { get; private set; }
    public byte Angle { get; private set; }
    public byte State { get; private set; }
    public byte Slot { get; }
    public short Z => _bounce.Height;
    public int BounceRemaining => _bounce.Remaining;
    public bool Active { get; private set; } = true;

    internal OctorokStone(WalkingPosition origin, byte angle, byte slot)
    {
        Position = new((ushort)(origin.X & 0xff00), (ushort)(origin.Y & 0xff00));
        (Angle, Slot) = (angle, slot);
    }

    public void Tick(ActorMotion motion, ReadOnlySpan<byte> collision)
    {
        if (!Active)
            return;
        if (_hitLink)
        {
            Active = false;
            return;
        }

        switch (State)
        {
            case 0:
                State = 1;
                break;
            case 1:
            {
                var cell = ActorMotion.TileCollision(Position, collision);
                // Small field rooms have a fixed camera, as in the paired native traces.
                if (cell == 0xff || unchecked((byte)((Position.X >> 8) + 7)) >= 0xaf ||
                    unchecked((byte)((Position.Y >> 8) + 7)) >= 0x8f)
                {
                    Active = false;
                    break;
                }
                if (motion.BlocksProjectile(Position, cell))
                    State = 2;
                // The native wall test arms the rebound but still advances on this update.
                Position = motion.Step(Position, Angle, speed: 4);
                break;
            }
            case 2:
                State = 3;
                _bounce.Begin();
                Angle ^= 0x10;
                break;
            case 3:
                Active = _bounce.Advance();
                if (Active)
                    Position = motion.Step(Position, Angle, speed: 1);
                break;
        }
    }

    public void CheckContact(SwordBlade blade, WalkingPosition target, LinkVitality link, ActorMotion motion)
    {
        if (!Active || State == 3 || _hitLink || !ContactGeometry.Overlaps(Position, target, 8, 8))
            return;
        _hitLink = link.QueueHit(new(0xfc, ContactGeometry.AngleToward(Position, target, motion.ContactAngles),
            0x22, 0x0f, EnemyContact.Projectile));
    }
}
