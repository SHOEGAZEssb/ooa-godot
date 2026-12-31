
namespace Oracles;

/// <summary>
/// Immutable OAM frames plus the original update-count animation clock.
/// Frame parameters remain available for state machines such as green Zol.
/// </summary>
internal sealed class EnemyAnimationPlayer
{

    private readonly Node2D _entity;
    private readonly List<EnemyAnimationPlayerAnimationFrame>[] _animations;
    private readonly int[] _loopStarts;
    private IReadOnlyList<int[]>? _nativeCursors;
    // Cursor tables use the same source animation order as the resolved
    // visual definitions. Do not recover addresses from rendered frame data.
    internal static Dictionary<int, int[][]> LoadNativeCursors(
        string assetRoot, string tableName, IReadOnlyDictionary<int, string[]> definitions)
    {
        var table = GeneratedTable.Load(assetRoot + $"objects/{tableName}_animation_cursors.tsv",
            new("Native enemy animation cursors", GeneratedTableKeySemantics.Unique,
                ["subid", "animation", "frame", "cursor"], ["subid", "animation", "frame"], headerRequired: true));
        var result = new Dictionary<int, int[][]>();
        foreach (var (subId, animations) in definitions)
        {
            var cursors = new int[animations.Length][];
            for (int animation = 0; animation < animations.Length; animation++)
            {
                int count = OracleGraphicsCache.GetAnimationDefinition(animations[animation]).Frames.Length;
                var rows = table.Rows.Where(row => row.HexByte(0) == subId &&
                    row.UnsignedDecimal(1) == animation).OrderBy(row => row.UnsignedDecimal(2)).ToArray();
                if (rows.Length != count)
                    throw new InvalidOperationException($"{table.Path}: missing source cursor rows for {subId:x2}:{animation:x2}.");
                cursors[animation] = rows.Select((row, frame) => row.UnsignedDecimal(2) == frame &&
                    row.HexWord(3) is >= 0x4000 and <= 0x7fff ? row.HexWord(3) :
                    throw row.Invalid(3, "ordered native animation cursor")).ToArray();
            }
            result.Add(subId, cursors);
        }
        if (table.Rows.Count != result.Values.Sum(animations => animations.Sum(frames => frames.Length)))
            throw new InvalidOperationException($"{table.Path}: unexpected cursor rows.");
        return result;
    }

    // Terminal animations retire or restart on $ff before an animation loop.
    // Validate the consumed OAM, duration and parameter records, rather than
    // deriving the source cursor from a frame number or unreachable loop.
    internal static int[] LoadTerminalNativeCursors(GeneratedTableRow row, string encodedAnimation)
    {
        var source = OracleGraphicsCache.GetAnimationDefinition(row.RequiredString(1));
        var selected = OracleGraphicsCache.GetAnimationDefinition(encodedAnimation);
        if (!source.Frames.SequenceEqual(selected.Frames))
            throw row.Invalid(1, "the terminal animation's actual imported frame stream");
        var cursors = row.SplitRequired(2, ',').Select(value => Convert.ToInt32(value, 16)).ToArray();
        if (cursors.Length != source.Frames.Length || cursors.Any(cursor => cursor is < 0x4000 or > 0x7fff))
            throw row.Invalid(2, "one native CPU cursor per consumed animation frame");
        return cursors;
    }

    internal int? NativeAnimationPointer => _nativeCursors?[_animationIndex][_frameIndex];
    private int _basePalette;
    private int _animationIndex;
    private int _frameIndex;
    private int _frameCounter;
    private IReadOnlyDictionary<int, Color[]>? _overridePalette;
    private readonly Dictionary<(int Animation, int Frame, int Palette), Texture2D> _overrideTextures = new();
    private int _damagePalette;
    private bool _parameterConsumed;
    private int? _parameterOverride;

    public EnemyAnimationPlayer(Node2D entity, int animationCount)
    {
        if (animationCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(animationCount));
        _entity = entity;
        _animations = new List<EnemyAnimationPlayerAnimationFrame>[animationCount];
        _loopStarts = new int[animationCount];
        for (int index = 0; index < animationCount; index++)
            _animations[index] = new List<EnemyAnimationPlayerAnimationFrame>();
    }

