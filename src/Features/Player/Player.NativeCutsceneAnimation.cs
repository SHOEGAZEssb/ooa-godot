namespace Oracles;

public partial class Player
{
    /// <summary>Selects a native SPECIALOBJECT_LINK_CUTSCENE animation, including its original playback cursor.</summary>
    internal void SetNativeCutsceneAnimation(int mode)
    {
        if (!NativeCutsceneControlled)
            throw new InvalidOperationException("Link's cutscene animation requires a cutscene owner.");
        LinkNativeAnimationDatabase.For(AssetRoot).SetSpecialObject(_inventory.RuntimeState, SpecialObjectId.LinkCutscene, mode);
        _nativeCutsceneAnimationActive = true;
        QueueRedraw();
    }

    /// <summary>Advances the native cutscene animation once when its original handler calls specialObjectAnimate.</summary>
    internal void AnimateNativeCutsceneAnimation()
    {
        if (!_nativeCutsceneAnimationActive)
            throw new InvalidOperationException("Link's cutscene animation has not been selected.");
        LinkNativeAnimationDatabase.For(AssetRoot).Animate(_inventory.RuntimeState);
        QueueRedraw();
    }
}
