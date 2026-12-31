using static Oracles.OracleOamCompositor;

namespace Oracles;

/// <summary>Presents an imported actor whose native or event owner can control visibility and updates.</summary>
public partial class NpcCharacter : TransitionOffsetNode2D, ITerrainShadowSource
{
    internal event Action<NpcCharacter>? Retired;
    internal bool IsRetired { get; private set; }

    // the entity owner publishes actual deletion, not visibility changes or
    // transfer into the outgoing scroll set. Subscribers only detach references;
    // script completion and input/fade release remain with their event owners.
    internal void NotifyRetired()
    {
        if (IsRetired) return;
        IsRetired = true;
        Retired?.Invoke(this);
        Retired = null;
    }

    private readonly List<NpcCharacterAnimationFrame>[] _facingAnimations =
    {
        new(), new(), new(), new()
    };
    private readonly int[] _facingAnimationLoopStarts = new int[4];
    private readonly List<NpcCharacterAnimationFrame> _scriptAnimation = new();
    private IReadOnlyDictionary<int, Color[]>? _scriptPaletteOverrides;
    private Image _sourceImage = null!;
    private NpcCharacterFacing _facing = NpcCharacterFacing.Down;
    private int _unboundNativeAngle;
    private int _nativeNpcAngle
    {
        get => NativeState?[0x49] ?? _unboundNativeAngle;
        set { if (NativeState is { } state) state[0x49] = value; else _unboundNativeAngle = value; }
    }
    private int _animationFrame;
    private bool _animationParameterConsumed;
    private double _animationTicks;
    private double _unboundFaceCooldown;
    private double _faceCooldownFrames
    {
        get => NativeState?[0x6b] ?? _unboundFaceCooldown;
        set { if (NativeState is { } state) state[0x6b] = (int)value; else _unboundFaceCooldown = value; }
    }
    private Vector2 _scriptDrawOffset;
    private bool _scriptAnimationActive;
    private int _scriptAnimationLoopStart;
    private string _scriptAnimationSource = string.Empty;
    private int[]? _scriptAnimationSourceOffsets;
    private float _animationRate = 1.0f;
    private Color[]? _paletteOverride;
    private bool _sourceGrayscaleInverted = true;
    private bool _blocksLink = true;
    private bool _active = true;
    private bool _flagVisible = true;
    private bool _scriptVisible = true;
    // Object.visible bit 7 starts clear in a newly allocated interaction slot.
    // Graphics/animation setup alone does not admit it to objectQueueDraw.
    private bool _nativeVisible;
    private bool _logicOnly;
    private bool _nativeDrawFlagsCleared;
    private int? _nativeHiddenDrawFlags;
    private bool _terrainEffectsEnabled;
    int? ITerrainShadowSource.TerrainShadowZHigh =>
        _terrainEffectsEnabled ? (int)_scriptDrawOffset.Y : null;
    internal LinkTerrainEffectFrame? CurrentTerrainEffect => GetGroundTerrainEffect(
        ((ITerrainShadowSource)this).TerrainShadowZHigh);
    private float _unboundRadiusY = CollisionRadius, _unboundRadiusX = CollisionRadius;
    private float _collisionRadiusY
    {
        get => NativeState?[0x66] ?? _unboundRadiusY;
        set { if (NativeState is { } state) state[0x66] = (int)value; else _unboundRadiusY = value; }
    }
    private float _collisionRadiusX
    {
        get => NativeState?[0x67] ?? _unboundRadiusX;
        set { if (NativeState is { } state) state[0x67] = (int)value; else _unboundRadiusX = value; }
    }
    private int _graphicsSourceOffset;
    private bool _scriptButtonSensitive;
    private int _unboundPressedAButton;
    internal int PressedAButton
    {
        get => NativeState?[0x71] ?? _unboundPressedAButton;
        set { if (NativeState is { } state) state[0x71] = value; else _unboundPressedAButton = value; }
    }
    private int? _fixedDrawPriority;
    private int _textPosition;
    private NpcRecord _baseRecord;

    public NpcRecord BaseRecord => _baseRecord;
    public NpcRecord Record { get; private set; }
    // objectMarkSolidPosition is an initialization reservation, not a moving
    // collision rectangle. State-selected positions can explicitly relocate it.
    internal Vector2 TimeWarpSolidPosition { get; private set; }
    internal bool TimeWarpSolidMarked { get; set; } = true;
    public bool Active => _active && _flagVisible;
    public string Message => Record.Message;
    public int TextId => NativeState?.Word(0x72) ?? Record.TextId;
    internal NativeInteractionState? NativeState { get; private set; }
    internal bool NativeScriptCollisionRadiiPublished { get; private set; }
    internal bool NativeScriptButtonPublished { get; private set; }
    internal bool NativeScriptTextIdPublished { get; private set; }
    internal void PublishNativeScriptTextId() => NativeScriptTextIdPublished = NativeState is not null;
    internal void PublishNativeScriptButton() => NativeScriptButtonPublished = NativeState is not null;
    internal bool NativeFacingCooldownPublished { get; private set; }
    internal void PublishNativeScriptCollisionRadii() =>
        NativeScriptCollisionRadiiPublished = NativeState is not null;
    public new Vector2 Position
    {
        get => NativeState?.Position ?? base.Position;
        set { if (NativeState is { } state) state.Position = value; base.Position = NativeState?.Position ?? value; }
    }
    internal void BindNativeState(NativeInteractionState? state)
    {
        ProjectNativePosition();
        if (!ReferenceEquals(NativeState, state))
            NativeScriptCollisionRadiiPublished = NativeFacingCooldownPublished = NativeScriptButtonPublished = NativeScriptTextIdPublished = false;
        NativeState = state;
        ProjectNativePosition();
    }
    internal void ProjectNativePosition()
    { if (NativeState is { } state) base.Position = state.Position; }
    public int TextPosition => _textPosition;
    public const float CollisionRadius = 6.0f;
    public const float LinkCollisionRadius = 6.0f;
    internal const int AButtonPointOffset = 10;
    public Rect2 SpriteBounds => new(Position + new Vector2(-8, -8), new Vector2(16, 16));
    public int CurrentFrameColumn => GetFrameColumn();
    public int CurrentAnimationFrame => _animationFrame;
    private int[][]? _nativeFacingCursors;
    private int[]? _nativeScriptCursors;
    internal int? CurrentNativeAnimationPointer => NativeAnimationPointerAfterFrame(_animationFrame);

