
namespace Oracles;

internal sealed class DungeonSpinnerVisualDatabase
{
    internal DungeonInteractionVisual Visual { get; }

    internal DungeonSpinnerVisualDatabase(string assetRoot)
    {
        Visual = DungeonInteractionVisual.LoadStandalone(assetRoot, "spinner");
        if (Visual is not { TileBase: 0, Palette: 4, SourceGrayscaleInverted: true, Animations.Length: 4 })
            throw new InvalidOperationException($"{assetRoot}: INTERAC_SPINNER $7d parent/arrow graphics are incomplete.");
    }
}
