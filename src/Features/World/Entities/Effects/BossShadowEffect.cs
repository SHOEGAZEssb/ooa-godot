
namespace Oracles;

/// <summary>
/// PART_SHADOW ($07), attached to an airborne boss object. The original part
/// alternates visibility each update and chooses its size from the parent's
/// signed Z high byte.
/// </summary>
public partial class BossShadowEffect : TransitionOffsetNode2D
{

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, BossShadowEffectDefinition> Definitions = new(System.StringComparer.Ordinal);
    static BossShadowEffect() => OracleGraphicsCache.RegisterApplicationCache(Definitions.Clear);
    private Func<Vector2> _parentPosition = null!;
    private Func<int> _parentZ = null!;
    private Func<bool> _parentExists = null!;
    private BossShadowEffectDefinition _definition = null!;
    private int _size;
    private int _yOffset;
    private bool _initialized;
    private Node2D? _parent;
    internal int? NativeParentAddress { get; private set; }
    private Func<int?>? _parentIdentity;
    // partCode07 initializes the expected enemy identity on the first
    // part visit, then retires the shadow when the parent identity changes.
    internal int? NativeParentId { get; private set; }
    internal int NativeVisibleFlags { get; private set; }
    // The part takes the parent's high XYZ then explicitly writes zh=0.
    // Its own ground projection is separate from the parent's airborne Z.
    internal int GroundZFixed { get; private set; }
    internal int? NativeOamFlags => _initialized ? _definition.Palette : null;
    internal int NativeTileOffset => _definition.TileBase;

    public bool Finished { get; private set; }
    internal bool InitializationPending => !_initialized && !Finished;
    internal int NativeState => _initialized ? 1 : 0;
    internal int AnimationIndex { get; private set; }
    internal int Size => _size;
    internal int YOffset => _yOffset;
    internal void SetSize(int size)
    {
        if(size is <0 or >2)throw new ArgumentOutOfRangeException(nameof(size));
        _size=size;
    }

    internal void Initialize(string assetRoot,
        Func<Vector2> parentPosition,
        Func<int> parentZ,
        Func<bool> parentExists,
        int size,
        int yOffset, Node2D? parent = null, int? nativeParentAddress = null, Func<int?>? parentIdentity = null)
    {
        AssetRoot = assetRoot;
        if (size is < 0 or > 2)
            throw new ArgumentOutOfRangeException(nameof(size));

        _definition = Definitions.GetOrAdd(AssetRoot, LoadDefinition);
        _parentPosition = parentPosition;
        _parent = parent;
        NativeParentAddress = nativeParentAddress;
        _parentIdentity = parentIdentity;
        NativeParentId = null;
        NativeVisibleFlags = 0;
        _parentZ = parentZ;
        _parentExists = parentExists;
        _size = size;
        _yOffset = yOffset;
        GroundZFixed = 0;
        Position = Vector2.Zero; // allocation stores only the parent reference, not its position.
        Visible = false;
        QueueRedraw();
    }

    internal void UpdateFrame()
    {
        if (Finished)
            return;
        if (!_initialized)
        {
            _initialized = true;
            NativeParentId = _parentIdentity?.Invoke();
            PublishVisibility(0x83);
        }
        if (_parent is not null && !GodotObject.IsInstanceValid(_parent) || !_parentExists() ||
            _parentIdentity is not null && (NativeParentId is null || _parentIdentity() != NativeParentId))
        {
            Finished = true;
            PublishVisibility(0);
            return;
        }

        Vector2 parent = (_parent?.Position ?? _parentPosition()).Floor();
        Position = new((int)parent.X&255,((int)parent.Y+_yOffset)&255);
        GroundZFixed &= 0xff; // partCode07's explicit zh clear after objectTakePositionWithOffset.
        int z = _parentZ();
        if (z == 0)
        {
            PublishVisibility(NativeVisibleFlags & 0x7f);
            return;
        }

        // partCode07 works on the parent's raw Z high byte. The four entries
        // correspond to >=-$20, >=-$40, >=-$60, and higher than -$60.
        AnimationIndex = AnimationIndexFor(_size, z);
        PublishVisibility(NativeVisibleFlags ^ 0x80);
        QueueRedraw();
    }

    private void PublishVisibility(int flags)
    {
        NativeVisibleFlags = flags;
        Visible = (flags & 0x80) != 0;
    }

    internal override void ClearNativeScrollVisibility()
    {
        PublishVisibility(0);
        base.ClearNativeScrollVisibility();
    }

    internal static int AnimationIndexFor(int size, int z)
    {
        if (size is < 0 or > 2)
            throw new ArgumentOutOfRangeException(nameof(size));
        int rawZ = z & 0xff;
        int heightBand = rawZ >= 0xe0 ? 0
            : rawZ >= 0xc0 ? 1
            : rawZ >= 0xa0 ? 2
            : 3;
        ReadOnlySpan<int> animationIndices =
        [1, 1, 0, 0, 2, 1, 1, 0, 3, 2, 1, 0];
        return animationIndices[size * 4 + heightBand];
    }

    public override void _Draw()
    {
        if (!Finished)
        {
            DrawTexture(
                _definition.Textures[AnimationIndex],
                new Vector2(-16, -16 + (GroundZFixed >> 8)) + TransitionDrawOffset);
        }
    }

    private static BossShadowEffectDefinition LoadDefinition(string assetRoot)
    {
        GeneratedTable table = GeneratedTable.Load(
            assetRoot + "effects/boss_shadow.tsv",
            new GeneratedTableSchema(
                "boss shadow",
                GeneratedTableKeySemantics.Ordered,
                ["sprite", "tile-base", "palette", "animation-0",
                 "animation-1", "animation-2", "animation-3"],
                headerRequired: true));
        GeneratedTableRow row = table.SingleRow();
        string sprite = row.RequiredString(0);
        int tileBase = row.UnsignedDecimal(1);
        int palette = row.UnsignedDecimal(2);
        Image source = OracleGraphicsCache.LoadImage(
            assetRoot + $"gfx/{sprite}.png");
        var textures = new Texture2D[4];
        for (int index = 0; index < textures.Length; index++)
        {
            textures[index] = OracleOamCompositor.BuildOamTexture(
                source, row.RequiredString(3 + index), tileBase, palette);
        }
        return new BossShadowEffectDefinition(sprite, tileBase, palette, textures);
    }
}

internal sealed record BossShadowEffectDefinition(string Sprite, int TileBase, int Palette, Texture2D[] Textures);
