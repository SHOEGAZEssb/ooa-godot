namespace Oracle.Core;

/// <summary>Ordinary native enemy defeat part timing, shared by enemy types.</summary>
public sealed class EnemyDefeatPuff(byte roomSlot = 0)
{
    public const int Duration = 19;
    public int Age { get; private set; } = -1;
    public bool FinishedThisUpdate { get; private set; }
    private bool _killCounted;
    internal bool TakeEnemyDefeat() => Age == 0 && !_killCounted && (_killCounted = true);
    internal bool OwnsDropPart { get; set; }
    public bool CountsAsEnemy => Age < Duration;
    public int? Frame => Age switch
    {
        < 0 or >= Duration => null,
        0 => 0,
        < 3 => 1,
        < 5 => 2,
        < 9 => 3,
        < 13 => 4,
        < 17 => 5,
        _ => 6,
    };

    /// <summary>Alternates palette on even native updates after the part is created.</summary>
    public int Palette(int frameCounter)
        => ((frameCounter / 2) - ((frameCounter - Age - 1) / 2)) & 1;

    internal void Advance()
    {
        FinishedThisUpdate = Age == Duration - 1;
        Age = Math.Min(Duration, Age + 1);
    }

    internal void Remember(RoomEnemyMemory memory, byte room)
    {
        if (Age == 0)
            memory.Defeat(room, roomSlot);
    }

    /// <summary>Advance the native drop-selection RNG even when item spawning is not available.</summary>
    internal void ConsumeDropRoll(OracleRandom random, ItemDropRules? rules, byte enemy)
    {
        if (!OwnsDropPart && FinishedThisUpdate)
            rules?.RollEnemy(enemy, random, static _ => true);
    }
}
