namespace Oracle.Core;

/// <summary>Ordinary native enemy defeat part timing, shared by enemy types.</summary>
public sealed class EnemyDefeatPuff
{
    public const int Duration = 19;
    public int Age { get; private set; } = -1;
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

    internal void Advance() => Age = Math.Min(Duration, Age + 1);
}
