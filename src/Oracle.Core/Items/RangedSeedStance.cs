namespace Oracle.Core;

/// <summary>Button and directional state for an equipped ranged seed launcher.</summary>
internal sealed class RangedSeedStance
{
    private int _heading;
    private int _turnCountdown;
    private int _recovery;
    internal bool Aiming { get; private set; }
    internal bool OwnsMovement => Aiming || _recovery != 0;
    internal int AimAngle => _heading * 4;

    internal int? Tick(RangedEmberRules rules, int facing, byte direction, bool newDirection, bool held, bool pressed,
        bool canUse, bool canFire)
    {
        if (!canUse)
        {
            Reset();
            return null;
        }
        if (_recovery != 0)
        {
            _recovery--;
            return null;
        }

        if (!rules.CanAim)
            return pressed && canFire ? LinkWalkPose.FacingFromAngle(facing, direction) * 8 : null;

        var target = direction == 0xff ? -1 : direction / 4;
        if (!Aiming)
        {
            if (pressed && canFire)
            {
                Aiming = true;
                _heading = target < 0 ? facing * 2 : target;
                _turnCountdown = rules.TurnPeriod;
            }
            return null;
        }

        if (!held)
        {
            Aiming = false;
            if (!canFire)
                return null;
            _recovery = rules.RecoveryFrames;
            return AimAngle;
        }

        if (--_turnCountdown <= 0 || newDirection)
            if (target >= 0 && target != _heading)
            {
                _heading = (_heading + (((target - _heading) & 4) == 0 ? 1 : -1)) & 7;
                _turnCountdown = rules.TurnPeriod;
            }
        return null;
    }

    internal void Reset()
        => (Aiming, _heading, _turnCountdown, _recovery) = (false, 0, 0, 0);
}