    internal int? NativeAnimationPointerAfterFrame(int frame)
    {
        if (CurrentAnimation.Count == 0) return null;
        var cursors = _scriptAnimationActive ? _nativeScriptCursors : _nativeFacingCursors?[(int)_facing];
        return cursors?[frame];
    }
    internal void InitializeNativeFacingCursors(int[][] cursors)
    {
        if (cursors.Length != _facingAnimations.Length ||
            cursors.Where((frames, direction) => frames.Length != _facingAnimations[direction].Count).Any())
            throw new InvalidOperationException("Native facing cursor count differs from the imported animation.");
        _nativeFacingCursors = cursors;
    }

    internal bool IsLogicOnly => _logicOnly;
    private bool _nativeGraphicsDeferred;
    private static readonly List<NpcCharacterAnimationFrame> NoAnimation = [];
    // Script controllers that later call interactionInitGraphics own no
    // animation cursor or OAM until that real object visit.
    internal void DeferNativeGraphics()
    {
        if (_logicOnly) throw new InvalidOperationException("Logic-only objects never initialize graphics.");
        _nativeGraphicsDeferred = true;
        SetScriptVisible(false);
        ClearNativeScrollVisibility();
    }

    internal void InitializeDeferredGraphics()
    {
        if (!_nativeGraphicsDeferred) return;
        _nativeGraphicsDeferred = false;
        _animationFrame = 0;
        _animationTicks = 0;
        _animationParameterConsumed = false;
    }

    internal int CurrentAnimationCounter => CurrentAnimation.Count == 0 ? 0 :
        (CurrentAnimation[_animationFrame % CurrentAnimation.Count].Duration - (int)_animationTicks) & 0xff;
    internal int CurrentAnimationParameter => _animationParameterConsumed||CurrentAnimation.Count == 0
        ? 0
        : CurrentAnimation[_animationFrame % CurrentAnimation.Count].Parameter;
    internal int ConsumeAnimationParameter(){int value=CurrentAnimationParameter;_animationParameterConsumed=true;return value;}
    internal Vector2 CurrentAnimationOffset => CurrentAnimation.Count == 0
        ? Vector2.Zero
        : CurrentAnimation[_animationFrame % CurrentAnimation.Count].Offset;
    internal Vector2 ScriptDrawOffset => _scriptDrawOffset;
    internal bool ScriptVisible => _scriptVisible;
    // native visibility owns the draw bit, terrain-effect bit and priority
    // bucket. The default uninitialized scene priority is not a native byte.
    internal int? NativeDrawFlags => _nativeDrawFlagsCleared ? 0 : !_nativeVisible ? _nativeHiddenDrawFlags : ZIndex is not
        (ObjectDrawPriority.FixedHighPriorityZIndex or ObjectDrawPriority.InFrontOfLinkZIndex or
        ObjectDrawPriority.BehindLinkZIndex or ObjectDrawPriority.FixedLowPriorityZIndex)
        ? null
        : (Visible ? 0x80 : 0) | (_terrainEffectsEnabled ? 0x40 : 0) | ObjectDrawPriority.ToVisibleBucket(ZIndex);
    internal Vector2I CurrentAnimationTextureSize => CurrentAnimation.Count == 0
        ? Vector2I.Zero
        : new Vector2I(
            CurrentAnimation[_animationFrame % CurrentAnimation.Count].Texture.GetWidth(),
            CurrentAnimation[_animationFrame % CurrentAnimation.Count].Texture.GetHeight());
    internal int CurrentAnimationOpaquePixels
    {
        get
        {
            if (CurrentAnimation.Count == 0)
                return 0;
            Image image = CurrentAnimation[_animationFrame % CurrentAnimation.Count].Texture.GetImage();
            int count = 0;
            for (int y = 0; y < image.GetHeight(); y++)
            for (int x = 0; x < image.GetWidth(); x++)
            {
                if (image.GetPixel(x, y).A > 0.1f)
                    count++;
            }
            return count;
        }
    }
    internal ulong CurrentAnimationPixelHash
    {
        get
        {
            if (CurrentAnimation.Count == 0)
                return 0;
            byte[] pixels = CurrentAnimation[
                _animationFrame % CurrentAnimation.Count].Texture.GetImage().GetData();
            ulong hash = 14695981039346656037UL;
            foreach (byte value in pixels)
            {
                hash ^= value;
                hash *= 1099511628211UL;
            }
            return hash;
        }
    }
    internal bool CurrentAnimationUsesColor(Color expected)
    {
        if (CurrentAnimation.Count == 0)
            return false;
        using Image image = CurrentAnimation[_animationFrame % CurrentAnimation.Count].Texture.GetImage();
        for (int y = 0; y < image.GetHeight(); y++)
        for (int x = 0; x < image.GetWidth(); x++)
        {
            Color actual = image.GetPixel(x, y);
            if (Mathf.Abs(actual.R - expected.R) <= 1.0f / 255.0f &&
                Mathf.Abs(actual.G - expected.G) <= 1.0f / 255.0f &&
                Mathf.Abs(actual.B - expected.B) <= 1.0f / 255.0f &&
                Mathf.Abs(actual.A - expected.A) <= 1.0f / 255.0f)
                return true;
        }
        return false;
    }
    internal string CurrentScriptAnimationSource => _scriptAnimationSource;
    internal float AnimationRate => _animationRate;
    internal int SourceGraphicsWidth => _sourceImage.GetWidth();
    internal int GraphicsSourceOffset => _graphicsSourceOffset;
    public Vector2I FacingVector => _facing switch
    {
        NpcCharacterFacing.Up => Vector2I.Up,
        NpcCharacterFacing.Right => Vector2I.Right,
        NpcCharacterFacing.Left => Vector2I.Left,
        _ => Vector2I.Down
    };

    public Rect2 BodyBounds => ObjectCollisionBounds;
    internal Vector2 LiveCollisionRadii => new(_collisionRadiusX, _collisionRadiusY);
    public Rect2 ObjectCollisionBounds => new(
        Position - new Vector2(_collisionRadiusX, _collisionRadiusY),
        new Vector2(_collisionRadiusX * 2.0f, _collisionRadiusY * 2.0f));
    public Rect2 LinkBlockingBounds => new(
        Position - new Vector2(
            _collisionRadiusX + LinkCollisionRadius,
            _collisionRadiusY + LinkCollisionRadius),
        new Vector2(
            (_collisionRadiusX + LinkCollisionRadius) * 2.0f,
            (_collisionRadiusY + LinkCollisionRadius) * 2.0f));

    internal static NpcCharacter CreateFromRecord(NpcRecord record, string assetRoot)
    {
        var npc = new NpcCharacter
        {
            Name = $"Npc_{record.Id:x2}_{record.SubId:x2}",
            ZIndex = ObjectDrawPriority.BehindLinkZIndex
        };
        npc.Initialize(record, assetRoot);
        return npc;
    }

