namespace Oracle.Core;

/// <summary>Source-backed body and timing for an NPC that reacts to a fight.</summary>
public readonly record struct EncounterObserverRecipe(byte RadiusY, byte RadiusX, byte ReactionWait, byte RestWait);

/// <summary>Keep an encounter NPC independent of enemy creation and scene dialogue.</summary>
public sealed class EncounterObserver(EncounterObserverRecipe recipe, WalkingPosition position, int openingAge)
{
    private enum Beat { Watching, ShowFirstReaction, Reacting, Resting, WaitingForClear, ShowVictoryReaction, Celebrating, Idle }
    private Beat _beat;
    private int _poseAge = openingAge;
    private int _remaining;

    public EncounterObserverRecipe Recipe { get; } = recipe;
    public WalkingPosition Position { get; } = position;
    public int Pose
    {
        get
        {
            var phase = (_poseAge / 12) & 1;
            return _beat switch
            {
                Beat.Watching or Beat.ShowFirstReaction => 1 - phase,
                Beat.Reacting or Beat.Celebrating => 2 + phase,
                _ => 4 + phase,
            };
        }
    }

    internal WalkingPosition Separate(WalkingPosition link)
        => ContactGeometry.Separate(Position, link, Recipe.RadiusY + 6, Recipe.RadiusX + 6);

    internal void Tick(int enemies)
    {
        _poseAge++;
        switch (_beat)
        {
            case Beat.Watching when enemies == 1:
                _beat = Beat.ShowFirstReaction;
                break;
            case Beat.Watching when enemies == 0:
                _beat = Beat.ShowVictoryReaction;
                break;
            case Beat.ShowFirstReaction:
                Change(Beat.Reacting, Recipe.ReactionWait + 1);
                break;
            case Beat.Reacting when --_remaining == 0:
                Change(Beat.Resting, Recipe.RestWait + 1);
                break;
            case Beat.Resting when --_remaining == 0:
                _beat = enemies == 0 ? Beat.ShowVictoryReaction : Beat.WaitingForClear;
                break;
            case Beat.WaitingForClear when enemies == 0:
                _beat = Beat.ShowVictoryReaction;
                break;
            case Beat.ShowVictoryReaction:
                Change(Beat.Celebrating, Recipe.ReactionWait + 1);
                break;
            case Beat.Celebrating when --_remaining == 0:
                Change(Beat.Idle, 0);
                break;
        }
    }

    private void Change(Beat beat, int remaining)
        => (_beat, _poseAge, _remaining) = (beat, 0, remaining);
}
