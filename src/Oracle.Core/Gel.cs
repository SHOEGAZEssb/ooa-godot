namespace Oracle.Core;

public enum GelPhase : byte { Entering, Idle = 8, Inching, Crouching, Hopping }

/// <summary>Ordinary Gels wait, inch toward the enemy target, or wind up and hop.</summary>
public sealed class Gel(WalkingPosition spawn, ActorMotion motion)
{
    public WalkingPosition Position { get; private set; } = spawn;
    public GelPhase Phase { get; private set; }
    public byte Angle { get; private set; }
    public int Timer { get; private set; }
    public short Z { get; private set; }
    public short VelocityZ { get; private set; }
    private int Animation { get; set; }
    private int AnimationAge { get; set; }
    private int PoseDuration => Animation == 2 ? 4 : 8;
    public int Pose => Animation + (AnimationAge / PoseDuration & 1);
    public int PoseRemaining => PoseDuration - AnimationAge % PoseDuration;

    public void Tick(OracleRandom random, WalkingPosition target, ReadOnlySpan<byte> collisions)
    {
        switch (Phase)
        {
            case GelPhase.Entering:
                random.Next(); // The native actor initializer allocates a per-object seed.
                Idle();
                return;
            case GelPhase.Idle:
                if (--Timer != 0)
                    break;
                if ((random.Next().Output & 7) == 0)
                {
                    (Phase, Timer) = (GelPhase.Crouching, 48);
                    (Animation, AnimationAge) = (2, 0);
                    return;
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
                Phase = GelPhase.Hopping;
                VelocityZ = -0x200;
                (Animation, AnimationAge) = (0, 0);
                AimAt(target);
                return;
            case GelPhase.Hopping:
                Position = motion.StepOnGround(Position, Angle, hopping: true, collisions);
                Z = (short)(Z + VelocityZ);
                if (Z < 0)
                    VelocityZ += 0x28;
                else
                {
                    Z = 0;
                    Idle();
                }
                return;
        }
        AnimationAge = (AnimationAge + 1) % (2 * PoseDuration);
    }

    private void Idle() => (Phase, Timer) = (GelPhase.Idle, 16);

    private void AimAt(WalkingPosition target)
        => Angle = ContactGeometry.AngleToward(Position, target, motion.ContactAngles);
}