    // Background-only interaction controllers own native slots and scripts,
    // but do not load a sprite, choose an animation, or enter the draw queue.
    internal static NpcCharacter CreateLogicOnly(OracleRoomData room, NativeObjectInstruction source) =>
        CreateLogicOnly(room.Group, room.Id, source.Id, source.SubId, new(source.X, source.Y), room.AssetRoot, source.Var03);

    internal static NpcCharacter CreateLogicOnly(int group, int room, int id, int subid, Vector2 position, string assetRoot,
        int var03 = 0)
    {
        var record = new NpcRecord(group, room, id, subid, (int)position.Y, (int)position.X,
            var03, 0, "", 0, 0, 0, false, "", "", "", "", "", NpcImplementationClassification.EventOwned);
        var actor = new NpcCharacter
        {
            Name = $"Interaction_{id:x2}_{subid:x2}", AssetRoot = assetRoot,
            _baseRecord = record, Record = record, _logicOnly = true,
            _scriptVisible = false, _nativeDrawFlagsCleared = true, _blocksLink = false,
            Position = position, TimeWarpSolidPosition = position, Visible = false
        };
        return actor;
    }

    internal void Initialize(NpcRecord record, string assetRoot)
    {
        AssetRoot = assetRoot;
        using var diagnostics = OracleRoomLoadDiagnostics.Begin("npc", record.Group, record.Room, record.SpriteName);
        _baseRecord = record;
        Record = record;
        _active = true;
        _flagVisible = true;
        _scriptVisible = true;
        _nativeVisible = false;
        _logicOnly = false;
        _nativeGraphicsDeferred = false;
        _nativeFacingCursors = null;
        _nativeScriptCursors = null;
        NativeFacingCooldownPublished = NativeScriptButtonPublished = NativeScriptTextIdPublished = false;
        _nativeDrawFlagsCleared = false;
        _nativeHiddenDrawFlags = null;
        _terrainEffectsEnabled = false;
        _scriptDrawOffset = Vector2.Zero;
        Visible = false;
        _sourceImage = OracleGraphicsCache.LoadImage(
            AssetRoot + $"gfx/{record.SpriteName}.png");
        _graphicsSourceOffset = 0;
        _sourceGrayscaleInverted = true;
        _collisionRadiusY = CollisionRadius;
        _collisionRadiusX = CollisionRadius;
        RebuildFacingAnimations();
        Position = new Vector2(record.X, record.Y);
        TimeWarpSolidPosition = Position;
        QueueRedraw();
    }

    public bool BlocksLinkCenter(Vector2 linkCenter)
    {
        if (!Active || !_blocksLink)
            return false;
        // checkObjectsCollided compares Object.xh/yh, not their 8.8
        // fractional bytes. Using precise movement coordinates here can stop
        // Link one rendered pixel early when approaching an NPC from its left
        // or top side, preventing the later object-side resolver from seeing
        // contact at all.
        Vector2 delta = OracleObjectMath.ToPixelPosition(linkCenter) -
            OracleObjectMath.ToPixelPosition(Position);
        return Mathf.Abs(delta.X) < _collisionRadiusX + LinkCollisionRadius &&
            Mathf.Abs(delta.Y) < _collisionRadiusY + LinkCollisionRadius;
    }

    /// <summary>
    /// Port of preventObjectHFromPassingObjectD for an NPC and Link. Unlike
    /// destination collision, the original helper also separates Link when a
    /// moving object enters his collision box during its own update.
    /// </summary>
    internal bool PreventPlayerPassing(Player player) =>
        PreventPlayerPassing(player, _collisionRadiusY, _collisionRadiusX);

    internal bool PreventPlayerPassing(
        Player player,
        float collisionRadiusY,
        float collisionRadiusX)
        =>PreventPlayerPassing(player,Position,collisionRadiusY,collisionRadiusX);

    internal static bool PreventPlayerPassing(Player player, Vector2 position, float collisionRadiusY, float collisionRadiusX)
        => LinkObjectBlocking.PreventPassing(player, position, collisionRadiusY, collisionRadiusX);

    internal void SetCollisionRadii(float radiusY, float radiusX)
    {
        if (radiusY < 0.0f || radiusX < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(radiusY));
        _collisionRadiusY = radiusY;
        _collisionRadiusX = radiusX;
    }

    internal void InitializeCollisionRadii(OracleGame game)
    {
        // scriptCmd_initNpcHitbox ($eb): Ages preserves both radii when
        // Y is already nonzero; Seasons always writes the six-pixel pair.
        if (game == OracleGame.Seasons || _collisionRadiusY == 0)
            SetCollisionRadii(6, 6);
    }

    /// <summary>
    /// Mirrors objectAddToAButtonSensitiveObjectList for scripts whose pressed-A
    /// byte is their interaction trigger instead of an ordinary NPC text ID.
    /// </summary>
    internal Func<bool, bool>? RegisterButton { get; set; }
    internal void SetScriptButtonSensitive(bool sensitive)
    {
        if (sensitive == _scriptButtonSensitive) return;
        if (sensitive) PressedAButton = 0;
        _scriptButtonSensitive = RegisterButton?.Invoke(sensitive) != false && sensitive;
    }

    internal bool RegisterScriptButton(bool replace)
    {
        PressedAButton = 0;
        // objectAddToAButtonSensitiveObjectList writes the source byte
        // before searching for a list entry, even if the list is full.
        PublishNativeScriptButton();
        if (replace) RegisterButton?.Invoke(false);
        _scriptButtonSensitive = RegisterButton?.Invoke(true) != false;
        return _scriptButtonSensitive;
    }
    internal bool ScriptButtonSensitive => _scriptButtonSensitive;
    internal int NativeAngle => _nativeNpcAngle;
    internal int NativeFacingCooldown => (int)_faceCooldownFrames;
    internal void SetNativeAngle(int angle)
    {
        if (angle is < 0 or > 0xff) throw new ArgumentOutOfRangeException(nameof(angle));
        _nativeNpcAngle = angle;
    }

    internal void RelocateRetainedRoom(OracleRoomData room, Vector2 coordinateOffset)
    {
        Position += coordinateOffset;
        int x = (int)Position.X, y = (int)Position.Y;
        _baseRecord = _baseRecord with { Group = room.Group, Room = room.Id, X = x, Y = y };
        Record = Record with { Group = room.Group, Room = room.Id, X = x, Y = y };
        TimeWarpSolidPosition += coordinateOffset;
    }

