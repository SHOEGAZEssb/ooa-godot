namespace Oracle.Core;

[Flags]
internal enum BraceletStep : byte { Hold = 0, Walk = 1, TryGrab = 2, Lift = 4, Throw = 8 }

/// <summary>Native button edge and animation clocks, independent of tile or movement ownership.</summary>
internal sealed class BraceletAction
{
    internal const int ThrowFrames = 9;
    private const int PullDuration = 11;
    private const int LiftDuration = 13;
    private bool _aHeld;
    private bool _activate;
    private int _pullTicks;
    private int _liftTicks;

    internal BraceletStage Stage { get; private set; }
    internal int? ThrowFrame { get; private set; }
    internal int LiftPose => Stage switch
    {
        BraceletStage.Grabbing => _pullTicks == 0 ? 0 : _pullTicks + 2,
        BraceletStage.Lifting => 13 + _liftTicks,
        _ => throw new InvalidOperationException("No lifting pose outside the lift sequence."),
    };

    internal sbyte StoneHeight(int facing, int walkFrame) => Stage switch
    {
        BraceletStage.Lifting => _liftTicks < 7 ? (sbyte)-8 : _liftTicks < 11 ? (sbyte)-6 : (sbyte)-13,
        BraceletStage.Carrying => CarryHeight(facing, walkFrame),
        _ => 0,
    };

    internal static sbyte CarryHeight(int facing, int walkFrame)
        => ((facing & 1) != 0 && (walkFrame & 1) == 0) ? (sbyte)-14 : (sbyte)-13;

    internal BraceletStep Advance(bool held, bool pull, bool canKeepGrip)
    {
        var activate = _activate;
        var pressed = held && !_aHeld;
        _activate = pressed && Stage == BraceletStage.Free && ThrowFrame is null;
        _aHeld = held;

        switch (Stage)
        {
            case BraceletStage.Free:
                if (ThrowFrame is { } throwing)
                {
                    if (throwing + 1 < ThrowFrames)
                    {
                        ThrowFrame = throwing + 1;
                        return BraceletStep.Hold;
                    }
                    ThrowFrame = null;
                }
                return activate && held ? BraceletStep.Walk | BraceletStep.TryGrab : BraceletStep.Walk;
            case BraceletStage.Grabbing:
                if (!held || !canKeepGrip)
                {
                    _pullTicks = 0;
                    Stage = BraceletStage.Free;
                    return BraceletStep.Walk;
                }
                if (!pull)
                    _pullTicks = 0;
                else if (++_pullTicks == PullDuration)
                {
                    _liftTicks = 0;
                    Stage = BraceletStage.Lifting;
                    return BraceletStep.Lift;
                }
                return BraceletStep.Hold;
            case BraceletStage.Lifting:
                if (++_liftTicks != LiftDuration)
                    return BraceletStep.Hold;
                Stage = BraceletStage.Carrying;
                return BraceletStep.Walk;
            case BraceletStage.Carrying:
                if (!pressed)
                    return BraceletStep.Walk;
                Stage = BraceletStage.Free;
                ThrowFrame = 0;
                return BraceletStep.Throw;
            default:
                throw new InvalidOperationException($"Unsupported bracelet state {Stage}.");
        }
    }

    internal void GrabAfterWalk() => Stage = BraceletStage.Grabbing;
}
