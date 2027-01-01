
namespace Oracles;

/// <summary>
/// ITEM_BRACELET ($16) uses Link's weight-0 carry offsets until release reparents the tile to world space
/// for 8.8 motion.
/// </summary>
internal partial class BraceletLiftedObject : Node2D
{
    private Texture2D _texture = null!;
    private int _zFixed;
    private int _speedZ;
    private ItemTilePassage? _tilePassage;
    private Func<bool> _shadowDrawn = static () => false;
    internal bool TerrainShadowDrawn => _shadowDrawn();
    // BuildMimickedMetatileTexture reproduces the source OBJ7 tile palette.
    internal int NativeRenderOamFlags => 0x0f;

    internal void BindTerrainShadow(OracleRoomData room, Func<int> counter,
        Func<Vector2, Vector2> worldToScreen)
    {
        // ITEM_BRACELET occupies the reserved $dc page. The held sprite's
        // local Y is its native Z; released sprites also already include Z.
        _shadowDrawn = () => TerrainShadow.ShouldDraw(
            Thrown || NativeDropPending ? _zFixed >> 8 : (int)Position.Y, Visible, room.TilesetFlags,
            -(int)worldToScreen(Vector2.Zero).Y, counter(), 0xdc);
        var shadow = new ObjectTerrainShadow();
        shadow.Initialize(room.AssetRoot, () => TerrainShadowDrawn,
            () => new Vector2(0, -(Thrown || NativeDropPending ? _zFixed >> 8 : (int)Position.Y)));
        AddChild(shadow);
    }
    private OracleRuntimeState? _movementMemory;
    internal void BindMovementMemory(OracleRuntimeState memory) => _movementMemory = memory;

    internal int GroundX { get; private set; }
    internal int GroundY { get; private set; }
    internal int ZFixed => _zFixed;
    internal int SpeedZ => _speedZ;
    internal int SpeedRaw { get; private set; }
    internal Texture2D Texture => _texture;
    internal int Angle { get; private set; } = 0xff;
    internal Vector2I ThrowDirection => Angle == 0xff ? Vector2I.Zero :
        (Vector2I)OracleObjectMath.StrictCardinalVector(Angle & ObjectAngle.CardinalMask);
    internal void WriteNativeAngle(int angle)
    {
        if (angle is not (>= 0 and < 32) && angle != 0xff) throw new ArgumentOutOfRangeException(nameof(angle));
        Angle = angle;
    }
    internal bool Thrown { get; private set; }
    internal bool NativeDropPending { get; private set; }
    private bool _heldPositionPublished;

    // updateGrabbedObjectPosition runs at the object tail. Keep that
    // physical position independently of the presentation's parent transform.
    internal void PublishHeldPosition(Vector2 linkPosition)
    {
        if (Thrown || NativeDropPending) return;
        Vector2 ground = OracleObjectMath.ToPixelPosition(linkPosition) + new Vector2(Position.X, 0);
        GroundX = unchecked((ushort)((int)ground.X << 8));
        GroundY = unchecked((ushort)((int)ground.Y << 8));
        _zFixed = (int)Position.Y << 8;
        _heldPositionPublished = true;
    }

    internal void QueueNativeDrop(Node worldRoot, Vector2 linkPosition)
    {
        if (!_heldPositionPublished) PublishHeldPosition(linkPosition);
        Reparent(worldRoot, keepGlobalTransform: true);
        NativeDropPending = true;
        Angle = 0xff; // dropLinkHeldItem writes angle and substate, not position.
        SyncPosition();
    }

    internal void BeginPendingNativeDrop(Vector2I facing)
    {
        if (!NativeDropPending) return;
        // itemBeginThrow moves the previously held high coordinates by one
        // pixel and clears the angle-$ff motion before the normal vertical visit.
        GroundX = unchecked((ushort)(GroundX + (facing.X << 8)));
        GroundY = unchecked((ushort)(GroundY + (facing.Y << 8)));
        NativeDropPending = false;
        Thrown = true;
        SpeedRaw = _speedZ = 0;
        SyncPosition();
    }

    internal void Initialize(Texture2D texture)
    {
        _texture = texture;
        ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex; // bracelet.s: objectSetVisiblec0.
        QueueRedraw();
    }

    internal void SetHeldOffset(Vector2I offset)
    {
        Position = offset;
        QueueRedraw();
    }

    internal void Release(
        Node worldRoot,
        Vector2 groundPosition,
        int zFixed,
        int speedZ,
        Vector2I direction,
        int speedRaw)
    {
        Reparent(worldRoot, keepGlobalTransform: true);
        GroundX = Mathf.RoundToInt(groundPosition.X * 256.0f);
        GroundY = Mathf.RoundToInt(groundPosition.Y * 256.0f);
        _zFixed = zFixed;
        _speedZ = speedZ;
        WriteNativeAngle(direction == Vector2I.Zero ? 0xff : OracleObjectMath.StrictCardinalDirectionIndex(direction) * 8);
        SpeedRaw = speedRaw;
        NativeDropPending = false;
        Thrown = true;
        SyncPosition();
    }

    internal void AdvanceLateral()
    {
        // itemUpdateThrowingLaterally returns for angle $ff (dropped item).
        if (ThrowDirection == Vector2I.Zero) return;
        var velocity = NativeObjectMovement.Velocity(_movementMemory, SpeedRaw,
            Angle);
        GroundX = unchecked((ushort)(GroundX + velocity.XFixed));
        GroundY = unchecked((ushort)(GroundY + velocity.YFixed));
        SyncPosition();
    }

    internal bool AdvanceVertical(int gravity)
    {
        bool landed = OracleObjectMath.UpdateSpeedZ(
            ref _zFixed, ref _speedZ, gravity);
        SyncPosition();
        return landed;
    }

    internal Vector2 GroundPosition =>
        new(GroundX / 256.0f, GroundY / 256.0f);

    internal bool Bounce(BombRecord throwing)
    {
        int rebound = (-_speedZ) >> 1;
        if (rebound > -0x80) return true;
        _speedZ = rebound;
        SpeedRaw = throwing.ReducedBounceSpeed(SpeedRaw);
        return false;
    }

    internal void StopLateral()
    {
        Angle = 0xff;
    }

    internal bool CanPassSolidTile(OracleRoomData room, Vector2 point) =>
        (_tilePassage ??= new ItemTilePassage(room.AssetRoot)).CanPass(room, point, Angle);

    internal Rect2 CollisionBounds(int radiusX, int radiusY)
    {
        // checkObjectCollisions reads Item.yh/xh for the planar test and
        // compares Item.zh separately. The sprite's Z draw offset is not part
        // of its room-space collision center.
        Vector2 center = OracleObjectMath.ToPixelPosition(GroundPosition);
        return new Rect2(
            center - new Vector2(radiusX, radiusY),
            new Vector2(radiusX * 2, radiusY * 2));
    }

    public override void _Draw()
    {
        DrawTexture(_texture, new Vector2(-8, -8));
    }

    private void SyncPosition()
    {
        Vector2 ground = OracleObjectMath.ToPixelPosition(GroundPosition);
        Position = ground + new Vector2(0, _zFixed >> 8);
        ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex;
        QueueRedraw();
    }
}
