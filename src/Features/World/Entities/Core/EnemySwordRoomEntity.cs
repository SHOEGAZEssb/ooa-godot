
namespace Oracles;

/// <summary>Invisible PART_ENEMY_SWORD $1d. Its position and collision lifetime
/// belong to the part pass, after its parent's enemy pass.</summary>
internal sealed class EnemySwordRoomEntity : IRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    ISwordHittableRoomEntity, IPostObjectMeleeCollisionRoomEntity, ILinkSwordStateAwareRoomEntity, ISwordAttackerKnockbackRoomEntity,
    IPostObjectLinkContactRoomEntity, IItemCollisionHittableRoomEntity, IScreenTransitionPreloadRoomEntity,
    INativePartHealthRoomEntity
{
    public NativeObjectPool NativePool => NativeObjectPool.Part;
    public bool MeleeReportsContact => true;
    public SwordContactFlags MeleeContactFlags => SwordContactFlags.EnemySword;
    private readonly SwordEnemyCharacter _parent;
    private readonly Action<int> _soundRequested;
    private readonly Func<bool> _parentCollisionAllowed;
    private readonly Node2D _node = new() { Name = "EnemySword_1d", Visible = false };
    private bool _initialized;
    private bool _enabled;
    private int _invincibility;
    private int _knockback;
    private int _knockbackAngle;
    private bool _healthCleared;
    private int _pendingRecoil;
    private Vector2? _pendingBumpSource;
    private int _swordCollision=ItemCollisionType.L1Sword;
    // collisionEffects.s: ENEMYDMG_10 and LINKDMG_10
    private const int BumpInvincibility = -16, BumpFrames = 8, AttackerBumpFrames = 11;
    private Rect2 _bounds;

    internal EnemySwordRoomEntity(SwordEnemyCharacter parent, Action<int> soundRequested, Func<bool> parentCollisionAllowed)
    { _parent = parent; _soundRequested = soundRequested; _parentCollisionAllowed = parentCollisionAllowed; }

    public Node2D Node => _node;
    public bool Finished { get; private set; }
    private bool ParentGone => !GodotObject.IsInstanceValid(_parent) || _parent.IsDead;
    internal bool CollisionEnabled => _enabled && !ParentGone;
    internal int InvincibilityCounter => _invincibility;
    internal int KnockbackCounter => _knockback;
    internal int KnockbackAngle => _knockbackAngle;
    internal Rect2 CollisionBounds => _bounds;
    public void ClearHealthAndCollision() { _healthCleared = true; _enabled = false; }
    public void SetTransitionDrawOffset(Vector2 offset) { }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => UpdatePart();

    private void UpdatePart()
    {
        // enemyDie allocates PART_ENEMY_DESTROYED while the blade still owns
        // its slot. Only partCode1d checks the missing parent and deletes it.
        if (ParentGone)
        {
            Finished = true;
            return;
        }
        if (!_initialized) _healthCleared = false; // common state-zero property reload.
        else if (_invincibility != 0) _invincibility += _invincibility > 0 ? -1 : 1;
        if (_pendingBumpSource is not null || _healthCleared)
        {
            // partCode1d copies the raw bytes, after common invincibility
            // advances. A zero-health part repeats this on every dispatch.
            _parent.ApplyBladeBump(_invincibility, _knockbackAngle, _knockback);
            _pendingBumpSource = null;
        }
        // state 0 goes directly to position setup; subsequent updates check
        // relatedObj1.var30, health, stun and var3f before enabling collision.
        // The part reads parent health and var30; the body's collision-enable
        // bit is not a gate (the Switch Hook clears it while holding the body).
        _enabled = !_initialized || _parent.SwordBlocking && _parent.Health != 0 && _parentCollisionAllowed();
        _initialized = true;
        _node.Position = _parent.EnemySwordPosition;
        _bounds = _parent.EnemySwordCollisionBounds;
        // the part never decrements its knockback byte. Only the parent
        // advances the copy in its own ENEMY pass.
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    { if (!_initialized) UpdatePart(); return ScreenTransitionPresentation.Hidden; }

    public void SetLinkSwordState(SwordActionState state, int swordLevel,int? itemCollisionType=null)
    { _swordCollision = itemCollisionType??SwordCollision.Type(state,swordLevel); }

    public bool ApplySwordHit(Rect2 hitbox, Vector2 sourcePosition, int damage,
        EnemyKnockbackStrength strength, ICollection<RoomEntitySpawn> spawns)
    {
        if (!CollisionEnabled || _invincibility != 0 || !_bounds.Intersects(hitbox)) return false;
        int collision = _swordCollision;
        if (!ObjectCollisionDatabase.For(_parent.AssetRoot).PartEnabled(PartId.EnemySword, collision)) return false;
        int effect = EnemyWeaponTables.For(_parent.AssetRoot).EnemySwordCollisionEffects[collision].Value;
        if (effect == CollisionEffect.None) return false;
        if (effect == CollisionEffect.ShieldBumpWithClink)
        {
            _invincibility = BumpInvincibility;
            _knockback = BumpFrames;
            _pendingRecoil = AttackerBumpFrames;
            _soundRequested(SoundId.SndBombLand);
        }
        else if (effect == CollisionEffect.BumpWithClinkHighKnockback)
        {
            _invincibility = -26;
            _knockback = 15;
        }
        else if (effect is CollisionEffect.Effect32 or CollisionEffect.Effect33)
        {
            _pendingRecoil = effect == CollisionEffect.Effect32 ? 6 : 8;
            _invincibility = -(_pendingRecoil + 3);
            _knockback = _pendingRecoil + 1;
        }
        else throw new InvalidOperationException($"PART_ENEMY_SWORD $1d: unsupported sword effect ${effect:x2}.");
        PublishBump(sourcePosition);
        Vector2 midpoint = OracleObjectMath.ToPixelPosition(
            (_node.Position + OracleObjectMath.ToPixelPosition(hitbox.GetCenter())) / 2);
        spawns.Add(new EnemyClinkSpawn(midpoint, InitializeOnUpdate: effect == CollisionEffect.ShieldBumpWithClink));
        return true;
    }

    public bool ApplyItemCollision(RoomEntityItemCollision collision, Rect2 hitbox,
        Vector2 sourcePosition, int damage, ICollection<RoomEntitySpawn> spawns) => false;

    public bool TryGetSwordAttackerKnockback(EnemyKnockbackStrength strength, out SwordAttackerKnockback response)
    {
        response = new SwordAttackerKnockback(_node.Position, _pendingRecoil);
        bool pending = _pendingRecoil != 0;
        _pendingRecoil = 0;
        return pending;
    }

    public void HandleLinkContact(Player player)
    {
        if (!CollisionEnabled || _invincibility != 0 || !player.EnemyContactHeightOverlaps(0)) return;
        if (player.IsUsingShield && player.ShieldCollisionBounds.Intersects(_bounds))
        {
            if (!player.CanAcceptShieldCollision) return;
            bool level1 = player.Inventory.ShieldLevel == 1;
            _invincibility = level1 ? -21 : BumpInvincibility;
            _knockback = level1 ? 11 : BumpFrames;
            PublishBump(player.ShieldCollisionBounds.GetCenter());
            player.ApplyShieldCollisionRecoil(_node.Position, level1 ? 15 : 8, level1 ? 19 : AttackerBumpFrames);
            _soundRequested(SoundId.SndClink);
            return;
        }
        if (player.OverlapsEnemyCollision(_bounds))
            player.ApplyEnemyContactDamage(_node.Position, 2);
    }

    private void PublishBump(Vector2 sourcePosition)
    {
        _pendingBumpSource = sourcePosition;
        _knockbackAngle = OracleObjectMovement.Shared.RelativeAngle(
            OracleObjectMath.ToPixelPosition(_node.Position),
            OracleObjectMath.ToPixelPosition(sourcePosition)) ^ ObjectAngle.HalfTurn;
    }
}

internal sealed record EnemySwordSpawn(SwordEnemyCharacter Parent, Action<int> SoundRequested,
    Func<bool> ParentCollisionAllowed) : RoomEntitySpawn;
