
namespace Oracles;
internal sealed class NayruPossessionState(Vector2 ralphStart)
{
    public Vector2 RalphStart { get; } = ralphStart;
    // count visits following the initial phase-$15 acceptance.
    public int Elapsed { get; set; } = -1;
    public int SwayX { get; set; }
    public int MinimumSwayX { get; set; }
    public int MaximumSwayX { get; set; }
    public int PaletteCounter { get; set; } = 15;
    public int PalettePhase { get; set; }
    public int PaletteHold { get; set; }
    public int NormalPaletteFrames { get; set; } = 15;
    public int PossessedPaletteFrames { get; set; } = 1;
    public bool PossessedPalette { get; set; }
    public bool PaletteComplete { get; set; }
    public int NayruMoveStart { get; set; } = -1;
    public int RalphMoveStart { get; set; } = -1;
}
