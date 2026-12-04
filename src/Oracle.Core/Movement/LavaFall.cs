namespace Oracle.Core;

public enum LavaFallPhase : byte { None, Sinking, Hidden, Recovering }

/// <summary>Native lava entry animation followed by the same local recovery as ordinary pits.</summary>
internal sealed class LavaFall(int sinkUpdates, int hideUpdates, int recoverUpdates, int entryProtection)
{
    private readonly LocalTerrainRecovery _recovery = new();
    private bool _sinking;
    internal int Frame { get; private set; }
    internal LavaFallPhase Phase => _sinking ? LavaFallPhase.Sinking : _recovery.Phase switch
    {
        LocalRecoveryPhase.Hidden => LavaFallPhase.Hidden,
        LocalRecoveryPhase.Recovering => LavaFallPhase.Recovering,
        _ => LavaFallPhase.None,
    };

    internal void Begin(LinkVitality vitality)
    {
        (_sinking, Frame) = (true, 0);
        vitality.BeginTerrainHazard(entryProtection);
    }

    internal WalkingPosition Advance(WalkingPosition position, WalkingPosition checkpoint, LinkVitality vitality)
    {
        if (_sinking)
        {
            if (++Frame < sinkUpdates)
                return position;
            _sinking = false;
            return _recovery.Begin(position, checkpoint, hideUpdates, recoverUpdates);
        }
        _recovery.Advance(vitality);
        return position;
    }
}