    public int AnimationIndex => _animationIndex;
    public int FrameIndex => _frameIndex;
    internal int RemainingUpdates => _frameCounter;
    internal int BasePalette => _basePalette;
    internal int DamagePalette => _damagePalette;
    public int CurrentParameter => _parameterOverride ?? (_parameterConsumed ? 0 : CurrentFrame.Parameter);
    internal void SetParameter(int value) => _parameterOverride = value & 255;
    internal int ConsumeParameter()
    {
        int parameter = CurrentParameter;
        _parameterConsumed = true;
        _parameterOverride = null;
        return parameter;
    }
    public Texture2D CurrentTexture => _overridePalette is not null
        ? OverrideTexture(_basePalette) : CurrentFrame.Texture;
    public Vector2 CurrentOffset => CurrentFrame.Offset;
    public Texture2D DamageTexture =>
        _overridePalette is not null ? OverrideTexture(_damagePalette) : CurrentFrame.DamageTexture ?? CurrentFrame.Texture;

    internal void SetPaletteOverride(IReadOnlyDictionary<int, Color[]>? palette)
    {
        if (!ReferenceEquals(_overridePalette, palette))
        {
            _overridePalette = palette;
            _overrideTextures.Clear();
        }
        _entity.QueueRedraw();
    }
    private Texture2D OverrideTexture(int palette)
    {
        var key = (_animationIndex, _frameIndex, palette);
        if (!_overrideTextures.TryGetValue(key, out Texture2D? texture))
        {
            texture = CurrentFrame.RenderPalette(palette, _overridePalette!);
            _overrideTextures.Add(key, texture);
        }
        return texture;
    }
    public bool HasFrames => _animations[_animationIndex].Count > 0;

    private EnemyAnimationPlayerAnimationFrame CurrentFrame => _animations[_animationIndex][_frameIndex];

