
namespace Oracles;

/// <summary>
/// INTERAC_FALLING_ROCK $92:$06, including its state-0 return and exact 8.8 Z
/// integration. OAM flag bit 3 addresses fixed VRAM bank 1, so tile base $02
/// comes from spr_common_sprites rather than the worker's dynamic sprite slot.
/// </summary>
internal partial class PickaxeDirtChip : FixedEffectNode2D
{
    private Texture2D _texture = null!;
    private Vector2 _precisePosition;
    private int _speed;
    private int _gravity;
    private bool _stateInitialized;
    private int _parentBucket, _animationCounter;
    private OracleRuntimeState _movementMemory = null!;


    internal override bool Finished { get; private protected set; }
    internal int Palette { get; private set; }
    // fallingRock_subid06 selects fixed bank 1 and the actual debris palette.
    internal int NativeRenderOamFlags => 0x08 | Palette;
    internal int Angle { get; private set; }
    internal int ZFixed { get; private set; }
    internal int SpeedZ { get; private set; }
    internal Vector2 PrecisePosition => _precisePosition;
    internal bool StateInitialized => _stateInitialized;
    internal int NativeAngle => StateInitialized ? Angle : Angle == 0x18 ? 1 : 0;
    internal int NativeSpeed => StateInitialized ? _speed : 0;
    internal int NativeCounter2 => _parentBucket;
    internal int NativeVisibleFlags => StateInitialized ? 0x80 | Math.Max(0, _parentBucket - 1) : 0;
    internal int NativeAnimationCounter => StateInitialized ? _animationCounter : 0;

    internal void Initialize(
        OracleRuntimeState memory,
        PickaxeRecord record,
        PickaxeDirtChipSpawn spawn)
    {
        _movementMemory = memory;
        AssetRoot = AgesGameContent.AssetRoot;
        AnimationFrameDefinition[] frames =
            OracleGraphicsCache.GetAnimationDefinition(
                record.DebrisAnimation).Frames;
        if (frames.Length == 0)
            throw new InvalidOperationException(
                "INTERAC_FALLING_ROCK $92:$06 has no imported animation frame.");
        Image source = OracleGraphicsCache.LoadImage(
            AgesGameContent.AssetRoot + $"gfx/{record.DebrisSpriteName}.png");
        _texture = OracleOamCompositor.BuildOamTexture(
            source,
            frames[0].EncodedOam,
            record.DebrisTileBase,
            record.DebrisPalette);
        Palette = record.DebrisPalette;
        _parentBucket = spawn.ParentVisibleBucket;
        _animationCounter = frames[0].Duration;
        Angle = spawn.Angle;
        Visible = false;
        // fallingRock_subid06 decrements the copied native bucket before
        // mapping it to presentation Z; mapped Godot Z values are not linear.
        ZIndex = ObjectDrawPriority.FromVisible(Math.Max(0, spawn.ParentVisibleBucket - 1));
        _speed = record.Speed;
        _gravity = record.Gravity;
        SpeedZ = record.InitialSpeedZ;
        ZFixed = 0;
        _precisePosition = spawn.Position;
        Position = OracleObjectMath.ToPixelPosition(_precisePosition);
        QueueRedraw();
    }

    internal override void UpdateFrame()
    {
        if (Finished)
            return;
        if (!_stateInitialized)
        {
            // fallingRock_subid06 state 0 installs angle/speed/Z and returns.
            _stateInitialized = true;
            Visible = true;
            QueueRedraw();
            return;
        }

        int z = ZFixed;
        int speedZ = SpeedZ;
        if (OracleObjectMath.UpdateSpeedZ(ref z, ref speedZ, _gravity))
        {
            ZFixed = z;
            SpeedZ = speedZ;
            Finished = true;
            Visible = false;
            return;
        }

        ZFixed = z;
        SpeedZ = speedZ;
        Position = NativeObjectMovement.ApplySpeed(
            _movementMemory, ref _precisePosition, _speed, Angle);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Visible && !Finished)
        {
            DrawTexture(
                _texture,
                new Vector2(-16, -16 + (ZFixed >> 8)) +
                    TransitionDrawOffset);
        }
    }
}
