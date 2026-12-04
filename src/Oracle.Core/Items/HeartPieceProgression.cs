namespace Oracle.Core;

/// <summary>Shared heart-piece counter, textbox effects and one-time container conversion.</summary>
internal sealed class HeartPieceProgression
{
    private bool _applied;
    internal int Count { get; private set; }
    internal int AwardNumber { get; private set; }

    internal void Load(int count)
    {
        if (count is < 0 or > 3 || AwardNumber != 0)
            throw new ArgumentOutOfRangeException(nameof(count));
        Count = count;
    }

    internal void Collect()
    {
        AwardNumber = ++Count;
        _applied = false;
    }

    internal void Advance(int publication, HeartPieceAwardTiming timing, LinkVitality vitality)
    {
        if (AwardNumber == 0)
            return;
        if (AwardNumber == 4 && publication >= timing.Rollover)
            Count = 0;
        if (publication >= timing.FinalEffect(AwardNumber))
            Apply(vitality);
    }

    internal void Complete(LinkVitality vitality)
    {
        if (AwardNumber != 0)
            Apply(vitality);
        AwardNumber = 0;
    }

    private void Apply(LinkVitality vitality)
    {
        if (_applied)
            return;
        if (AwardNumber == 4)
        {
            Count = 0;
            vitality.GrantHeartContainer();
        }
        else
            vitality.Refill();
        _applied = true;
    }
}
