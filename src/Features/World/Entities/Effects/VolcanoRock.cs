
namespace Oracles;

internal sealed partial class VolcanoRock : TransitionOffsetNode2D
{
    private const int BounceLaunchSpeedZ = -0x280, Gravity = 0x16;
    private const int SlowArcStart = 0x0d, SlowArcEnd = 0x14;
    private readonly OracleRuntimeState? _memory;
    internal VolcanoRockKind Kind { get; }
    internal int Speed { get; private set; }
    internal int DamageQuarters { get; }
    private readonly VolcanoRockData _data;
    private readonly OracleRoomData _room;
    private readonly OracleRandom _random;
    private readonly Action<int> _sound;
    private readonly Func<Vector2, Vector2> _worldToScreen;
    private readonly EnemyAnimationPlayer _animation;
    private readonly EnemyAnimationPlayer _impact;
    private int _zFixed;
    private int _speedZ;
    private int _radiusY;
    private int _radiusX;
    private readonly TerrainShadowDefinition _shadow;
    private int _frameCounter;
    internal int PartSlot { get; private set; }
    private Vector2 CameraOrigin => -_worldToScreen(Vector2.Zero);
    internal bool ShadowDrawn => State == 3 && TerrainShadow.ShouldDraw(Z, Visible,
        _room.TilesetFlags, (int)CameraOrigin.Y, _frameCounter, PartSlot);
    internal int State { get; private set; }
    internal int Counter { get; private set; }
    internal int Z => _zFixed >> 8;
    internal int ZFixed => _zFixed;
    internal int SpeedZ => _speedZ;
    internal int Angle { get; private set; }
    internal bool Finished { get; private set; }
    internal Texture2D CurrentTexture => ActiveAnimation.CurrentTexture;
    internal int NativeRenderVisibleFlags => (Visible ? 0x80 : 0) |
        (Kind == VolcanoRockKind.Falling && State == 3 ? 0x40 : 0) |
        ObjectDrawPriority.ToVisibleBucket(ZIndex);
    internal int NativeRenderOamFlags => (PartGraphicsHeaders.For(AssetRoot).GetInitialOamFlags(0x11) & 0xf8) |
        ActiveAnimation.BasePalette;
    private EnemyAnimationPlayer ActiveAnimation => State == 5 ? _impact : _animation;
    internal Rect2 CollisionBounds => new(Position.Floor() - new Vector2(_radiusX, _radiusY), new(_radiusX * 2, _radiusY * 2));

    internal VolcanoRock(Vector2 position, VolcanoRockData data, OracleRoomData room,
        OracleRandom random, Action<int> sound, Func<Vector2, Vector2> worldToScreen,
        VolcanoRockKind kind = VolcanoRockKind.Falling, OracleRuntimeState? memory = null)
    {
        AssetRoot = room.AssetRoot;
        _shadow = TerrainShadow.Load(AssetRoot);
        Position = position; _data = data; _room = room; _random = random;
        _sound = sound; _worldToScreen = worldToScreen;
        Name = "VolcanoRock"; Visible = false; ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex;
        Kind = kind;
        _memory = memory;
        // the imported $11:$01 values include its state-zero doubling. $00 keeps the base part data.
        _radiusX = _radiusY = kind == VolcanoRockKind.Bouncing ? data.Radius / 2 : data.Radius;
        DamageQuarters = kind == VolcanoRockKind.Bouncing ? data.Damage / 2 : data.Damage;
        var image = OracleGraphicsCache.LoadImage(AssetRoot + $"gfx/{data.Sprite}.png");
        _animation = new(this, 4);
        _animation.Load(image, data.Animations, data.TileBase, data.Palette);
        _impact = new(this, 1);
        _impact.Load(image, [data.Animations[3]], 0x26, data.Palette);
    }