    public void Load(
        Image source,
        IReadOnlyList<string> encodedAnimations,
        int tileBase,
        int palette,
        int? damagePalette = null,
        IReadOnlyDictionary<int, Color[]>? paletteOverrides = null,
        bool sourceGrayscaleInverted = true,
        bool positionedOam = false,
        IReadOnlyList<int>? paletteVariants = null,
        IReadOnlyList<int[]>? animationSourceOffsets = null,
        IReadOnlyList<int[]>? animationNativeCursors = null)
    {
        if (encodedAnimations.Count != _animations.Length)
        {
            throw new InvalidOperationException(
                $"Expected {_animations.Length} enemy animations, got {encodedAnimations.Count}.");
        }
        if (animationSourceOffsets is not null &&
            animationSourceOffsets.Count != encodedAnimations.Count)
        {
            throw new InvalidOperationException(
                $"Expected {encodedAnimations.Count} animation source-offset " +
                $"rows, got {animationSourceOffsets.Count}.");
        }
        if (animationNativeCursors is not null && animationNativeCursors.Count != encodedAnimations.Count)
            throw new InvalidOperationException("Native animation cursor rows must match animation count.");
        _nativeCursors = animationNativeCursors;
        _basePalette = palette;
        _damagePalette = damagePalette ?? palette;
        for (int index = 0; index < encodedAnimations.Count; index++)
        {
            AnimationDefinition definition =
                OracleGraphicsCache.GetAnimationDefinition(encodedAnimations[index]);
            int[]? frameSourceOffsets = animationSourceOffsets?[index];
            if (animationNativeCursors is not null && animationNativeCursors[index].Length != definition.Frames.Length)
                throw new InvalidOperationException($"Animation {index} cursor count must match the imported source frames.");
            if (frameSourceOffsets is not null &&
                frameSourceOffsets.Length != definition.Frames.Length)
            {
                throw new InvalidOperationException(
                    $"Animation {index} has {definition.Frames.Length} frames " +
                    $"but {frameSourceOffsets.Length} graphics source offsets.");
            }
            _loopStarts[index] = Mathf.Clamp(
                definition.LoopStart, 0, Math.Max(0, definition.Frames.Length - 1));
            for (int frameIndex = 0;
                frameIndex < definition.Frames.Length;
                frameIndex++)
            {
                AnimationFrameDefinition frame = definition.Frames[frameIndex];
                int sourceOffset = frameSourceOffsets?[frameIndex] ?? 0;
                Texture2D texture;
                Texture2D? damageTexture = null;
                Dictionary<int, Texture2D>? variantTextures = null;
                Vector2 offset;
                if (positionedOam)
                {
                    (texture, offset) = paletteOverrides is null
                        ? OracleOamCompositor.BuildPositionedOamTexture(
                            source,
                            frame.EncodedOam,
                            tileBase,
                            palette,
                            paletteOverride: null,
                            sourceGrayscaleInverted,
                            sourceOffset)
                        : OracleOamCompositor.BuildPositionedOamTextureWithPaletteOverrides(
                            source,
                            frame.EncodedOam,
                            tileBase,
                            palette,
                            paletteOverrides,
                            sourceGrayscaleInverted,
                            sourceOffset);
                    if (damagePalette.HasValue)
                    {
                        Vector2 damageOffset;
                        (damageTexture, damageOffset) =
                            OracleOamCompositor.BuildPositionedOamTexture(
                                source,
                                frame.EncodedOam,
                                tileBase,
                                palette,
                                OracleOamCompositor.GetStandardSpritePalette(
                                    damagePalette.Value),
                                sourceGrayscaleInverted,
                                sourceOffset);
                        if (damageOffset != offset)
                        {
                            throw new InvalidOperationException(
                                "Positioned damage OAM changed the frame origin.");
                        }
                    }
                }
                else
                {
                    offset = new Vector2(-16, -16);
                    texture = paletteOverrides is null
                        ? OracleOamCompositor.BuildOamTexture(
                            source, frame.EncodedOam, tileBase, palette,
                            sourceGrayscaleInverted: sourceGrayscaleInverted)
                        : OracleOamCompositor.BuildOamTextureWithPaletteOverrides(
                            source, frame.EncodedOam, tileBase, palette,
                            paletteOverrides, sourceGrayscaleInverted);
                    damageTexture = damagePalette.HasValue
                        ? OracleOamCompositor.BuildOamTexture(
                            source,
                            frame.EncodedOam,
                            tileBase,
                            palette,
                            OracleOamCompositor.GetStandardSpritePalette(
                                damagePalette.Value),
                            sourceGrayscaleInverted)
                        : null;
                }
                if (paletteVariants is not null)
                {
                    foreach (int variantPalette in paletteVariants)
                    {
                        if (variantPalette == palette)
                            continue;
                        variantTextures ??= new Dictionary<int, Texture2D>();
                        if (variantTextures.ContainsKey(variantPalette))
                            continue;

                        Texture2D variantTexture;
                        if (positionedOam)
                        {
                            Vector2 variantOffset;
                            (variantTexture, variantOffset) =
                                paletteOverrides is null
                                    ? OracleOamCompositor.BuildPositionedOamTexture(
                                        source,
                                        frame.EncodedOam,
                                        tileBase,
                                        variantPalette,
                                        paletteOverride: null,
                                        sourceGrayscaleInverted,
                                        sourceOffset)
                                    : OracleOamCompositor.BuildPositionedOamTextureWithPaletteOverrides(
                                        source,
                                        frame.EncodedOam,
                                        tileBase,
                                        variantPalette,
                                        paletteOverrides,
                                        sourceGrayscaleInverted,
                                        sourceOffset);
                            if (variantOffset != offset)
                            {
                                throw new InvalidOperationException(
                                    "Changing an enemy frame palette changed its positioned OAM origin.");
                            }
                        }
                        else
                        {
                            variantTexture = paletteOverrides is null
                                ? OracleOamCompositor.BuildOamTexture(
                                    source,
                                    frame.EncodedOam,
                                    tileBase,
                                    variantPalette,
                                    sourceGrayscaleInverted:
                                        sourceGrayscaleInverted)
                                : OracleOamCompositor.BuildOamTextureWithPaletteOverrides(
                                    source,
                                    frame.EncodedOam,
                                    tileBase,
                                    variantPalette,
                                    paletteOverrides,
                                    sourceGrayscaleInverted);
                        }
                        variantTextures.Add(variantPalette, variantTexture);
                    }
                }
                _animations[index].Add(new EnemyAnimationPlayerAnimationFrame(
                    texture,
                    damageTexture,
                    variantTextures,
                    offset,
                    frame.Duration,
                    frame.Parameter,
                    (baseSlot, colors) => positionedOam
                        ? OracleOamCompositor.BuildPositionedOamTextureWithPaletteOverrides(source, frame.EncodedOam,
                            tileBase, baseSlot, colors, sourceGrayscaleInverted, sourceOffset).Texture
                        : OracleOamCompositor.BuildOamTextureWithPaletteOverrides(source, frame.EncodedOam, tileBase,
                            baseSlot, colors, sourceGrayscaleInverted, sourceOffset)));
            }
        }
    }

