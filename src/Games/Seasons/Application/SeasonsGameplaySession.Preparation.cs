
namespace Oracles;

internal partial class SeasonsGameplaySession
{
    internal bool ResourcesPrepared { get; private set; }
    internal IEnumerable<bool> PrepareResources()
    {
        if (ResourcesPrepared) yield break;
        World = new SeasonsWorldData();
        yield return false;
        foreach (bool step in PreparePresentation()) yield return step;
        SetCameraOrigin(Vector2.Zero);
        Hud.AssetRoot = SeasonsGameContent.AssetRoot; Hud.PrepareResources();
        Dialogue.PrepareResources(SeasonsGameContent.AssetRoot);
        yield return false;
        ResourcesPrepared = true;
    }
}
