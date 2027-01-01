
namespace Oracles;

/// <summary>
/// INTERAC_SHOVELDEBRIS ($0a): initialization, a 14-update directional frame moving at
/// SPEED_80 with speedZ=-$240 and gravity $60.
/// </summary>
internal partial class ShovelDebrisEffect : FixedEffectNode2D
{
    private sealed record Definition(int Direction, int Lifetime, int Speed, int InitialSpeedZ, int Gravity, int Palette, Texture2D Texture);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Root, int Direction), Definition> Definitions = new();
    static ShovelDebrisEffect() => OracleGraphicsCache.RegisterApplicationCache(Definitions.Clear);
    private Definition _definition = null!;
    private Vector2 _precisePosition;
    private int _zFixed;
    private int _speedZ;
    private int _elapsedFrames;
    private bool _initialized;
    private OracleRuntimeState _movementMemory = null!;


    internal override bool Finished { get; private protected set; }
    internal int ElapsedFrames => _elapsedFrames;
    internal bool Initialized => _initialized;
    internal int NativeVisibleFlags => _initialized && Visible ? 0x83 : 0;
    internal int NativeRenderOamFlags =>
        InteractionGraphicsHeaders.For(AssetRoot).GetRenderOamFlags(0x0a,0, _definition.Palette);
    internal int CurrentParameter => _elapsedFrames < _definition.Lifetime ? 0 : 0xff;
    internal Texture2D CurrentTexture => _definition.Texture;
    internal int ZFixed => _zFixed;
    internal int SpeedZ => _speedZ;
    internal int NativeDirection => _definition.Direction;
    internal int NativeSpeed => _definition.Speed;
    internal Vector2 PrecisePosition => _precisePosition;

    internal void Initialize(OracleRuntimeState memory, string assetRoot, Vector2 position, Vector2I direction)
    {
        _movementMemory = memory;
        AssetRoot = assetRoot;
        Visible = false;
        int index = OracleObjectMath.StrictCardinalDirectionIndex(direction);
        _definition = Definitions.GetOrAdd((assetRoot, index), LoadDefinition);
        _speedZ = _definition.InitialSpeedZ;
        _precisePosition = position;
        Position = OracleObjectMath.ToPixelPosition(position);
        QueueRedraw();
    }

    private static Definition LoadDefinition((string Root, int Direction) key)
    {
        var (assetRoot, index) = key;
        GeneratedTable table = GeneratedTable.Load(assetRoot + "effects/shovel_debris.tsv",
            new("native Shovel debris", GeneratedTableKeySemantics.Unique,
                ["direction", "tile-base", "palette", "speed-raw", "initial-speed-z", "gravity", "animation", "source"],
                ["direction"], headerRequired: true));
        if (table.Rows.Count != 4) throw new InvalidOperationException($"{table.Path}: expected four native Shovel directions.");
        GeneratedTableRow row = table.Rows[index];
        if (row.UnsignedDecimal(0) != index || row.UnsignedDecimal(1) != 0x42 || row.UnsignedDecimal(2) != 3 ||
            row.UnsignedDecimal(3) != 0x14 || row.Decimal(4) != -0x240 || row.UnsignedDecimal(5) != 0x60)
            throw row.Invalid(0, "native Shovel debris direction/graphics/motion");
        var frames = OracleGraphicsCache.GetAnimationDefinition(row.RequiredString(6)).Frames;
        if (frames.Length != 2 || frames[0].Duration != 14 || frames[0].Parameter != 0 || frames[1].Parameter != 0xff ||
            frames[0].EncodedOam != frames[1].EncodedOam)
            throw row.Invalid(6, "one 14-update native debris frame followed by its terminal marker");
        int palette = row.UnsignedDecimal(2);
        Image source = OracleGraphicsCache.LoadImage(assetRoot + "gfx/spr_common_sprites.png");
        var texture = OracleOamCompositor.BuildOamTexture(source, frames[0].EncodedOam,
            tileBase: row.UnsignedDecimal(1), basePalette: palette);
        return new(index, frames[0].Duration, row.UnsignedDecimal(3), row.Decimal(4), row.UnsignedDecimal(5), palette, texture);
    }

    internal override void UpdateFrame()
    {
        if (Finished)
            return;
        // breakTileDebris.s state0 loads graphics/speed and returns. State1
        // observes the animation terminator before movement on a later update.
        if (!_initialized)
        {
            _initialized = true;
            Visible = true;
            return;
        }
        _elapsedFrames++;
        if (_elapsedFrames > _definition.Lifetime)
        {
            Finished = true;
            Visible = false;
            return;
        }

        OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, _definition.Gravity);
        Position = NativeObjectMovement.ApplySpeed(
            _movementMemory, ref _precisePosition, _definition.Speed, _definition.Direction * 8);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!Finished)
        {
            DrawTexture(
                CurrentTexture,
                new Vector2(-16, -16 + (_zFixed >> 8)) +
                    TransitionDrawOffset);
        }
    }

}