    internal void SetStatePosition(Vector2 position)
    {
        TimeWarpSolidPosition = position;
        if (Position == position)
            return;
        Position = position;
        QueueRedraw();
    }

    internal void SetDialogue(
        int textId,
        string message,
        bool canFace,
        int textPosition = 0)
    {
        Record = Record with
        {
            TextId = textId,
            Message = message,
            CanFace = canFace
        };
        NativeState?.SetWord(0x72, textId);
        _textPosition = textPosition;
    }

    public bool CanTalkTo(Player player)
    {
        if (!Active || (!_scriptButtonSensitive &&
            (TextId == 0 || string.IsNullOrEmpty(Message))))
            return false;
        return ContainsAButtonPoint(
            player,
            _collisionRadiusY,
            _collisionRadiusX,
            AButtonPointOffset);
    }

    /// <summary>
    /// Exact linkInteractWithAButtonSensitiveObjects point test for native
    /// script actors. Link probes ten pixels in his facing direction and the
    /// object's collision radii use strict high-byte comparisons.
    /// </summary>
    internal bool CanScriptTalkTo(Player player) =>
        CanScriptTalkTo(player, _collisionRadiusY, _collisionRadiusX, AButtonPointOffset);

    internal bool CanScriptTalkTo(
        Player player,
        float collisionRadiusY,
        float collisionRadiusX,
        int pointOffset)
    {
        if (!Active || !_scriptButtonSensitive)
            return false;
        return ContainsAButtonPoint(
            player, collisionRadiusY, collisionRadiusX, pointOffset);
    }

    private bool ContainsAButtonPoint(
        Player player,
        float collisionRadiusY,
        float collisionRadiusX,
        int pointOffset)
    {
        return NativeAButtonProbe.Contains(player, Position, collisionRadiusY, collisionRadiusX, pointOffset);
    }

    public void FaceToward(Vector2 target)
    {
        if (!Record.CanFace)
            return;
        SetFacing(GetFacingToward(target));
    }

    public void UpdateNpc(double delta, Vector2 linkPosition, bool initializeVisibility = true)
    {
        if (!Active)
            return;
        if (initializeVisibility)
        {
            ShowInitializedPresentation();
            // The native fixed-priority owner also owns bit 6. A generic
            // presentation tick must not overwrite its objectSetVisibleXX.
            if (_fixedDrawPriority is null)
                _terrainEffectsEnabled = true;
        }
        SetDrawPriority(linkPosition.Y, 0);
        AdvanceAnimation(delta);
        if (!Record.CanFace)
            return;

        _faceCooldownFrames = Math.Max(0.0, _faceCooldownFrames - delta * FixedUpdateClock.UpdatesPerSecond);
        if (_faceCooldownFrames > 0.0)
            return;

        Vector2 difference = linkPosition - Position;
        NpcCharacterFacing desired = Mathf.Abs(difference.X) + Mathf.Abs(difference.Y) < 0x28
            ? GetFacingToward(linkPosition)
            : NpcCharacterFacing.Down;
        if (desired == _facing)
            return;

        SetFacing(desired);
        _faceCooldownFrames = 30.0;
    }

    /// <summary>
    /// One original update of interactionPushLinkAwayAndUpdateDrawPriority.
    /// Native interaction adapters use this instead of the variable-delta
    /// ordinary-NPC presentation path.
    /// </summary>
    internal void PushPlayerAwayAndUpdateDrawPriority(Player player)
    {
        if (!Active)
            return;
        PreventPlayerPassing(player);
        UpdateDrawPriority(player, withTerrainEffects: true);
    }

    /// <summary>One original update of interactionAnimateAsNpc.</summary>
    internal void AnimateAsNpcOneUpdate(Player player)
    {
        if (!Active)
            return;
        AdvanceAnimationUpdates(1);
        PushPlayerAwayAndUpdateDrawPriority(player);
    }

    /// <summary>
    /// One original update of interactionAnimate followed by
    /// objectSetPriorityRelativeToLink_withTerrainEffects, without the
    /// objectPreventLinkFromPassing call made by interactionAnimateAsNpc.
    /// </summary>
    internal void AnimateAndUpdateDrawPriorityOneUpdate(Player player)
    {
        if (!Active)
            return;
        AdvanceAnimationUpdates(1);
        UpdateDrawPriority(player, withTerrainEffects: true);
    }

    /// <summary>
    /// One original update of npcFaceLinkAndAnimate, including the same
    /// post-change value $1d for its 30-update direction-change counter.
    /// </summary>
    internal void FaceLinkAndAnimateOneUpdate(Player player, bool preventPassing = true)
    {
        if (!Active)
            return;

        if (Record.CanFace)
        {
            NativeFacingCooldownPublished = true;
            if (_faceCooldownFrames > 0.0)
            {
                _faceCooldownFrames = Math.Max(
                    0.0, _faceCooldownFrames - 1.0);
            }
            else
            {
                Vector2 link = OracleObjectMath.ToPixelPosition(player.Position);
                Vector2 target = OracleObjectMath.ToPixelPosition(Position);
                Vector2 difference = link - target;
                float differenceX = Mathf.Abs(difference.X);
                float differenceY = Mathf.Abs(difference.Y);
                NpcCharacterFacing desired =
                    differenceX + differenceY >= 0x28
                        ? NpcCharacterFacing.Down
                        : differenceX >= differenceY
                            ? difference.X >= 0
                                ? NpcCharacterFacing.Right
                                : NpcCharacterFacing.Left
                            : difference.Y >= 0
                                ? NpcCharacterFacing.Down
                                : NpcCharacterFacing.Up;
                if ((int)desired * 8 != _nativeNpcAngle)
                {
                    _nativeNpcAngle = (int)desired * 8;
                    SetFacingAndRestartAnimation(desired);
                    // the source loads 30, then falls through to DEC before
                    // storing the counter.
                    _faceCooldownFrames = 29.0;
                }
            }
        }

        if (preventPassing)
            AnimateAsNpcOneUpdate(player);
        else
            AnimateAndUpdateDrawPriorityOneUpdate(player);
    }

