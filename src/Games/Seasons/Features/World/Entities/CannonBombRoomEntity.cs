namespace Oracles;

internal sealed record CannonBombSpawn(Vector2 Position, bool Left) : RoomEntitySpawn;

// seasons/parts/kingMoblinBomb.s: subid $01 bounces before starting its fuse.
// the fourth flash switches to subid $00 state $05 without a boss reference.
internal sealed partial class CannonBombRoomEntity : TransitionOffsetNode2D, IRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, ITerrainShadowSource
{
    internal enum Phase { Initial, Flying, Fuse, Blast = 5 }
    private const int InitialSpeedZ = -0x1e0, Gravity = 0x20, FlashLimit = 4;
    private const int LeftAngle = 0x12, RightAngle = 0x04, AngleMask = 0x06;
    private readonly RoomEntityManager _world;
    private readonly MoblinCannonData _data;
    private int _zFixed, _speedZ;
    private bool _hitLink;

    internal int Angle { get; }
    internal int ZFixed => _zFixed;
    internal int Flashes { get; private set; }
    internal Phase State { get; private set; }
    internal EnemyAnimationPlayer Animation { get; private set; }
    public Node2D Node => this;
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => State == Phase.Initial;
    public bool UpdatesDuringRoomEntityFreeze => State == Phase.Initial;
    int? ITerrainShadowSource.TerrainShadowZHigh => State == Phase.Blast ? null : _zFixed >> 8;
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);

    internal CannonBombRoomEntity(CannonBombSpawn spawn, MoblinCannonData data, RoomEntityManager world)
    {
        _world = world;
        _data = data;
        // the factory is reached only after getFreePartSlot succeeds.
        Angle = (spawn.Left ? LeftAngle : RightAngle) + (world.Random.Next().Value & AngleMask);
        Position = spawn.Position;
        AssetRoot = data.AssetRoot;
        Animation = data.Bomb(this);
        ZIndex = ObjectDrawPriority.BehindLinkZIndex;
        Visible = false;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        switch (State)
        {
            case Phase.Initial:
                State = Phase.Flying;
                _speedZ = InitialSpeedZ;
                Visible = true;
                break;
            case Phase.Flying:
                if (OracleObjectMath.UpdateSpeedZ(ref _zFixed, ref _speedZ, Gravity))
                {
                    _world.OnSoundRequested(SoundId.SndBombLand);
                    if (OracleObjectMath.NegateAndHalveSpeedZ(ref _speedZ))
                    {
                        State = Phase.Fuse;
                        break;
                    }
                }
                Position = NativeObjectMovement.ApplySpeed(_world.RuntimeState,
                    OracleObjectPosition.FromPixels(Position), ObjectSpeed.Speed100, Angle).PrecisePosition;
                QueueRedraw();
                break;
            case Phase.Fuse:
                if ((Animation.CurrentParameter & 1) != 0)
                {
                    Animation.ConsumeParameter();
                    if (++Flashes == FlashLimit)
                    {
                        State = Phase.Blast;
                        Animation = _data.Blast(this);
                        _world.OnSoundRequested(SoundId.SndExplosion);
                        break;
                    }
                }
                Animation.Advance();
                break;
            case Phase.Blast:
                int radius = Animation.CurrentParameter;
                if (radius == byte.MaxValue)
                {
                    Finished = true;
                    Visible = false;
                    break;
                }
                if (!_hitLink && radius != 0)
                    _hitLink = frame.Player.TryApplyCannonBlast(Position, radius, _data.DamageQuarters);
                Animation.Advance();
                break;
        }
    }

    public override void _Draw()
    {
        if (Visible) DrawTexture(Animation.CurrentTexture,
            Animation.CurrentOffset + Vector2.Down * (_zFixed >> 8) + SourceOamDrawOffset);
    }
}
