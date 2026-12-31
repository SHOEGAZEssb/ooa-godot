
namespace Oracles;

/// <summary>
/// INTERAC_FALLDOWNHOLE $0f:$00. It moves at SPEED_60 toward the metatile
/// center while playing the imported 8/12/12-update terminal animation.
/// </summary>
internal partial class FallingDownHoleEffect : FixedEffectNode2D
{

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, FallingDownHoleEffectDefinition> Definitions = new(System.StringComparer.Ordinal);
    static FallingDownHoleEffect() => OracleGraphicsCache.RegisterApplicationCache(Definitions.Clear);
    private FallingDownHoleEffectDefinition _activeDefinition = null!;
    private Vector2 _precisePosition;
    private OracleRuntimeState _movementMemory = null!;
    private int _animationFrame;
    private int _animationCounter;
    private Action<int>? _playSound;
    private Action? _onInitialized;
    private bool _silent;
    internal bool Initialized { get; private set; }

    internal override bool Finished { get; private protected set; }
    internal int ElapsedUpdates { get; private set; }
    internal int AnimationFrame => Math.Min(
        _animationFrame, _activeDefinition.Frames.Length - 1);
    internal int CurrentParameter =>
        _activeDefinition.Frames[AnimationFrame].Parameter;
    internal int NativeSubId => _silent ? 0x80 : 0;
    internal int NativeState => Initialized ? 1 | NativeSubId : 0;
    internal int NativeAnimationCounter => Initialized ? _animationCounter : 0;
    internal int NativeAnimationParameter => Initialized ? CurrentParameter : 0;
    internal int NativeSpeed => Initialized ? _activeDefinition.SpeedRaw : 0;
    internal int NativeRenderOamFlags =>
        (InteractionGraphicsHeaders.For(AssetRoot).GetInitialOamFlags(0x0f,NativeSubId) & 0xf8) | _activeDefinition.Palette;
    internal int NativeVisibilityFlags => Initialized ? (Visible ? 0x80 : 0) | ObjectDrawPriority.ToVisibleBucket(ZIndex) : 0;
    internal Vector2 PrecisePosition => _precisePosition;


    internal void Initialize(OracleRuntimeState memory, string assetRoot, Vector2 position, Action<int>? playSound = null, bool silent = false, Action? onInitialized = null)
    {
        _movementMemory = memory;
        AssetRoot = assetRoot;
        _activeDefinition = Definitions.GetOrAdd(AssetRoot, LoadDefinition);
        // objectCreateFallingDownHoleInteraction copies only XYZ high bytes
        // into the newly cleared allocation, discarding the source fractions.
        _precisePosition = position.Floor();
        Position = OracleObjectMath.ToPixelPosition(_precisePosition);
        _animationFrame = 0;
        _animationCounter = _activeDefinition.Frames[0].Duration;
        _playSound = playSound;
        _silent = silent;
        _onInitialized = onInitialized;
        Visible = false;
        QueueRedraw();
    }

    internal override void UpdateFrame()
    {
        if (Finished)
            return;

        // fallDownHole.s state0 sets graphics/always-update/visible83 and
        // plays its cue, then returns without advancing XY or animation.
        if (!Initialized)
        {
            Initialized = true;
            // State0 adds the silent cracked-floor subid's high bit to
            // state and branches through @dust/visible80. The jump-table
            // shift discards that high bit on the following state1 visit.
            ZIndex = ObjectDrawPriority.FromVisible(_silent ? 0x80 : 0x83);
            Visible = true;
            if (!_silent) _playSound?.Invoke(SoundId.SndFallInHole);
            // INTERAC $0f writes the hole event buffer on state0, not when
            // the item or interaction allocates this effect.
            _onInitialized?.Invoke();
            return;
        }

        ElapsedUpdates++;
        if ((CurrentParameter & 0x80) != 0)
        {
            Finished = true;
            Visible = false;
            return;
        }

        MoveTowardHoleCenter();
        _animationCounter--;
        if (_animationCounter == 0)
        {
            _animationFrame++;
            if (_animationFrame >= _activeDefinition.Frames.Length)
            {
                Finished = true;
                Visible = false;
                return;
            }
            _animationCounter = _activeDefinition.Frames[_animationFrame].Duration;
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Finished)
            return;
        FallingDownHoleEffectFrameRecord frame = _activeDefinition.Frames[AnimationFrame];
        DrawTexture(frame.Texture, frame.TextureOffset + TransitionDrawOffset);
    }

    private void MoveTowardHoleCenter()
    {
        Vector2 pixels = OracleObjectMath.ToPixelPosition(_precisePosition);
        var target = new Vector2(
            (Mathf.FloorToInt(pixels.X) & 0xf0) + 8,
            ((Mathf.FloorToInt(pixels.Y) + 5) & 0xf0) + 8);
        if (pixels.IsEqualApprox(target))
            return;
        int angle = OracleObjectMovement.Shared.RelativeAngle(
            _precisePosition, target);
        Position = NativeObjectMovement.ApplySpeed(
            _movementMemory, ref _precisePosition, _activeDefinition.SpeedRaw, angle);
    }

    private static FallingDownHoleEffectDefinition LoadDefinition(string assetRoot)
    {
        GeneratedTable table = GeneratedTable.Load(
            assetRoot + "effects/fall_down_hole.tsv",
            new GeneratedTableSchema(
                "fall-down-hole effect",
                GeneratedTableKeySemantics.Ordered,
                ["tile-base", "palette", "speed-raw", "animation"],
                headerRequired: true));
        GeneratedTableRow row = table.SingleRow();
        int tileBase = row.UnsignedDecimal(0);
        int palette = row.UnsignedDecimal(1);
        int speedRaw = row.UnsignedDecimal(2);
        if (tileBase != 0x16 || palette != 3 || speedRaw != ObjectSpeed.Speed60)
        {
            throw new InvalidOperationException(
                "Imported INTERAC_FALLDOWNHOLE constants do not match the supported handler.");
        }

        Image source = OracleGraphicsCache.LoadImage(
            assetRoot + "gfx/spr_common_sprites.png");
        AnimationDefinition animation =
            OracleGraphicsCache.GetAnimationDefinition(row.RequiredString(3));
        var frames = new List<FallingDownHoleEffectFrameRecord>();
        foreach (AnimationFrameDefinition frame in animation.Frames)
        {
            (Texture2D texture, Vector2 offset) =
                OracleOamCompositor.BuildPositionedOamTexture(
                    source,
                    frame.EncodedOam,
                    tileBase,
                    palette,
                    paletteOverride: null,
                    sourceGrayscaleInverted: true);
            frames.Add(new FallingDownHoleEffectFrameRecord(
                texture, offset, frame.Duration, frame.Parameter));
        }
        if (frames.Count != 4 ||
            frames[0].Duration != 8 || frames[1].Duration != 12 ||
            frames[2].Duration != 12 ||
            (frames[^1].Parameter & 0x80) == 0)
        {
            throw new InvalidOperationException(
                "INTERAC_FALLDOWNHOLE animation 0 no longer has its 8/12/12 terminal sequence.");
        }
        return new FallingDownHoleEffectDefinition(frames.ToArray(), speedRaw, palette);
    }
}

internal sealed record FallingDownHoleEffectFrameRecord(Texture2D Texture, Vector2 TextureOffset, int Duration, int Parameter);

internal sealed record FallingDownHoleEffectDefinition(
    FallingDownHoleEffectFrameRecord[] Frames,
    int SpeedRaw, int Palette);
