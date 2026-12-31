
namespace Oracles;

/// <summary>
/// Shared stationary breakTileDebris interactions request sound at setup and delete one update after
/// animation bit $80.
/// </summary>
internal partial class StationaryDebrisEffect : FixedEffectNode2D, INativeInteractionTiming
{

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Root, int Id), List<StationaryDebrisEffectFrameRecord>> Definitions = new();
    static StationaryDebrisEffect() => OracleGraphicsCache.RegisterApplicationCache(Definitions.Clear);
    private IReadOnlyList<StationaryDebrisEffectFrameRecord> _animation = null!;
    private Action<int> _playSound = null!;
    private int _sound;
    private int _animationFrame;
    private int _animationCounter;
    private bool _initialized;
    private Func<int>? _frameCounter;
    private int _interactionSlot;

    internal override bool Finished { get; private protected set; }
    internal bool Initialized => _initialized;
    internal int ElapsedUpdates { get; private set; }
    internal int NativeSubId { get; private set; }
    internal bool Flickers => (NativeSubId & 1) != 0;
    internal bool AlwaysUpdates => (NativeSubId & 2) == 0;
    internal int NativeVisibleFlags { get; private set; }
    internal int AnimationFrame => Math.Min(_animationFrame, _animation.Count - 1);
    internal int CurrentParameter => _animation[AnimationFrame].Parameter;
    internal int NativeAnimationCounter => Initialized ? _animationCounter : 0;
    internal Texture2D CurrentTexture => _animation[AnimationFrame].Texture;
    internal int ZHigh { get; private set; }
    internal int InteractionId { get; private set; }
    internal int? NativeRenderOamFlags => _animation[AnimationFrame].NativeOamFlags;

    internal void Initialize(string assetRoot,
        Vector2 position,
        int sound,
        bool flickers = false,
        Action<int>? playSound = null,
        int zHigh = 0,
        bool alwaysUpdates = true,
        int interactionId = Oracles.InteractionId.Puff)
    {
        AssetRoot = assetRoot;
        if (interactionId is not (Oracles.InteractionId.Puff or Oracles.InteractionId.SnowDebris or
            Oracles.InteractionId.RockDebris or Oracles.InteractionId.RockDebris2))
            throw new ArgumentOutOfRangeException(nameof(interactionId), $"Stationary debris ${interactionId:x2} has no imported native definition.");
        InitializeAnimation(assetRoot, position, interactionId,
            Definitions.GetOrAdd((AssetRoot, interactionId), static key => LoadDefinition(key.Root, key.Id)),
            sound, flickers, playSound, zHigh, alwaysUpdates);
    }

    private protected void InitializeAnimation(string assetRoot, Vector2 position, int interactionId,
        IReadOnlyList<StationaryDebrisEffectFrameRecord> animation, int sound, bool flickers,
        Action<int>? playSound, int zHigh = 0, bool alwaysUpdates = true)
    {
        AssetRoot = assetRoot;
        InteractionId = interactionId;
        Position = position;
        ZHigh = (sbyte)(byte)zHigh;
        SelectAnimation(animation);
        _sound = sound;
        // breakTileDebris.s consumes these physical subtype bits directly.
        // Puff's default cue is SND_POOF, suppressed by bit 7; snow's
        // source cue is already SND_NONE and does not require that bit.
        NativeSubId = (flickers ? 1 : 0) | (alwaysUpdates ? 0 : 2) |
            (interactionId == Oracles.InteractionId.Puff && sound == SoundId.MusNone ? 0x80 : 0);
        NativeVisibleFlags = 0;
        _playSound = playSound ?? (static _ => { });
        Visible = false;
        QueueRedraw();
    }

    private protected void SelectAnimation(IReadOnlyList<StationaryDebrisEffectFrameRecord> animation)
    {
        _animation = animation;
        _animationFrame = 0;
        _animationCounter = animation[0].Duration;
    }

    private protected virtual void OnNativeInitialization() { }

    void INativeInteractionTiming.BindNativeTiming(int interactionSlot, Func<int> frameCounter)
    {
        _interactionSlot = interactionSlot;
        _frameCounter = frameCounter;
    }

    internal override void UpdateFrame()
    {
        if (Finished)
            return;

        ElapsedUpdates++;
        if (!_initialized)
        {
            _initialized = true;
            OnNativeInitialization();
            // The common source sound/priority table chooses the exact
            // objectSetVisible80 or objectSetVisible83 helper.
            NativeVisibleFlags = InteractionId is Oracles.InteractionId.GrassDebris or
                Oracles.InteractionId.RedGrassDebris or Oracles.InteractionId.SnowDebris ? 0x83 : 0x80;
            Visible = true;
            if (_sound != SoundId.MusNone)
                _playSound(_sound);
            return;
        }

        if ((CurrentParameter & 0x80) != 0)
        {
            Finished = true;
            NativeVisibleFlags = 0;
            Visible = false;
            return;
        }

        // subid bit 0 uses (wFrameCounter XOR the interaction slot page) bit
        // 0. Neither effect age nor the spawning owner's slot sets this phase.
        if (Flickers)
        {
            Visible = (((_frameCounter ?? throw new InvalidOperationException(
                "breakTileDebris.s: flickering state1 requires native interaction timing."))()
                ^ _interactionSlot) & 1) == 0;
            NativeVisibleFlags = Visible ? NativeVisibleFlags | 0x80 : NativeVisibleFlags & 0x7f;
        }

        _animationCounter--;
        if (_animationCounter == 0)
        {
            _animationFrame++;
            if (_animationFrame >= _animation.Count)
            {
                Finished = true;
                NativeVisibleFlags = 0;
                Visible = false;
                return;
            }
            _animationCounter = _animation[_animationFrame].Duration;
        }
        QueueRedraw();
    }

    internal override void ClearNativeScrollVisibility()
    {
        NativeVisibleFlags = 0;
        base.ClearNativeScrollVisibility();
    }

    public override void _Draw()
    {
        if (Initialized && !Finished)
        {
            DrawTexture(
                _animation[AnimationFrame].Texture,
                new Vector2(-16, -16 + ZHigh) + TransitionDrawOffset);
        }
    }

    private static List<StationaryDebrisEffectFrameRecord> LoadDefinition(string assetRoot, int interactionId)
    {
        bool rock = interactionId is Oracles.InteractionId.RockDebris or Oracles.InteractionId.RockDebris2;
        int tileBase, palette;
        string encodedAnimation;
        if (rock)
        {
            var table = GeneratedTable.Load(assetRoot + "effects/rock_debris.tsv",
                new GeneratedTableSchema("rock debris", GeneratedTableKeySemantics.Unique,
                    ["interaction-id", "sprite", "tile-base", "palette", "sound", "animation"],
                    ["interaction-id"], headerRequired: true));
            if (table.Rows.Count != 2)
                throw new InvalidOperationException("INTERAC_ROCKDEBRIS must import exactly two source rows.");
            var row = table.Rows.Single(row => row.HexByte(0) == interactionId);
            tileBase = row.UnsignedDecimal(2); palette = row.UnsignedDecimal(3);
            bool standard = interactionId == Oracles.InteractionId.RockDebris;
            if (row.RequiredString(1) != "spr_common_sprites" ||
                tileBase != (standard ? 0x02 : 0x40) || palette != (standard ? 3 : 5) ||
                row.HexByte(4) != SoundId.SndBreakRock)
                throw new InvalidOperationException($"Imported rock debris ${interactionId:x2} constants are invalid.");
            encodedAnimation = row.RequiredString(5);
        }
        else
        {
            var table = GeneratedTable.Load(
                assetRoot + (interactionId == Oracles.InteractionId.Puff ? "effects/puzzle_puff.tsv" : "effects/snow_debris.tsv"),
                new GeneratedTableSchema("stationary tile debris", GeneratedTableKeySemantics.Ordered,
                    ["tile-base", "palette", "animation"], headerRequired: true));
            var row = table.SingleRow();
            tileBase = row.UnsignedDecimal(0); palette = row.UnsignedDecimal(1);
            if (tileBase != (interactionId == Oracles.InteractionId.Puff ? 0x16 : 0x1e) ||
                palette != (interactionId == Oracles.InteractionId.Puff ? 3 : 1))
                throw new InvalidOperationException($"Imported stationary debris ${interactionId:x2} constants are invalid.");
            encodedAnimation = row.RequiredString(2);
        }

        Image source = OracleGraphicsCache.LoadImage(
            assetRoot + "gfx/spr_common_sprites.png");
        var animation = new List<StationaryDebrisEffectFrameRecord>();
        foreach (AnimationFrameDefinition frame in
            OracleGraphicsCache.GetAnimationDefinition(encodedAnimation).Frames)
        {
            animation.Add(new StationaryDebrisEffectFrameRecord(
                OracleOamCompositor.BuildOamTexture(
                    source, frame.EncodedOam, tileBase, palette),
                frame.Duration,
                frame.Parameter, 8 | palette)); // imported common bank-1 graphics.
        }
        if (animation.Count < 2 ||
            (animation[^1].Parameter & 0x80) == 0)
        {
            throw new InvalidOperationException(
                "INTERAC_PUFF animation 0 has no terminal parameter.");
        }
        if (rock && (animation.Count != 5 || animation.Take(4).Any(frame => frame.Duration != 4)))
            throw new InvalidOperationException($"INTERAC_ROCKDEBRIS ${interactionId:x2} must retain four 4-update frames and its terminal.");
        return animation;
    }
}

internal sealed record StationaryDebrisEffectFrameRecord(Texture2D Texture, int Duration, int Parameter, int? NativeOamFlags = null);
