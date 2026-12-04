namespace Oracle.Core;

internal enum LocalRecoveryPhase : byte { None, Hidden, Recovering }

/// <summary>Ordinary respawn after a terrain animation: hide, apply damage, then restore input.</summary>
internal sealed class LocalTerrainRecovery
{
    private int _remaining;
    private int _recovery;
    internal LocalRecoveryPhase Phase { get; private set; }

    internal WalkingPosition Begin(WalkingPosition position, WalkingPosition checkpoint, int hidden, int recovery)
    {
        Phase = LocalRecoveryPhase.Hidden;
        (_remaining, _recovery) = (hidden, recovery);
        return new((ushort)((checkpoint.X & 0xff00) | (position.X & 0xff)),
            (ushort)((checkpoint.Y & 0xff00) | (position.Y & 0xff)));
    }

    internal void Advance(LinkVitality vitality)
    {
        if (Phase == LocalRecoveryPhase.Hidden && --_remaining == 0)
        {
            Phase = LocalRecoveryPhase.Recovering;
            _remaining = _recovery;
            vitality.TakeTerrainRespawnDamage();
        }
        else if (Phase == LocalRecoveryPhase.Recovering && --_remaining == 0)
            Phase = LocalRecoveryPhase.None;
    }
}
