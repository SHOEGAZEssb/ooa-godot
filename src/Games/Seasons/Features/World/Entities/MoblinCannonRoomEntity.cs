namespace Oracles;

// object_code/seasons/parts/kingMoblinsCannons.s
internal sealed partial class MoblinCannonRoomEntity : TransitionOffsetNode2D, IRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity,
    IUpdatesDuringRoomEntityFreeze, IBombCollisionRoomEntity, INativePartHealthRoomEntity
{
    internal const int PartId = 0x2d;
    private const int FaceLeft = 0x02, PuffParameter = 1, FireParameter = 2;
    private const int MuzzleOffsetX = 0x13, MuzzleOffsetY = -6, UpperLeftTileOffset = -0x11;
    private const int DestructionUpdates = 0x41, TileChangeRemaining = 0x35, ExplosionInterval = 16;
    private const byte RightRuins = 0xa2, LeftRuins = 0xa6;
    private readonly MoblinCannonData _data;
    private readonly RoomEntityManager _world;
    private readonly OracleSaveData _save;
    private readonly Action<byte, byte> _setTile;
    private readonly bool _left;
    private readonly byte _upperLeft;
    private bool _initialized, _hit;
    internal EnemyAnimationPlayer Animation { get; }
    internal int Remaining { get; private set; }
    public Node2D Node => this;
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => !_initialized;
    public bool UpdatesDuringRoomEntityFreeze => !_initialized;
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);

    internal MoblinCannonRoomEntity(RoomObjectRecord source, MoblinCannonData data, RoomEntityManager world,
        OracleSaveData save, Action<byte, byte> setTile)
    {
        if (source.SubId is < 0 or > 3)
            throw new NotSupportedException($"{source.Source}: unknown PART $2d:${source.SubId:x2} animation.");
        _data = data;
        _world = world;
        _save = save;
        _setTile = setTile;
        _left = (source.SubId & FaceLeft) != 0;
        // destruction writes the two tiles above the original placement, starting one column left.
        _upperLeft = (byte)(source.PackedPosition + UpperLeftTileOffset);
        AssetRoot = data.AssetRoot;
        Position = OracleRoomData.MetatileCenter(source.PackedPosition);
        Animation = data.Cannon(this, source.SubId);
        ZIndex = ObjectDrawPriority.BehindLinkZIndex;
        Visible = false;
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized)
        {
            _initialized = true;
            Position -= Vector2.One * (OracleRoomData.MetatileSize / 2);
            Finished = _save.HasGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed);
            Visible = !Finished;
        }
        return Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }

    public bool HasBombCollisionIdentity => Visible && !_hit;
    public bool ApplyBombCollision(IBombExplosionRoomEntity bomb, ICollection<RoomEntitySpawn> spawns)
    {
        // partActiveCollisions[$2d] admits only Seasons ITEMCOLLISION_BOMB $17.
        // effect $1c publishes var2a. The next eligible PART update clears health.
        if (!HasBombCollisionIdentity || !bomb.CollisionEnabled ||
            !RoomEntityManager.ObjectCollisionZOverlaps(0, bomb.CollisionZ, bomb.CollisionZRadius) ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(new(Position - _data.Radius, _data.Radius * 2), bomb.CollisionBounds))
            return false;
        _hit = true;
        return true;
    }

    public void ClearHealthAndCollision() => _hit = true;

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_initialized) { PrepareForScreenTransition(spawns); return; }
        if (_hit)
        {
            if (Remaining == 0)
            {
                Remaining = DestructionUpdates;
                Visible = false;
            }
            else DestroyStep();
            return;
        }

        Animation.Advance();
        if (Animation.CurrentParameter == 0) return;
        var muzzle = Position + new Vector2(_left ? -MuzzleOffsetX : MuzzleOffsetX, MuzzleOffsetY);
        switch (Animation.CurrentParameter)
        {
            case PuffParameter:
                Animation.ConsumeParameter();
                _world.OnSoundRequested(SoundId.SndStrongPound);
                _world.TryCreateInteraction(new PuzzlePuffSpawn(muzzle, SoundId.MusNone));
                break;
            case FireParameter:
                _world.TryCreatePart(new CannonBombSpawn(muzzle, _left));
                break;
            default:
                throw new NotSupportedException($"PART $2d: unknown animation parameter ${Animation.CurrentParameter:x2}.");
        }
    }

    private void DestroyStep()
    {
        if (--Remaining == 0) { Finished = true; return; }
        if (Remaining == TileChangeRemaining)
        {
            byte tile = _left ? LeftRuins : RightRuins;
            _setTile(_upperLeft, tile);
            _setTile((byte)(_upperLeft + 1), (byte)(tile + 1));
        }
        else if (Remaining % ExplosionInterval == 0)
        {
            var offset = _data.ExplosionOffset(Remaining / ExplosionInterval - 1);
            _world.TryCreateInteraction(new InteractionExplosionSpawn(Position + offset, 0, _data.Explosion, Var03: 0));
        }
    }

    public override void _Draw()
    {
        if (Visible) DrawTexture(Animation.CurrentTexture, Animation.CurrentOffset + SourceOamDrawOffset);
    }
}
