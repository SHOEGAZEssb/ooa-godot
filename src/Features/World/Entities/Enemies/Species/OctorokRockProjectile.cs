
namespace Oracles;

/// <summary>Accepts sword deflection before bounce and clears altitude when bouncing.</summary>
public partial class OctorokRockProjectile
    : TransitionOffsetNode2D, IHostileProjectile, ILinkContactEntity
{
    private Texture2D _normalTexture = null!;
    internal int NativeRenderOamFlags => OctorokDatabase.For(AssetRoot).Projectile.Palette; // partData $18, bank zero.
    internal int NativeRenderVisibleFlags => 0x80 | ObjectDrawPriority.ToVisibleBucket(ZIndex);
    private Texture2D _bounceTexture = null!;
    private HostileProjectileLifecycle _lifecycle = null!;

    /// <inheritdoc/>
    public bool Finished => _lifecycle.Finished;
    bool IHostileProjectile.InitializationPending => State == HostileProjectileState.Initializing;
    internal HostileProjectileState State => _lifecycle.State;
    internal int Angle => _lifecycle.Angle;
    internal int Counter => _lifecycle.Counter;
    internal int ZFixed => _lifecycle.ZFixed;
    internal int NativeSpeedRaw => _lifecycle.NativeSpeedRaw;
    internal int NativeSpeedZ => _lifecycle.NativeSpeedZ;
    internal int? NativeActiveDamage => _lifecycle.NativeActiveDamage;
    internal int? NativeActiveReactionMask => _lifecycle.NativeActiveReactionMask;
    internal (int Y, int X)? NativeActiveCollisionRadii => _lifecycle.NativeActiveCollisionRadii;
    internal int NativeCollisionTypeByte => _lifecycle.NativeCollisionTypeByte(PartId.OctorokProjectile);
    internal int ElapsedFrames => _lifecycle.ElapsedFrames;
    /// <inheritdoc/>
    public Rect2 CollisionBounds => _lifecycle.CollisionBounds;

    internal void Initialize(
        OracleRoomData room,
        OracleRuntimeState movementMemory,
        Vector2 position,
        int angle)
    {
        AssetRoot = room.AssetRoot;
        var record = OctorokDatabase.For(AssetRoot).Projectile;
        Position = position;
        _lifecycle = new HostileProjectileLifecycle(
            this,
            room,
            movementMemory,
            new HostileProjectileProfile(
                "object_code/common/parts/octorokProjectile.s:partCode18",
                record.DamageQuarters,
                record.SpeedRaw,
                RingDamageSource.OctorokProjectile,
                new Vector2(
                    record.CollisionRadiusX,
                    record.CollisionRadiusY),
                HostileProjectileTileProbe.CurrentWithPendingBounce,
                HostileProjectileSwordWindow.BeforeBounce,
                ResetZOnBounce: true),
            angle);
        Image source = OracleGraphicsCache.LoadImage(
            AssetRoot + $"gfx/{record.SpriteName}.png");
        _normalTexture = BuildFirstFrame(
            source, record.NormalAnimation, record.TileBase, record.Palette);
        _bounceTexture = BuildFirstFrame(
            source, record.BounceAnimation, record.TileBase, record.Palette);
        Visible = false;
        QueueRedraw();
    }

    internal void UpdateFrame(Player player)
    {
        _lifecycle.UpdateFrame(player);
        Visible = !Finished && State != HostileProjectileState.Initializing;
    }

    internal bool NativeHitPending => _lifecycle.NativeHitPending;

    internal bool DeflectWithSword() => _lifecycle.DeflectWithSword();

    void IHostileProjectile.UpdateFrame(Player player) =>
        UpdateFrame(player);
    bool IHostileProjectile.DeflectWithSword() =>
        DeflectWithSword();
    void ILinkContactEntity.HandleLinkContact(Player player) => _lifecycle.HandleLinkContact(player);

    public override void _Draw()
    {
        if (Finished)
            return;
        Texture2D texture =
            State == HostileProjectileState.Bouncing
                ? _bounceTexture
                : _normalTexture;
        DrawTexture(texture,
            new Vector2(-16, -16 + (ZFixed >> 8)) +
            SourceOamDrawOffset);
    }

    private static Texture2D BuildFirstFrame(
        Image source,
        string animation,
        int tileBase,
        int palette)
    {
        AnimationFrameDefinition[] frames =
            OracleGraphicsCache.GetAnimationDefinition(animation).Frames;
        if (frames.Length == 0)
            throw new InvalidOperationException("Malformed Octorok projectile animation.");
        return OracleOamCompositor.BuildOamTexture(
            source, frames[0].EncodedOam, tileBase, palette);
    }
}
