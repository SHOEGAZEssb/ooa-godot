
namespace Oracles;

/// <summary>PART $46 handler, after the native part-status wrapper.</summary>
internal sealed class SeedShooterEyeStatueState
{
    private readonly byte _subid;
    private readonly byte _activeCounter;
    private readonly Action<int,bool> _setTrigger;

    internal bool Initialized { get; private set; }
    internal byte Counter { get; private set; }
    internal bool Visible { get; private set; }
    private bool Latched => (_subid & 0x80) != 0 && Visible;

    internal SeedShooterEyeStatueState(byte subid, byte activeCounter, Action<int,bool> setTrigger)
    {
        if ((subid & 0x78) != 0 || activeCounter == 0)
            throw new ArgumentOutOfRangeException(nameof(subid),"PART $46 requires a native trigger index and nonzero activation counter.");
        _subid = subid;
        _activeCounter = activeCounter;
        _setTrigger = setTrigger;
    }

    // partCode46 receives NZ for either JUST_HIT or DEAD. Collision acceptance,
    // invincibility and update eligibility belong to the native part wrapper.
    internal void Update(bool nonzeroPartStatus)
    {
        if (nonzeroPartStatus)
        {
            Counter = _activeCounter;
            _setTrigger(_subid & 7,true);
            Visible = true;
        }
        if (Latched) { Initialized = true; return; }
        if (!Initialized)
        {
            Initialized = true;
            return;
        }
        if (Counter != 0) Counter--;
        if (Counter != 0) return;
        if ((_subid & 0x80) == 0) _setTrigger(_subid,false);
        Visible = false;
    }
}
