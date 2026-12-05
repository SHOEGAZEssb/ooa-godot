
namespace Oracles;

/// <summary>
/// Visible INTERAC_SHOOTING_GALLERY $30:$00 host. Its native handler animates
/// as an NPC every update while the imported script owns talk sensitivity.
/// </summary>
internal sealed partial class ShootingGalleryCharacter : NpcCharacter
{
    internal void InitializeShootingGallery(NpcRecord record)
    {
        AssetRoot = AgesGameContent.AssetRoot;
        Initialize(record, AgesGameContent.AssetRoot);
        SetAnimationRate(1.0f);
    }

    internal void UpdateShootingGallery(Player player)
    {
        AdvanceAnimationUpdates(1);
        PreventPlayerPassing(player);
        UpdateDrawPriority(player.Position);
    }
}
