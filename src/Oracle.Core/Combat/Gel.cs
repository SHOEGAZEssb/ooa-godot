namespace Oracle.Core;

public enum GelPhase : byte { Entering, Idle = 8, Inching, Crouching, Hopping, Attached = 13 }

/// <summary>Ordinary Gels pursue Link, attach on contact, and hop away when shaken loose.</summary>
public sealed class Gel(WalkingPosition spawn, ActorMotion motion, byte roomSlot = 0)
{
    public WalkingPosition Position { get; private set; } = spawn;
    public GelPhase Phase { get; private set; }
    public byte Angle { get; private set; }
    public int Timer { get; private set; }
    public short Z { get; private set; }
    public short VelocityZ { get; private set; }
    private const int BodyRadius = 2;
    private bool _justStruck;
    public int Health { get; private set; } = 1;
    public int Protection { get; private set; }
    public EnemyDefeatPuff Defeat { get; } = new(roomSlot);
    public bool Visible => Phase != GelPhase.Entering && Defeat.Age < 0;
    public int LatchTimer { get; private set; }
    public bool CanAttach { get; private set; } = true;
    public bool DrawAboveLink { get; private set; }
    private bool _pendingAttachment;
    private int Animation { get; set; }
    private int AnimationAge { get; set; }
    private int PoseDuration => Animation == 0 ? 8 : 4;
    private int PoseCount => Animation == 4 ? 4 : 2;
    public int Pose => Animation + AnimationAge / PoseDuration;
    public int PoseRemaining => PoseDuration - AnimationAge % PoseDuration;

    public bool TrySword(SwordBlade blade)
    {
        if (Health == 0 || !Visible || Phase == GelPhase.Attached || !CanAttach ||
            !blade.HitsActor(Position, BodyRadius, BodyRadius, Z >> 8))
            return false;
        Health = Math.Max(0, Health - blade.HealthDamage);
        Protection = 32;
        _justStruck = true;
        return true;
    }

    /// <summary>Queue an original body attachment without touching Link's health.</summary>
    public bool TryAttach(WalkingPosition link)
    {
        const int combinedRadius = BodyRadius + 6;
        if (Health == 0 || !CanAttach || !Visible || !ContactGeometry.OverlapsHeight(Z >> 8, 0) ||
            !ContactGeometry.Overlaps(Position, link, combinedRadius, combinedRadius))
            return false;
        CanAttach = false;
        Timer = 96; // Native contact writes the actor counter before the latch update.
        _pendingAttachment = true;
        return true;
    }

    /// <summary>Advance the actor and publish any control restrictions for the next update.</summary>
    public LinkRestrictions Tick(OracleRandom random, WalkingPosition target, ReadOnlySpan<byte> collisions,
        int frame = 0, bool newButtons = false, byte linkAngle = 0xff)
    {
        if (Health == 0 && !_justStruck)
        {
            Defeat.Advance();
            return LinkRestrictions.None;
        }
        // The native hit event gets one final AI update; Gel has no recoil.
        _justStruck = false;
        Protection = Math.Max(0, Protection - 1);
        if (_pendingAttachment)
        {
            _pendingAttachment = false;
            Phase = GelPhase.Attached;
            LatchTimer = 120;
            (Animation, AnimationAge) = (4, 0);
            DrawAboveLink = false;
            return LinkRestrictions.None;
        }
        var restrictions = LinkRestrictions.None;
        switch (Phase)
        {
            case GelPhase.Entering:
                random.Next(); // The native actor initializer allocates a per-object seed.
                Idle();
                return LinkRestrictions.None;
            case GelPhase.Idle:
                if (--Timer != 0)
                    break;
                if ((random.Next().Output & 7) == 0)
                {
                    (Phase, Timer) = (GelPhase.Crouching, 48);
                    (Animation, AnimationAge) = (2, 0);
                    return LinkRestrictions.None;
                }
                (Phase, Timer) = (GelPhase.Inching, 8);
                AimAt(target);
                break;
            case GelPhase.Inching:
                Position = motion.StepOnGround(Position, Angle, hopping: false, collisions);
                if (--Timer == 0)
                    Idle();
                break;
            case GelPhase.Crouching:
                if (--Timer != 0)
                    break;
                BeginHop(ContactGeometry.AngleToward(Position, target, motion.ContactAngles));
                return LinkRestrictions.None;
            case GelPhase.Hopping:
                Position = motion.StepOnGround(Position, Angle, hopping: true, collisions);
                Z = (short)(Z + VelocityZ);
                if (Z < 0)
                    VelocityZ += 0x28;
                else
                {
                    Z = 0;
                    Idle();
                    CanAttach = true;
                }
                return LinkRestrictions.None;
            case GelPhase.Attached:
                Position = new((ushort)((target.X & 0xff00) | (Position.X & 255)),
                    (ushort)((target.Y & 0xff00) | (Position.Y & 255)));
                if (LatchTimer == 0 || --LatchTimer == 0)
                {
                    LatchTimer = 0;
                    BeginHop((linkAngle & 0x80) != 0 ? (byte)(random.Next().Output & 31) : (byte)(linkAngle ^ 16));
                    DrawAboveLink = false;
                    return LinkRestrictions.None;
                }
                if (newButtons)
                    LatchTimer = LatchTimer < 3 ? 1 : LatchTimer - 3;
                if ((LatchTimer & 3) == 0)
                    DrawAboveLink = !DrawAboveLink;
                restrictions = LinkRestrictions.Sword;
                if ((frame & 1) != 0)
                    restrictions |= LinkRestrictions.Movement;
                break;
        }
        AnimationAge = (AnimationAge + 1) % (PoseCount * PoseDuration);
        return restrictions;
    }

    private void BeginHop(byte angle)
    {
        Phase = GelPhase.Hopping;
        VelocityZ = -0x200;
        Angle = angle;
        (Animation, AnimationAge) = (0, 0);
    }

    private void Idle() => (Phase, Timer) = (GelPhase.Idle, 16);

    private void AimAt(WalkingPosition target)
        => Angle = ContactGeometry.AngleToward(Position, target, motion.ContactAngles);
}
