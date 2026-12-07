namespace Oracles;

// PART $2e mutates wRoomLayout directly. Its animated object supplies the visible hole.
internal sealed partial class FacadeHoleRoomEntity : TransitionOffsetNode2D, IRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IUpdatesDuringRoomEntityFreeze, IUpdatesDuringDialogueRoomEntity
{
    private readonly OracleRoomData _room;
    private readonly RoomEntityManager _world;
    private readonly EnemyAnimationPlayer _pose;
    private byte _originalTile;
    private bool _initialized;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
    public Node2D Node => this;
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
    public NativeObjectPool NativePool => NativeObjectPool.Part;

    internal FacadeHoleRoomEntity(Vector2 target, OracleRoomData room, RoomEntityManager world, FacadeData data)
    {
        AssetRoot = room.AssetRoot;
        _room = room;
        _world = world;
        var roll = world.Random.Next();
        Position = new((((int)target.X + (roll.Low & 31) - 16) & 0xf0) + 8,
            (((int)target.Y + (roll.High & 31) - 16) & 0xf0) + 8);
        _pose = new(this, 1);
        _pose.Load(OracleGraphicsCache.LoadImage(AssetRoot + $"gfx/{data.Sprite}.png"),
            [data.HoleAnimation], data.TileBase, data.Palette);
        _pose.SetAnimation(0);
        ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex;
        Visible = false;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized)
        {
            _initialized = true;
            if (Position.X >= _room.Width || Position.Y >= _room.Height ||
                _room.GetMetatile(Position) == 0xf3 || _room.GetTerrainInfo(Position).Collision != 0)
            {
                Finished = true;
                return;
            }
            _world.OnSoundRequested(SoundId.SndPoof);
            Visible = true;
            return;
        }
        int parameter = _pose.ConsumeParameter();
        if (parameter == 0xff) { Finished = true; Visible = false; return; }
        if (parameter is 1 or 2)
        {
            if (parameter == 1) _originalTile = _room.GetMetatile(Position);
            _room.SetPositionTileAndCollision(Position, parameter == 1 ? (byte)0xf3 : _originalTile,
                _room.GetTerrainInfo(Position).Collision, _world.AnimationTick(), preserveRenderedTile: true);
        }
        _pose.Advance();
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Visible) DrawTexture(_pose.CurrentTexture, new Vector2(-16, -16) + TransitionDrawOffset);
    }
}

internal sealed record FacadeHoleSpawn(Vector2 Target) : PartSlotSpawn;