    /// <summary>
    /// One update of impaNpc_faceLinkIfClose followed by
    /// interactionAnimateAsNpc. Unlike npcFaceLinkAndAnimate, this helper has
    /// no direction-change cooldown and falls back to animation $02 when Link
    /// is at least $28 pixels away.
    /// </summary>
    internal void FaceLinkImmediatelyAndAnimateAsNpcOneUpdate(Player player)
    {
        if (!Active)
            return;

        Vector2 link = OracleObjectMath.ToPixelPosition(player.Position);
        Vector2 target = OracleObjectMath.ToPixelPosition(Position);
        Vector2 difference = link - target;
        float differenceX = Mathf.Abs(difference.X);
        float differenceY = Mathf.Abs(difference.Y);
        NpcCharacterFacing desired =
            differenceX + differenceY >= 0x28
                ? NpcCharacterFacing.Down
                : differenceX >= differenceY
                    ? difference.X >= 0
                        ? NpcCharacterFacing.Right
                        : NpcCharacterFacing.Left
                    : difference.Y >= 0
                        ? NpcCharacterFacing.Down
                        : NpcCharacterFacing.Up;
        if ((int)desired * 8 != _nativeNpcAngle)
        {
            _nativeNpcAngle = (int)desired * 8;
            SetFacingAndRestartAnimation(desired);
        }

        AnimateAsNpcOneUpdate(player);
    }

    internal void ResetNativeNpcFacingState()
    {
        // Interaction.angle and Interaction.invincibilityCounter both begin
        // at zero independently of the animation selected during state 0.
        _nativeNpcAngle = ObjectAngle.Up;
        _faceCooldownFrames = 0.0;
    }

    internal void FaceDownAndResetNativeNpcCooldown()
    {
        // goron_faceDown writes angle=$10 and invincibilityCounter=$00
        // before installing animation $02, even if already facing down.
        _nativeNpcAngle = ObjectAngle.Down;
        _faceCooldownFrames = 0;
        SetFacingDirection(Vector2I.Down);
        _animationFrame = 0;
        _animationTicks = 0;
    }

    internal void UpdateDrawPriority(Player link, int zHigh = 0, bool withTerrainEffects = false) =>
        UpdateDrawPriority(link.NativeObjectPriorityY, zHigh, withTerrainEffects);

    internal void UpdateDrawPriority(Vector2 linkPosition, int zHigh = 0,
        bool withTerrainEffects = false) => UpdateDrawPriority(linkPosition.Y, zHigh, withTerrainEffects);

    private void UpdateDrawPriority(float linkY, int zHigh, bool withTerrainEffects)
    {
        // objectSetPriorityRelativeToLink[_withTerrainEffects] writes bit 7.
        ShowInitializedPresentation();
        _terrainEffectsEnabled = withTerrainEffects;
        SetDrawPriority(linkY, zHigh);
    }

    private void SetDrawPriority(float linkY, int zHigh)
    {
        if (_fixedDrawPriority is int fixedDrawPriority)
        {
            ZIndex = fixedDrawPriority;
            return;
        }

        ZIndex = ObjectDrawPriority.RelativeToLink(Position.Y, linkY, zHigh);
    }

    internal void SetFixedDrawPriority(int zIndex, bool withTerrainEffects = false)
    {
        SetExplicitDrawPriority(zIndex, withTerrainEffects);
        _fixedDrawPriority = zIndex;
    }

    // One native objectSetVisibleXX write; a later relative-priority routine
    // must still be able to change the draw bucket.
    internal void SetExplicitDrawPriority(int zIndex, bool withTerrainEffects = false)
    {
        _fixedDrawPriority = null;
        _terrainEffectsEnabled = withTerrainEffects;
        ZIndex = zIndex;
        ShowInitializedPresentation();
    }

    internal void ClearFixedDrawPriority() => _fixedDrawPriority = null;

    internal void SetTerrainEffectsEnabled(bool enabled)
    {
        if (_terrainEffectsEnabled == enabled) return;
        _terrainEffectsEnabled = enabled;
        QueueRedraw();
    }

    internal void SetScriptDrawOffset(Vector2 offset)
    {
        if (_scriptDrawOffset.IsEqualApprox(offset))
            return;

        _scriptDrawOffset = offset;
        QueueRedraw();
    }

    internal void SetScriptVisible(bool visible)
    {
        if (visible && (_logicOnly || _nativeGraphicsDeferred))
            throw new InvalidOperationException("An interaction without initialized graphics cannot publish a sprite.");
        _scriptVisible = visible;
        if (visible) { _nativeVisible = true; _nativeDrawFlagsCleared = false; }
        RefreshVisibility();
        QueueRedraw();
    }

    internal void ShowInitializedPresentation()
    {
        if (_logicOnly)
            throw new InvalidOperationException("A logic-only interaction cannot publish a sprite.");
        _nativeVisible = true;
        _nativeDrawFlagsCleared = false;
        RefreshVisibility();
    }

    internal override void ClearNativeScrollVisibility() => ClearNativeVisibility();

    // native scroll rejection clears the entire visible byte.
    internal void ClearNativeVisibility()
    {
        _nativeVisible = false;
        _nativeDrawFlagsCleared = true;
        _terrainEffectsEnabled = false;
        if (NativeState is { } state) state[0x5a] = 0;
        RefreshVisibility();
    }

    // objectSetInvisible clears only bit 7, preserving priority and terrain bits.
    internal void HideNativeSprite()
    {
        _nativeHiddenDrawFlags = NativeDrawFlags is int flags ? flags & 0x7f : null;
        _nativeVisible = false;
        if (NativeState is { } state) state[0x5a] &= 0x7f;
        RefreshVisibility();
    }

    private void RefreshVisibility() => Visible = Active && _scriptVisible && _nativeVisible;

    // replace the OAM source without reinitializing the actor or resetting its position.
    internal void SetScriptSprite(string sprite, int tileBase, int palette, string encodedAnimation)
    {
        _sourceImage = OracleGraphicsCache.LoadImage(AssetRoot + $"gfx/{sprite}.png");
        _graphicsSourceOffset = 0;
        Record = Record with { SpriteName = sprite, TileBase = tileBase, Palette = palette };
        RebuildFacingAnimations();
        SetScriptAnimation(encodedAnimation);
    }

    internal void SetScriptAnimation(string encodedAnimation) =>
        SetScriptAnimation(encodedAnimation, frameSourceOffsets: null);

    internal void SetScriptAnimation(
        string encodedAnimation,
        int[]? frameSourceOffsets, int[]? nativeAnimationCursors = null)
    {
        _scriptAnimationSource = encodedAnimation;
        _nativeScriptCursors = nativeAnimationCursors;
        _scriptAnimationSourceOffsets = frameSourceOffsets is null
            ? null
            : (int[])frameSourceOffsets.Clone();
        RebuildScriptAnimation();
        if (_nativeScriptCursors is { } cursors && cursors.Length != _scriptAnimation.Count)
            throw new InvalidOperationException("Native script cursor count differs from the imported animation.");
        _animationFrame = 0;
        _animationTicks = 0.0;
        _animationParameterConsumed=false;
        QueueRedraw();
    }

