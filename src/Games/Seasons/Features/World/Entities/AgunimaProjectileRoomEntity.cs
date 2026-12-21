namespace Oracles;

internal sealed record AgunimaProjectileSpawn(AgunimaCharacter Parent, int Generation, Vector2 Position) : PartSlotSpawn;

internal sealed partial class AgunimaProjectileRoomEntity : DungeonInteractionVisualEntity, IRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IPostObjectLinkContactRoomEntity, INativePartHealthRoomEntity
{
    private const int ChargeFrames = 32, ExpandFrame = 24, ReleaseFrame = 1, ChargeOffsetY = -26;
    private readonly AgunimaProjectileSpawn _shot;
    private readonly AnimatedPartDatabase _data;
    private readonly RoomEntityManager _world;
    private readonly OracleRoomData _room;
    private int _charge = -1, _angle;
    public Node2D Node => this;
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public bool Finished { get; private set; }
    public void ClearHealthAndCollision() => Finished = true;
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);

    internal AgunimaProjectileRoomEntity(AgunimaProjectileSpawn shot, AnimatedPartDatabase data,
        RoomEntityManager world, OracleRoomData room)
    {
        _shot = shot;
        _data = data;
        _world = world;
        _room = room;
        InitializeVisual(new(world.AssetRoot, "agunima-projectile", [data.Sprite], data.TileBase, data.Palette,
            true, data.Animations), shot.Position + Vector2.Down * ChargeOffsetY, 0);
        Visible = false;
        ZIndex = ObjectDrawPriority.FromVisible(0x80);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (_shot.Parent.Cancelled(_shot.Generation)) { Finished = true; return; }
        if (_charge < 0)
        {
            _charge = ChargeFrames;
            Visible = true;
            _world.OnSoundRequested(SoundId.SndBlueStalfosCharge);
        }
        else if (_charge > 0)
        {
            if (--_charge == ExpandFrame) SetAnimation(1);
            else if (_charge == ReleaseFrame)
            {
                _angle = OracleObjectMovement.Shared.RelativeAngle(Position, frame.EnemyTarget ?? frame.Player.Position);
                _world.OnSoundRequested(SoundId.SndVeranProjectile);
                SetAnimation(2);
            }
            else AdvanceAnimation();
        }
        else if (NativePartBoundary.IsScreenBoundaryAtPoint(_room, Position)) Finished = true;
        else Position = NativeObjectMovement.ApplySpeed(_world.RuntimeState, OracleObjectPosition.FromPixels(Position),
            ObjectSpeed.Speed180, _angle).PrecisePosition;
    }

    public void HandleLinkContact(Player player)
    {
        if (_charge is < 0 or > ReleaseFrame || Finished) return;
        var radii = new Vector2(_data.RadiusX, _data.RadiusY);
        var bounds = new Rect2(Position.Floor() - radii, radii * 2);
        if (player.CanAcceptShieldCollision && player.TryBlockWithShield(bounds, minimumLevel: 2)) Finished = true;
        else if (player.NativeObjectVulnerable && player.OverlapsEnemyCollision(bounds, 0))
            Finished = player.ApplyEnemyContactDamage(Position, _data.Damage, RingDamageSource.Generic);
    }

    public override void _Draw()
    {
        if (Visible && !Finished) DrawTexture(CurrentTexture, CurrentDrawOffset + TransitionDrawOffset);
    }
}
