namespace Oracles;

internal readonly record struct CompanionLinkFrames(
    Texture2D[] Textures, Texture2D[] ChargeTextures, Texture2D[] DamageTextures, Vector2[] Offsets)
{
    internal static CompanionLinkFrames LoadBase(CompanionRiderVisual visual)
    {
        Image source = OracleGraphicsCache.LoadImage(visual.AssetRoot + $"gfx/{visual.Sprite}.png");
        int count = visual.AnimationFrames.Length;
        var textures = new Texture2D[count];
        var damageTextures = new Texture2D[count];
        var offsets = new Vector2[count];
        Color[] damagePalette = OracleOamCompositor.GetStandardSpritePalette(CompanionRuntimeState.DamagePalette);
        for (int index = 0; index < count; index++)
        {
            var frame = SourceFrame(visual, source, index);
            (textures[index], offsets[index]) = frame.Compose(visual.Palette);
            (damageTextures[index], Vector2 damageOffset) = frame.Compose(visual.Palette, damagePalette);
            if (damageOffset != offsets[index])
                throw new InvalidOperationException("Mounted Link damage palette changed the OAM origin.");
        }
        return new(textures, Array.Empty<Texture2D>(), damageTextures, offsets);
    }

    internal CompanionLinkFrames WithCharge(CompanionRiderVisual visual)
    {
        Image source = OracleGraphicsCache.LoadImage(visual.AssetRoot + $"gfx/{visual.Sprite}.png");
        var chargeTextures = new Texture2D[Textures.Length];
        Color[] chargePalette = OracleOamCompositor.GetStandardSpritePalette(2);
        for (int index = 0; index < chargeTextures.Length; index++)
        {
            (chargeTextures[index], Vector2 chargeOffset) = SourceFrame(visual, source, index)
                .Compose(visual.Palette, chargePalette);
            if (chargeOffset != Offsets[index])
                throw new InvalidOperationException("Mounted Link charge palette changed the OAM origin.");
        }
        return this with { ChargeTextures = chargeTextures };
    }

    private static OamFrameSource SourceFrame(CompanionRiderVisual visual, Image source, int index) =>
        new(source, OracleGraphicsCache.GetAnimationDefinition(visual.AnimationFrames[index]).Frames[0].EncodedOam,
            0, true, visual.SourceOffsets[index], CompositionMode.Positioned);
}