    private void RebuildScriptAnimation()
    {
        _scriptAnimation.Clear();
        _scriptAnimationLoopStart = AnimationLoopStart(_scriptAnimationSource);
        _scriptAnimation.AddRange(BuildPositionedAnimation(
            _sourceImage, _scriptAnimationSource, Record.TileBase, Record.Palette,
            _graphicsSourceOffset, _paletteOverride, _sourceGrayscaleInverted,
            _scriptAnimationSourceOffsets, _scriptPaletteOverrides));
        _scriptAnimationActive = _scriptAnimation.Count > 0;
    }

    internal void SetScriptPaletteOverrides(IReadOnlyDictionary<int, Color[]> palettes)
    {
        var copy = new Dictionary<int, Color[]>();
        foreach (var (index, colors) in palettes)
        {
            if (index is < 0 or > 7 || colors.Length != 4)
                throw new ArgumentException("A script sprite palette must contain four colors at an index $00-$07.", nameof(palettes));
            copy.Add(index, (Color[])colors.Clone());
        }
        _scriptPaletteOverrides = copy;
        int frame = _animationFrame;
        double ticks = _animationTicks;
        RebuildScriptAnimation();
        _animationFrame = frame;
        _animationTicks = ticks;
        QueueRedraw();
    }

    internal void SetFacingDirection(Vector2I direction, bool restartAnimation = false)
    {
        if (restartAnimation)
        {
            SetFacingAndRestartAnimation(direction == Vector2I.Up ? NpcCharacterFacing.Up
                : direction == Vector2I.Right ? NpcCharacterFacing.Right
                : direction == Vector2I.Left ? NpcCharacterFacing.Left
                : NpcCharacterFacing.Down);
            QueueRedraw();
            return;
        }
        // leaving a scripted animation installs a new facing animation even
        // when the direction itself is unchanged (eg. Goron punching -> down).
        if (_scriptAnimationActive)
        {
            _animationFrame = 0;
            _animationTicks = 0;
        }
        _scriptAnimationSource = string.Empty;
        _scriptAnimationSourceOffsets = null;
        _scriptAnimationActive = false;
        SetFacing(direction == Vector2I.Up ? NpcCharacterFacing.Up
            : direction == Vector2I.Right ? NpcCharacterFacing.Right
            : direction == Vector2I.Left ? NpcCharacterFacing.Left
            : NpcCharacterFacing.Down);
        QueueRedraw();
    }

    internal void SetDirectionalAnimations(
        string upAnimation,
        string rightAnimation,
        string downAnimation,
        string leftAnimation)
    {
        _nativeFacingCursors = null; // replacing directional source invalidates the previous cursor metadata.
        Record = Record with
        {
            UpAnimation = upAnimation,
            RightAnimation = rightAnimation,
            DownAnimation = downAnimation,
            LeftAnimation = leftAnimation
        };
        RebuildFacingAnimations();
        _scriptAnimation.Clear();
        _scriptAnimationSource = string.Empty;
        _scriptAnimationSourceOffsets = null;
        _scriptAnimationActive = false;
        _scriptAnimationLoopStart = 0;
        _animationFrame = 0;
        _animationTicks = 0.0;
        QueueRedraw();
    }

    internal void SetBlocksLink(bool blocksLink) => _blocksLink = blocksLink;