    internal void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        _frameCounter = frame.Counter;
        if (Kind == VolcanoRockKind.Bouncing)
        {
            UpdateBouncingRock();
            QueueRedraw();
            return;
        }
        switch (State)
        {
            case 0:
                State = 1; _speedZ = -0x400; Speed = ObjectSpeed.Speed20;
                Angle = _random.Next().Value & 0x1f;
                _animation.SetAnimation(1); Visible = true;
                break;
            case 1:
                // byte test occurs BEFORE integration. Launch only changes Z;
                // the random angle is consumed even though X/Y stay stationary.
                if (((((int)Position.Y + Z + 8) & 0xff)) < 0xf8)
                    OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, 0x10);
                else
                {
                    State = 2; Counter = 30; Visible = false;
                    int value = _random.Next().Value;
                    Vector2 camera = CameraOrigin;
                    int y = ((value & 0x70) + 8 + (int)camera.Y) & 0xff;
                    int x = (((value & 7) + 1) * 16 + 8 + (int)camera.X) & 0xff;
                    Position = new(x, y);
                    _zFixed = unchecked((short)((((-y) & 0xfe) << 8) | (_zFixed & 0xff)));
                    _animation.SetAnimation(2);
                }
                break;
            case 2:
                if (--Counter == 0) { Counter = 0x10; State = 3; Visible = true; ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex; }
                break;
            case 3:
                _animation.Advance();
                _zFixed = unchecked((short)(_zFixed + 0x200));
                if (Z != 0) break;
                HazardType hazard = _room.GetTerrainInfo(Position).Hazard;
                if (hazard is HazardType.Water or HazardType.Lava or HazardType.Hole)
                {
                    spawns.Add(hazard == HazardType.Hole
                        ? new FallingDownHoleSpawn(Position)
                        : new EnemySplashSpawn(Position, hazard));
                    Finish();
                    break;
                }
                State = 4; _speedZ = 0; ZIndex = ObjectDrawPriority.BehindLinkZIndex;
                break;
            case 4:
                _animation.Advance();
                if (OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, Gravity))
                {
                    State = 5; _impact.SetAnimation(0); _sound(SoundId.SndStrongPound);
                }
                else ApplySpeed();
                break;
            case 5:
                int parameter = _impact.CurrentParameter;
                if (parameter == 0xff) { Finish(); break; }
                if (!_data.ImpactRadii.TryGetValue(parameter, out var radii))
                    throw new InvalidOperationException($"volcanoRock.s: collision parameter ${parameter:x2} is unsupported.");
                (_radiusY, _radiusX) = radii;
                _impact.Advance();
                break;
            default: throw new InvalidOperationException($"PART_VOLCANO_ROCK $11:$01 state ${State:x2}.");
        }
        QueueRedraw();
    }

    private void UpdateBouncingRock()
    {
        if (State == 0)
        {
            State = 1;
            _speedZ = BounceLaunchSpeedZ;
            Visible = true;
            _animation.SetAnimation(0);
            SetBounceAngle((_random.Next().Value & 0x0f) + ObjectAngle.Right);
            return;
        }

        if (!OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, Gravity))
        {
            ApplySpeed();
            return;
        }
        // ground contact skips XY movement, including the final carry return.
        if (OracleObjectMath.NegateAndHalveSpeedZ(ref _speedZ)) { Finish(); return; }
        int turn = (_random.Next().Value & 3) - 1;
        if (turn != 0) SetBounceAngle((Angle + turn) & ObjectAngle.Mask);
    }

    private void SetBounceAngle(int angle)
    {
        Angle = angle;
        // volcanoRock_subid0_setSpeedFromAngle slows the downward arc.
        Speed = angle is >= SlowArcStart and < SlowArcEnd ? ObjectSpeed.Speed40 : ObjectSpeed.Speed80;
    }

    private void ApplySpeed() => Position = NativeObjectMovement.ApplySpeed(_memory,
        OracleObjectPosition.FromPixels(Position), Speed, Angle).PrecisePosition;

    internal void HandleLinkContact(Player player)
    {
        if (!Finished && State != 0 &&
            RoomEntityManager.ObjectCollisionZOverlaps(Z, player.TopDownAirZ, 7) &&
            player.OverlapsEnemyCollision(CollisionBounds, Z))
            player.ApplyEnemyContactDamage(Position.Floor(), DamageQuarters);
    }

    private void Finish() { Finished = true; Visible = false; }

    internal void SetPartSlot(int slot)
    {
        if ((uint)slot >= 16)
            throw new InvalidOperationException("PART_VOLCANO_ROCK $11: no free part slot in $d0..$df.");
        PartSlot = slot;
    }

    public override void _Draw()
    {
        if (!Finished)
        {
            // _drawObjectTerrainEffects uses world XY before the rock's Z.
            if (ShadowDrawn) DrawTexture(_shadow.Texture, _shadow.Offset + TransitionDrawOffset);
            DrawTexture(CurrentTexture, new Vector2(-16, -16 + Z) + TransitionDrawOffset);
        }
    }
}
