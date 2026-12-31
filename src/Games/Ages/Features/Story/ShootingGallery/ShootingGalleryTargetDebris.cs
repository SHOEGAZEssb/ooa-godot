
namespace Oracles;

/// <summary>
/// INTERAC_FALLING_ROCK $92:$04/$05 emitted four-at-a-time when PART_BALL
/// replaces a target. The subid selects blue/fairy or red/imp palette.
/// </summary>
internal sealed partial class ShootingGalleryTargetDebris
    : TransitionOffsetNode2D
{
    private Texture2D _texture = null!;
    private Vector2 _precisePosition;
    private int _angle;
    private int _speed;
    private int _counter;
    private bool _initialized;
    private int _initialAngle,_initialSpeed,_lifetime;
    private OracleRuntimeState? _runtime;

    internal bool Finished { get; private set; }
    internal int Counter => _counter;
    internal int SubId { get; private set; }
    internal int State => _initialized ? 1 : 0;
    internal int Angle => _angle;
    internal int Speed => _speed;
    internal Vector2 PrecisePosition => _precisePosition;
    internal int Palette { get; private set; }

    internal void Initialize(
        ShootingGalleryDebrisRecord record,
        ShootingGalleryTargetDebrisSpawn spawn,
        OracleRuntimeState? runtime = null)
    {
        AssetRoot = AgesGameContent.AssetRoot;
        if (spawn.AngleIndex is < 0 or >= 4 ||
            spawn.TargetType is < 0 or >= 4)
        {
            throw new ArgumentOutOfRangeException(nameof(spawn));
        }

        AnimationFrameDefinition[] frames =
            OracleGraphicsCache.GetAnimationDefinition(record.Animation).Frames;
        if (frames.Length != 1)
        {
            throw new InvalidOperationException(
                "INTERAC_FALLING_ROCK $92:$04/$05 requires one imported frame.");
        }
        Palette = spawn.TargetType < 2
            ? record.BluePalette
            : record.RedPalette;
        SubId = spawn.TargetType < 2 ? 4 : 5;
        Image source = OracleGraphicsCache.LoadImage(
            AgesGameContent.AssetRoot + $"gfx/{record.Sprite}.png");
        _texture = OracleOamCompositor.BuildOamTexture(
            source,
            frames[0].EncodedOam,
            record.TileBase,
            Palette);
        _runtime = runtime;
        _precisePosition = spawn.Position;
        Position = OracleObjectMath.ToPixelPosition(_precisePosition);
        // PART_BALL initially writes the index, not its diagonal angle.
        _angle = spawn.AngleIndex;
        _initialAngle = record.Angle(spawn.AngleIndex);
        _initialSpeed = record.Speed;
        _lifetime = record.Lifetime;
        _speed = _counter = 0;
        Visible=false;
        QueueRedraw();
    }

    internal void UpdateFrame()
    {
        if (Finished)
            return;
        if (!_initialized)
        {
            // state 0 initializes graphics/counter/angle and returns.
            _initialized = true;
            _angle = _initialAngle;
            _speed = _initialSpeed;
            _counter = _lifetime;
            ZIndex = ObjectDrawPriority.FromVisible(0xc1);
            Visible=true;
            QueueRedraw();
            return;
        }

        _counter--;
        if (_counter == 0)
        {
            Finished = true;
            Visible = false;
            QueueRedraw();
            return;
        }

        Position = NativeObjectMovement.ApplySpeed(_runtime,
            ref _precisePosition, _speed, _angle);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!Finished)
        {
            DrawTexture(
                _texture,
                new Vector2(-16, -16) + TransitionDrawOffset);
        }
    }
}

internal sealed class ShootingGalleryTargetDebrisRoomEntity(
    ShootingGalleryTargetDebris debris)
    : RoomEntityAdapter<ShootingGalleryTargetDebris>(
        debris, debris.SetTransitionDrawOffset, NativeObjectPool.Interaction),
        IFixedRoomEntity, IRoomEntityLifetime,
        IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    public bool Finished => Entity.Finished;

    public void UpdateFrame(
        RoomEntityFrame frame,
        ICollection<RoomEntitySpawn> spawns)
    {
        _ = frame;
        _ = spawns;
        Entity.UpdateFrame();
    }
}

internal sealed record ShootingGalleryTargetDebrisSpawn(
    Vector2 Position,
    int TargetType,
    int AngleIndex)
    : RoomEntitySpawn(UpdateThisFrame: true);