    /// <summary>
    /// Applies m_ObjectGfxHeader's optional byte offset into an uncompressed
    /// source sheet. The object's OAM tile base remains independent because it
    /// describes the destination VRAM layout, not this source-file address.
    /// </summary>
    internal void SetGraphicsSourceOffset(int sourceOffset)
    {
        if (sourceOffset < 0 || (sourceOffset & 0x0f) != 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sourceOffset),
                "Object graphics source offsets must be non-negative and 8x8-tile aligned.");
        }
        if (_graphicsSourceOffset == sourceOffset)
            return;

        int frame = _animationFrame;
        double ticks = _animationTicks;
        _graphicsSourceOffset = sourceOffset;
        RebuildFacingAnimations();
        if (_scriptAnimationActive &&
            !string.IsNullOrEmpty(_scriptAnimationSource))
        {
            RebuildScriptAnimation();
        }
        _animationFrame = CurrentAnimation.Count == 0
            ? 0
            : Math.Min(frame, CurrentAnimation.Count - 1);
        _animationTicks = ticks;
        QueueRedraw();
    }

    internal void SetAnimationRate(float rate)
    {
        _animationRate = Math.Max(0.0f, rate);
    }

    // bank0.interactionAnimateBasedOnSpeed: an active movement counter
    // selects up to four native animation calls, otherwise exactly one.
    internal static int NativeAnimationUpdatesBySpeed(int movementCounter, int speed) =>
        movementCounter == 0 ? 1 :
        speed >= ObjectSpeed.Speed300 ? 4 :
        speed >= ObjectSpeed.Speed200 ? 3 :
        speed >= ObjectSpeed.Speed100 ? 2 : 1;

    internal void ContinueDirectionalAnimationFrom(NpcCharacter source)
    {
        if (source._scriptAnimationActive || _scriptAnimationActive ||
            Record.SpriteName != source.Record.SpriteName ||
            Record.UpAnimation != source.Record.UpAnimation || Record.RightAnimation != source.Record.RightAnimation ||
            Record.DownAnimation != source.Record.DownAnimation || Record.LeftAnimation != source.Record.LeftAnimation)
            throw new InvalidOperationException(
                $"NPC ${Record.Id:x2}:${Record.SubId:x2} cannot retain animation from incompatible directional graphics.");
        SetFacingDirection(source.FacingVector);
        _animationFrame = source._animationFrame;
        _animationTicks = source._animationTicks;
        _animationParameterConsumed = source._animationParameterConsumed;
        QueueRedraw();
    }

    /// <summary>
    /// Advances the animation by an exact number of interactionAnimate calls.
    /// Cutscene interactions use this when their script changes animation or
    /// speed before the animation helper runs later in the same update.
    /// </summary>
    internal void AdvanceAnimationUpdates(int updates)
    {
        if (updates <= 0)
            return;
        AdvanceAnimationTicks(updates);
    }

    internal void ForceNextAnimationFrame()
    {
        List<NpcCharacterAnimationFrame> animation = CurrentAnimation;
        if (animation.Count <= 1)
            return;
        _animationFrame++;
        if (_animationFrame >= animation.Count)
            _animationFrame = CurrentAnimationLoopStart;
        _animationTicks = 0.0;
        _animationParameterConsumed=false;
        QueueRedraw();
    }

    internal void SetSourceGrayscaleInverted(bool inverted)
    {
        if (_sourceGrayscaleInverted == inverted)
            return;

        _sourceGrayscaleInverted = inverted;
        RebuildFacingAnimations();
        if (!string.IsNullOrEmpty(_scriptAnimationSource))
        {
            RebuildScriptAnimation();
        }
        QueueRedraw();
    }

    internal void AdjustInitialAnimationCounter(int adjustment)
    {
        List<NpcCharacterAnimationFrame> animation = CurrentAnimation;
        if (animation.Count == 0)
            return;
        int duration = animation[_animationFrame].Duration;
        int remaining = (duration + adjustment) & 0xff;
        SetAnimationCounter(remaining);
    }

    /// <summary>
    /// Writes the current frame's Interaction.animCounter byte. Scripted
    /// interactions use this to freeze or phase an animation without owning a
    /// second presentation counter.
    /// </summary>
    internal void SetAnimationCounter(int remaining)
    {
        if (remaining is < 0 or > 0xff)
            throw new ArgumentOutOfRangeException(nameof(remaining));
        List<NpcCharacterAnimationFrame> animation = CurrentAnimation;
        if (animation.Count == 0)
            return;
        int duration = animation[_animationFrame].Duration;
        // interactionAnimate decrements a byte: $00 takes 256 calls to
        // reach the next frame, rather than advancing on the next call.
        _animationTicks = duration - (remaining == 0 ? 256 : remaining);
    }

    internal void SetSpritePalette(Color[] palette)
    {
        if (palette.Length != 4)
            throw new ArgumentException("A GBC OBJ palette must contain four colors.", nameof(palette));
        _paletteOverride = (Color[])palette.Clone();
        RebuildFacingAnimations();
        _scriptAnimation.Clear();
        _scriptAnimationSource = string.Empty;
        _scriptAnimationActive = false;
        _scriptAnimationLoopStart = 0;
        _animationFrame = 0;
        _animationTicks = 0.0;
        QueueRedraw();
    }

    /// <summary>
    /// Applies an interaction's explicit oamFlags palette bits. Most NPCs use
    /// their graphics record's base palette, but native handlers can replace
    /// those bits after interactionInitGraphics (for example $3c:$03).
    /// </summary>
    private int? _sourceOamFlags;
    internal int? NativeExplicitOamFlags => _sourceOamFlags is int flags
        ? (flags & 0xf8) | Record.Palette : null;

    // A concrete source handler selects the atlas bank and palette together.
    // The managed sprite still renders through its actual source image.
    internal void SetSourceOamFlags(int flags)
    {
        if (flags is < 0 or > 0xff) throw new ArgumentOutOfRangeException(nameof(flags));
        _sourceOamFlags = flags;
        SetBasePalette(flags & 7);
    }

    internal void SetBasePalette(int palette)
    {
        if (palette is < 0 or > 7)
            throw new ArgumentOutOfRangeException(nameof(palette));
        if (Record.Palette == palette)
            return;

        int frame = _animationFrame;
        double ticks = _animationTicks;
        Record = Record with { Palette = palette };
        RebuildFacingAnimations();
        if (_scriptAnimationActive && !string.IsNullOrEmpty(_scriptAnimationSource))
        {
            RebuildScriptAnimation();
            _animationFrame = _scriptAnimation.Count == 0
                ? 0
                : Math.Min(frame, _scriptAnimation.Count - 1);
            _animationTicks = ticks;
        }
        QueueRedraw();
    }

    internal void SetScriptPaletteOverride(Color[]? palette)
    {
        _paletteOverride = palette is null ? null : (Color[])palette.Clone();
        // native oamFlags writes can recolor graphics-default frames without
        // a setanimation command (pastGuySubid3Script's stone transition).
        // Keep those facing frames synchronized with the live override too.
        RebuildFacingAnimations();
        if (!_scriptAnimationActive || string.IsNullOrEmpty(_scriptAnimationSource))
        {
            QueueRedraw();
            return;
        }

        int frame = _animationFrame;
        double ticks = _animationTicks;
        RebuildScriptAnimation();
        _animationFrame = _scriptAnimation.Count == 0
            ? 0
            : Math.Min(frame, _scriptAnimation.Count - 1);
        _animationTicks = ticks;
        QueueRedraw();
    }

    internal void AppendScriptGraphics(string spriteName, bool invertExtra = false)
    {
        // each loaded-object graphics slot occupies $20 8x8 tiles, or 128
        // pixels in the disassembly PNG representation. Short compressed
        // sheets leave the remainder of their VRAM slot blank; the next
        // chained header still begins on the following slot boundary.
        _sourceImage = OracleGraphicsCache.AppendGraphics(
            _sourceImage, AssetRoot + $"gfx/{spriteName}.png", invertExtra);
    }

    internal void SetActive(bool active)
    {
        bool wasActive = Active;
        _active = active;
        RefreshVisibility();
        if (wasActive != Active) NativeActivationChanged?.Invoke(Active);
        QueueRedraw();
    }

    internal Action<bool>? NativeActivationChanged { get; set; }

    internal void SetFlagVisible(bool visible)
    {
        bool wasActive = Active;
        _flagVisible = visible;
        RefreshVisibility();
        if (wasActive != Active) NativeActivationChanged?.Invoke(Active);
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        // the puddle animation advances with the shared update counter even
        // when this NPC's own animation and object updates are frozen.
        if (_terrainEffectsEnabled) QueueRedraw();
    }

    public override void _Draw()
    {
        if (!_nativeVisible || !Active || !_scriptVisible) return;
        List<NpcCharacterAnimationFrame> animation = CurrentAnimation;
        if (animation.Count > 0)
        {
            NpcCharacterAnimationFrame frame = animation[_animationFrame % animation.Count];
            DrawTexture(
                frame.Texture,
                frame.Offset + SourceOamDrawOffset + _scriptDrawOffset);
        }
        if (CurrentTerrainEffect is { } terrain)
            DrawTexture(terrain.Texture, terrain.Offset + SourceOamDrawOffset);
    }

    private void AdvanceAnimation(double delta)
    {
        AdvanceAnimationTicks(delta * FixedUpdateClock.UpdatesPerSecond * _animationRate);
    }

    private void AdvanceAnimationTicks(double ticks)
    {
        List<NpcCharacterAnimationFrame> animation = CurrentAnimation;
        if (animation.Count == 0)
            return;
        _animationTicks += ticks;
        while (_animationTicks >= animation[_animationFrame].Duration)
        {
            _animationTicks -= animation[_animationFrame].Duration;
            _animationFrame++;
            _animationParameterConsumed=false;
            if (_animationFrame >= animation.Count)
                _animationFrame = CurrentAnimationLoopStart;
            QueueRedraw();
        }
    }

    private List<NpcCharacterAnimationFrame> CurrentAnimation => _nativeGraphicsDeferred ? NoAnimation : _scriptAnimationActive
        ? _scriptAnimation
        : _facingAnimations[(int)_facing];

    private int CurrentAnimationLoopStart => _scriptAnimationActive
        ? Mathf.Clamp(_scriptAnimationLoopStart, 0, Math.Max(0, _scriptAnimation.Count - 1))
        : Mathf.Clamp(_facingAnimationLoopStarts[(int)_facing], 0,
            Math.Max(0, _facingAnimations[(int)_facing].Count - 1));

    private NpcCharacterFacing GetFacingToward(Vector2 target)
    {
        Vector2 delta = target - Position;
        if (Mathf.Abs(delta.X) > Mathf.Abs(delta.Y))
            return delta.X > 0 ? NpcCharacterFacing.Right : NpcCharacterFacing.Left;
        return delta.Y > 0 ? NpcCharacterFacing.Down : NpcCharacterFacing.Up;
    }

    private void SetFacing(NpcCharacterFacing facing)
    {
        if (_facing == facing)
            return;
        _facing = facing;
        _animationFrame = 0;
        _animationTicks = 0.0;
        QueueRedraw();
    }

    private void SetFacingAndRestartAnimation(NpcCharacterFacing facing)
    {
        _scriptAnimationSource = string.Empty;
        _scriptAnimationSourceOffsets = null;
        _scriptAnimationActive = false;
        _facing = facing;
        _animationFrame = 0;
        _animationTicks = 0.0;
        QueueRedraw();
    }

    private int GetFrameColumn()
    {
        int frameBase = Record.TileBase / 4;
        return frameBase + _facing switch
        {
            NpcCharacterFacing.Up => 1,
            NpcCharacterFacing.Right => 2,
            NpcCharacterFacing.Left => 2,
            _ => 0
        };
    }

    private void RebuildFacingAnimations()
    {
        foreach (List<NpcCharacterAnimationFrame> animation in _facingAnimations)
            animation.Clear();
        string up = Record.UpAnimation;
        string right = Record.RightAnimation;
        string down = Record.DownAnimation;
        string left = Record.LeftAnimation;
        _facingAnimationLoopStarts[(int)NpcCharacterFacing.Up] = AnimationLoopStart(up);
        _facingAnimationLoopStarts[(int)NpcCharacterFacing.Right] = AnimationLoopStart(right);
        _facingAnimationLoopStarts[(int)NpcCharacterFacing.Down] = AnimationLoopStart(down);
        _facingAnimationLoopStarts[(int)NpcCharacterFacing.Left] = AnimationLoopStart(left);
        _facingAnimations[(int)NpcCharacterFacing.Up].AddRange(BuildAnimation(
            _sourceImage, up, Record.TileBase, Record.Palette,
            _graphicsSourceOffset,
            _paletteOverride, _sourceGrayscaleInverted));
        _facingAnimations[(int)NpcCharacterFacing.Right].AddRange(BuildAnimation(
            _sourceImage, right, Record.TileBase, Record.Palette,
            _graphicsSourceOffset,
            _paletteOverride, _sourceGrayscaleInverted));
        _facingAnimations[(int)NpcCharacterFacing.Down].AddRange(BuildAnimation(
            _sourceImage, down, Record.TileBase, Record.Palette,
            _graphicsSourceOffset,
            _paletteOverride, _sourceGrayscaleInverted));
        _facingAnimations[(int)NpcCharacterFacing.Left].AddRange(BuildAnimation(
            _sourceImage, left, Record.TileBase, Record.Palette,
            _graphicsSourceOffset,
            _paletteOverride, _sourceGrayscaleInverted));
    }

    private static int AnimationLoopStart(string encodedAnimation)
    {
        return OracleGraphicsCache.GetAnimationDefinition(encodedAnimation).LoopStart;
    }

    private static IEnumerable<NpcCharacterAnimationFrame> BuildAnimation(
        Image source,
        string encodedAnimation,
        int tileBase,
        int basePalette,
        int sourceOffset,
        Color[]? paletteOverride,
        bool sourceGrayscaleInverted)
    {
        AnimationDefinition definition =
            OracleGraphicsCache.GetAnimationDefinition(encodedAnimation);
        foreach (AnimationFrameDefinition frame in definition.Frames)
        {
            yield return new NpcCharacterAnimationFrame(
                BuildOamTexture(
                    source, frame.EncodedOam, tileBase, basePalette,
                    paletteOverride, sourceGrayscaleInverted, sourceOffset),
                frame.Duration,
                frame.Parameter,
                new Vector2(-16, -16));
        }
    }

    private static IEnumerable<NpcCharacterAnimationFrame> BuildPositionedAnimation(
        Image source,
        string encodedAnimation,
        int tileBase,
        int basePalette,
        int sourceOffset,
        Color[]? paletteOverride,
        bool sourceGrayscaleInverted,
        int[]? frameSourceOffsets = null,
        IReadOnlyDictionary<int, Color[]>? paletteOverrides = null)
    {
        AnimationDefinition definition =
            OracleGraphicsCache.GetAnimationDefinition(encodedAnimation);
        if (frameSourceOffsets is not null &&
            frameSourceOffsets.Length != definition.Frames.Length)
        {
            throw new InvalidOperationException(
                $"Positioned NPC animation has {definition.Frames.Length} " +
                $"frames but {frameSourceOffsets.Length} source offsets.");
        }
        for (int index = 0; index < definition.Frames.Length; index++)
        {
            AnimationFrameDefinition frame = definition.Frames[index];
            int frameSourceOffset = sourceOffset +
                (frameSourceOffsets?[index] ?? 0);
            (Texture2D texture, Vector2 offset) = paletteOverrides is not null
                ? BuildPositionedOamTextureWithPaletteOverrides(
                    source, frame.EncodedOam, tileBase, basePalette, paletteOverrides,
                    sourceGrayscaleInverted, frameSourceOffset)
                : BuildPositionedOamTexture(
                source, frame.EncodedOam, tileBase, basePalette,
                paletteOverride, sourceGrayscaleInverted, frameSourceOffset);
            yield return new NpcCharacterAnimationFrame(
                texture, frame.Duration, frame.Parameter, offset);
        }
    }


}

internal enum NpcCharacterFacing
{
    Up,
    Right,
    Down,
    Left
}

internal sealed record NpcCharacterAnimationFrame(Texture2D Texture, int Duration, int Parameter, Vector2 Offset);
