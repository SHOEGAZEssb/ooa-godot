namespace Oracles;

public partial class Player
{
    // linkCutscene_initOam_setVisible_incState performs these real visual
    // writes at state0. Its caller owns the subsequent handler state.
    internal void InitializeNativeCutsceneAppearance()
    {
        SpecialObjectOamDatabase.For(AssetRoot).InitializeLinkCutscene(_inventory.RuntimeState);
        NativeLinkOamPublished = true;
        PublishNativeLinkVisibility(0xc1);
    }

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

    /// <summary>Projects an imported cutscene sprite list from the live native animation cursor.</summary>
    internal void PublishNativeCutsceneSprite(ObjectSpriteFrame[] frames)
    {
        var memory = _inventory.RuntimeState;
        int mode = memory.ReadWramByte(0xd030);
        int frame = LinkNativeAnimationDatabase.For(AssetRoot).SpecialObjectFrameIndex(
            memory, SpecialObjectId.LinkCutscene, mode, frames.Length);
        SetCutsceneSpriteFrame(frames[frame]);
    }

}