    public Texture2D CurrentTextureForPalette(int palette)
    {
        if (_overridePalette is not null) return OverrideTexture(palette);
        if (palette == _basePalette)
            return CurrentFrame.Texture;
        if (CurrentFrame.PaletteVariants is not null &&
            CurrentFrame.PaletteVariants.TryGetValue(
                palette, out Texture2D? texture))
        {
            return texture;
        }
        throw new InvalidOperationException(
            $"Enemy animation palette ${palette:x2} was not loaded as a variant.");
    }

    // Build the first texture before the native slot dispatch, but do not
    // publish a live animation timer or parameter yet.
    internal void PrepareAnimation(int index)
    {
        _animationIndex = index;
        _frameIndex = 0;
        _frameCounter = 0;
        _parameterConsumed = true;
        _parameterOverride = null;
        _entity.QueueRedraw();
    }

    public void SetAnimation(int index)
    {
        _parameterConsumed = false;
        _parameterOverride = null;
        _animationIndex = index;
        _frameIndex = 0;
        _frameCounter = _animations[index].Count > 0
            ? _animations[index][0].Duration
            : 1;
        _entity.QueueRedraw();
    }

    public void Advance(int decrement = 1)
    {
        if (decrement <= 0)
            throw new ArgumentOutOfRangeException(nameof(decrement));
        List<EnemyAnimationPlayerAnimationFrame> animation = _animations[_animationIndex];
        // enemyAnimate decrements animCounter even when its stream loops to
        // the same OAM frame. Handlers can observe that counter after a call.
        if (animation.Count == 0)
            return;
        // routines such as rope_animate reduce animCounter by three, clamp it
        // at zero, then call enemyAnimate. Crossing a frame boundary discards
        // any excess decrement rather than carrying it into the next frame.
        // The ordinary DEC (HL) path instead wraps an input counter $00 to $ff.
        _frameCounter = decrement == 1
            ? (_frameCounter - 1) & 0xff
            : Math.Max(0, _frameCounter - decrement);
        if (_frameCounter > 0)
            return;
        _frameIndex++;
        _parameterConsumed = false;
        _parameterOverride = null;
        if (_frameIndex >= animation.Count)
            _frameIndex = _loopStarts[_animationIndex];
        _frameCounter = animation[_frameIndex].Duration;
        _entity.QueueRedraw();
    }

    public void SetFrameCounter(int remaining)
    {
        if (remaining is < 0 or > 0xff)
            throw new ArgumentOutOfRangeException(nameof(remaining));
        _frameCounter = remaining;
    }

    internal void RestoreFrame(int frameIndex, int remaining)
    {
        if ((uint)frameIndex >= (uint)_animations[_animationIndex].Count)
            throw new ArgumentOutOfRangeException(nameof(frameIndex));
        SetFrameCounter(remaining);
        _frameIndex = frameIndex;
        _entity.QueueRedraw();
    }
}

internal sealed record EnemyAnimationPlayerAnimationFrame(
    Texture2D Texture,
    Texture2D? DamageTexture,
    IReadOnlyDictionary<int, Texture2D>? PaletteVariants,
    Vector2 Offset,
    int Duration,
    int Parameter,
    Func<int, IReadOnlyDictionary<int, Color[]>, Texture2D> RenderPalette);
