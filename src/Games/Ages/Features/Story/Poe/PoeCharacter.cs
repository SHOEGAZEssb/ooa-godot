
namespace Oracles;

/// <summary>
/// INTERAC_POE's native state-1 animation, facing, collision, and priority
/// wrapper. poeScript owns its movement and disappearance bytes.
/// </summary>
internal sealed partial class PoeCharacter : NpcCharacter
{
    internal bool Disappearing => (NativeState?[0x7e] ?? 0) != 0;
    internal bool NoFace => (NativeState?[0x7f] ?? 0) != 0;
    internal void InitializePoe(NpcRecord record, PoeEventRecord poe)
    {
        AssetRoot = AgesGameContent.AssetRoot;
        Initialize(record with
        {
            CanFace = true,
            UpAnimation = poe.Animation(0),
            RightAnimation = poe.Animation(1),
            DownAnimation = poe.Animation(2),
            LeftAnimation = poe.Animation(3)
        }, AgesGameContent.AssetRoot);
        SetAnimationRate(0.0f);
        DeferNativeGraphics();
    }

    internal void SetNoFace(bool noFace) =>
        (NativeState ?? throw new InvalidOperationException("Poe requires its native slot."))[0x7f] = noFace ? 1 : 0;

    internal void UpdatePoe(Player player)
    {
        if (Disappearing)
            return;
        if (NoFace)
            AnimateAndUpdateDrawPriorityOneUpdate(player);
        else
            FaceLinkAndAnimateOneUpdate(player);
    }
}
