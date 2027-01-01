
namespace Oracles;

/// <summary>Species own their state machines. The base handles health, recoil, hazards and lifetime.</summary>
public abstract partial class EnemyCharacter : TransitionOffsetNode2D
{
    // bank0._updateEnemiesIfStateIsZero admits state/substate $00 during
    // palette fades. Read the species' live state; visibility is independent.
    // Species initialized at construction explicitly return false.
    internal abstract bool InitializationPending { get; }
    internal byte? NativeStandardRandom { get; private set; }

    // bank0.enemyStandardUpdate loads graphics/properties then publishes
    // Enemy.var3d from one RNG draw before dispatching species state zero.
    private protected OracleRandomResult ConsumeNativeStandardInit(OracleRandom random)
    {
        if (_pendingNativeInitialHealth is int health)
        {
            Health = health;
            RestartAnimation(_animation.AnimationIndex);
            _pendingNativeInitialHealth = null;
        }
        var result = random.Next();
        NativeStandardRandom = result.Value;
        return result;
    }

    private Func<RoomEntitySpawn, bool>? _nativePartFactory;
    private Func<RoomEntitySpawn, bool>? _nativeEnemyFactory;
    internal void BindNativeEnemyAllocation(Func<RoomEntitySpawn, bool> create) => _nativeEnemyFactory = create;
    private protected bool TrySpawnNativeEnemy(RoomEntitySpawn spawn, ICollection<RoomEntitySpawn> spawns)
    {
        if (_nativeEnemyFactory is not null) return _nativeEnemyFactory(spawn);
        spawns.Add(spawn);
        return true;
    }
    private Func<int, bool>? _nativePartCapacity;
    internal void BindNativePartAllocation(Func<RoomEntitySpawn, bool> create, Func<int, bool> capacity)
    { _nativePartFactory = create; _nativePartCapacity = capacity; }
    private protected bool NativePartsAvailable(int count) => _nativePartCapacity?.Invoke(count) ?? true;
    private protected bool TrySpawnNativePart(RoomEntitySpawn spawn, ICollection<RoomEntitySpawn> spawns)
    {
        if (_nativePartFactory is not null) return _nativePartFactory(spawn);
        spawns.Add(spawn);
        return true;
    }
    private static CommonEnemyBehavior _behavior => CommonEnemyBehavior.Shared;
    private EnemyAnimationPlayer _animation = null!;
    private int _animationCount;
    private int _collisionRadiusX;
    private int _collisionRadiusY;
    private int _globalFrameCounter;
    private bool _statusPaletteSuppressed;
    private bool _publishedDamagePalette;
    private (int Id,int SubId,byte? Flags)? _nativeOamSource;
    // The existing damage palette selection is the actual renderer owner.
    // Combine its live palette with the source graphics bank bit, as the
    // native updateEnemies tail does, never infer an unimported attribute.
    internal int? NativeRenderOamFlags(int id,int subId)
    {
        if (_nativeOamSource is not { } source || source.Id!=id || source.SubId!=subId)
            _nativeOamSource=(id,subId,EnemyDefinitionDatabase.For(AssetRoot).NativeOamFlags(id,subId));
        if (_nativeOamSource?.Flags is not byte flags) return null;
        // The animation player owns the actual texture selection. Preserve
        // only the native source bank bit which has no Godot texture analogue.
        if (_animation is null || !_animation.HasFrames) return null;
        return (flags & 0xf8) | (_publishedDamagePalette ? _animation.DamagePalette : _animation.BasePalette);
    }
    private OracleRoomData? _knockbackRoom;
    private EnemyKnockbackMotion _knockbackMotion;
    private Func<Vector2>? _knockbackPosition;
    private Func<int>? _knockbackNativeSpeed;
    private Action<Vector2>? _setKnockbackPosition;
    private bool _knockbackChecksHazards;
    private bool? _knockbackHoleAnimation;
    private bool _pendingKnockbackDeath;
    private bool _completedKnockbackDeath;
    private OracleRoomData? _hazardRoom;
    private Func<int>? _hazardZ;
    private bool _animateWhileFallingInHole;
    private bool _hazardActive;
    private int _hazardCounter;
    private EnemyHazardEffectRequest? _pendingHazardEffect;

    public bool IsDead { get; protected set; }
    internal int GaleDrawZ { get; set; }
    internal bool GaleCollisionDisabled { get; set; }
    internal virtual void FinishGale() => Finish();
    public bool DiedInHazard { get; protected set; }
    public HazardType DeathHazard { get; protected set; }
    // enemyLoadGraphicsAndProperties writes health on the first dispatch.
    // Pending species retain configuration separately from live slot health.
    private int? _pendingNativeInitialHealth;
    internal int Health { get; set; }
    internal int InvincibilityCounter { get; set; }
    internal int KnockbackCounter { get; private protected set; }
    internal bool HasActiveKnockback => (KnockbackCounter & 0x7f) != 0;
    internal Func<Vector2, int, bool>? TryCreateKnockbackDust { private get; set; }
    internal int KnockbackAngle { get; private protected set; }
    internal bool PendingKnockbackDeath => _pendingKnockbackDeath;
    private NativeEnemyHitLatch _nativeHit;
    internal virtual bool NativeHitPending => _nativeHit.Pending;
    internal virtual void DeferNativeHitStatus() => _nativeHit.Publish();
    internal void DeferNativeZeroKnockbackHit(Vector2 sourcePosition)
    {
        // ENEMYDMG_30/$44 write JUST_HIT, a zero knockback count and the collision angle.
        // Their respective handlers own the damage and invincibility duration.
        KnockbackCounter = 0;
        KnockbackAngle = OracleObjectMovement.Shared.RelativeAngle(
            OracleObjectMath.ToPixelPosition(CurrentKnockbackPosition),
            OracleObjectMath.ToPixelPosition(sourcePosition)) ^ ObjectAngle.HalfTurn;
        DeferNativeHitStatus();
    }
    private protected virtual void ClearNativeHitStatus() => _nativeHit.Clear();
    internal bool ConsumeNativeHitStatus()
    {
        if (!NativeHitPending) return false;
        ClearNativeHitStatus();
        return true;
    }
    internal virtual void ApplyBoomerangStun(int updates) => throw new NotSupportedException(
        $"{GetType().Name}: collisionEffect22 requires a native stun-counter owner.");
    private protected int ApplySeedDamageStatus(bool ember, int damage)
    {
        var data = EnemyDamageStatusDatabase.Shared;
        var status = ember ? data.Ember : data.Pegasus;
        if (ember)
        {
            Health = Math.Max(0, Health - damage);
            DeferNativeHitStatus();
        }
        InvincibilityCounter = status.InvincibilityCounter;
        return status.StunCounter;
    }
    internal bool IsFallingIntoHole =>
        _hazardActive && DeathHazard == HazardType.Hole;
    // ecom_checkHazardsCommon takes ownership of counter1/counter2 while
    // the enemy is being pulled into a hole. Species timers remain suspended.
    internal int? NativeHoleFallCounter => IsFallingIntoHole ? _hazardCounter : null;
    internal int NativeHoleFallAnimationFlag => _animateWhileFallingInHole ? 1 : 0;
    internal int AnimationIndex => _animation.AnimationIndex;
    internal int AnimationFrame => _animation.FrameIndex;
    internal int AnimationParameter => _animation.CurrentParameter;
    internal Texture2D CurrentAnimationTexture => _animation.CurrentTexture;
    protected Texture2D AnimationTextureForPalette(int palette) => _animation.CurrentTextureForPalette(palette);
    internal virtual Texture2D CurrentDrawTexture =>
        DrawsDamagePalette
            ? _animation.DamageTexture
            : _animation.CurrentTexture;
    protected bool DrawsDamagePalette => _publishedDamagePalette;
    internal bool SwallowPending { get; private set; }
    // Native draw culling clears $1a, not collisionType bit 7 ($24).
    // Keep the raw collision flag independent of presentation admission.
    internal virtual bool NativeCollisionEnabled =>
        !GaleCollisionDisabled && !IsDead && !SwallowPending && !_pendingKnockbackDeath && !_hazardActive;
    internal virtual bool CollisionEnabled => NativeCollisionEnabled && Visible;
    /// <summary>Room-space contact region. Overlap alone does not establish damage eligibility.</summary>
    public virtual Rect2 CollisionBounds => new(
        Position - new Vector2(_collisionRadiusX, _collisionRadiusY),
        new Vector2(_collisionRadiusX * 2, _collisionRadiusY * 2));
    internal int NativeCollisionRadiusX => _collisionRadiusX;
    internal int NativeCollisionRadiusY => _collisionRadiusY;
    internal EnemyAnimationPlayer Animation => _animation;
    protected virtual bool DrawsAnimation => !IsDead && Visible;
    protected virtual Vector2 AnimationDrawOffset => _animation.CurrentOffset;

    internal void InitializeEnemy(
        Vector2 position,
        EnemyCharacterConfiguration configuration,
        int initialAnimation = 0,
        IReadOnlyDictionary<int, Color[]>? paletteOverrides = null,
        bool positionedOam = false,
        IReadOnlyList<int>? paletteVariants = null,
        IReadOnlyList<int[]>? animationSourceOffsets = null,
        bool deferNativeInitialization = false,
        IReadOnlyList<int[]>? animationNativeCursors = null)
    {
        AssetRoot = configuration.AssetRoot;
        Position = position;
        NativeStandardRandom = null;
        _pendingNativeInitialHealth = deferNativeInitialization ? configuration.Health : null;
        Health = deferNativeInitialization ? 0 : configuration.Health;
        IsDead = false;
        SwallowPending = false;
        DiedInHazard = false;
        DeathHazard = HazardType.None;
        InvincibilityCounter = 0;
        ClearNativeHitStatus();
        KnockbackCounter = 0;
        KnockbackAngle = 0;
        _globalFrameCounter = 0;
        _statusPaletteSuppressed = false;
        _publishedDamagePalette = false;
        _nativeOamSource = null;
        _knockbackRoom = null;
        _knockbackMotion = EnemyKnockbackMotion.None;
        _knockbackPosition = null;
        _knockbackNativeSpeed = null;
        _setKnockbackPosition = null;
        _knockbackChecksHazards = false;
        _knockbackHoleAnimation = null;
        _pendingKnockbackDeath = false;
        _completedKnockbackDeath = false;
        _hazardRoom = null;
        _hazardZ = null;
        _animateWhileFallingInHole = true;
        _hazardActive = false;
        _hazardCounter = 0;
        _pendingHazardEffect = null;
        _collisionRadiusX = configuration.CollisionRadiusX;
        _collisionRadiusY = configuration.CollisionRadiusY;
        _animationCount = configuration.Animations.Count;
        _animation = new EnemyAnimationPlayer(this, _animationCount);
        _animation.Load(
            configuration.Source,
            configuration.Animations,
            configuration.TileBase,
            configuration.Palette,
            configuration.DamagePalette,
            paletteOverrides,
            configuration.SourceGrayscaleInverted,
            positionedOam,
            paletteVariants,
            animationSourceOffsets,
            animationNativeCursors);
        // The native graphics loader publishes the first animation only at
        // the first eligible enemy update. Preload its texture separately.
        if (deferNativeInitialization)
            _animation.PrepareAnimation(Mathf.Clamp(initialAnimation, 0, _animationCount - 1));
        else
            RestartAnimation(initialAnimation);
        QueueRedraw();
    }

    /// <summary>
    /// Selects the movement helper called by enemy handlers for
    /// ENEMYSTATUS_KNOCKBACK. Collision response still decides whether a
    /// particular attack writes a knockback counter.
    /// </summary>
    private protected void ConfigureSwordKnockback(
        OracleRoomData room,
        EnemyKnockbackMotion motion,
        bool checksHazards = false,
        Func<Vector2>? precisePosition = null,
        Action<Vector2>? setPrecisePosition = null,
        bool? knockbackHoleAnimation = null,
        Func<int>? nativeSpeed = null)
    {
        if ((precisePosition is null) != (setPrecisePosition is null))
        {
            throw new ArgumentException(
                "Knockback precise-position callbacks must be supplied together.");
        }
        if (motion == EnemyKnockbackMotion.None)
        {
            throw new ArgumentOutOfRangeException(
                nameof(motion), motion,
                "Configured sword knockback requires a movement policy.");
        }

        _knockbackRoom = room;
        _knockbackMotion = motion;
        _knockbackChecksHazards = checksHazards;
        _knockbackHoleAnimation = knockbackHoleAnimation;
        _knockbackPosition = precisePosition;
        _knockbackNativeSpeed = nativeSpeed;
        _setKnockbackPosition = setPrecisePosition;
        if (checksHazards)
            ConfigureHazards(room);
    }

    /// <summary>
    /// Enables the common ecom_checkHazards path. Ground probes use the
    /// original y+$05/x-$01 then y+$05/x+$01 order; optional Z reports the
    /// signed 8.8 altitude used to ignore airborne enemies.
    /// </summary>
    private protected void ConfigureHazards(
        OracleRoomData room,
        bool animateWhileFallingInHole = true,
        Func<int>? zPosition = null)
    {
        _hazardRoom = room;
        _animateWhileFallingInHole = animateWhileFallingInHole;
        _hazardZ = zPosition;
    }

    internal void ApplySwordKnockback(
        Vector2 sourcePosition,
        EnemyKnockbackStrength strength)
    {
        if (strength == EnemyKnockbackStrength.None)
            return;
        if (_knockbackMotion == EnemyKnockbackMotion.None ||
            _knockbackRoom is null)
        {
            throw new InvalidOperationException(
                $"{GetType().Name} accepted sword knockback without a movement policy.");
        }

        int profileIndex = (int)strength - (int)EnemyKnockbackStrength.Low;
        if (profileIndex < 0 ||
            profileIndex >= _behavior.EnemySwordDamageProfiles.Count - 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(strength), strength, "Unknown enemy knockback strength.");
        }
        EnemyBehaviorPair profile =
            _behavior.EnemySwordDamageProfiles[profileIndex];
        InvincibilityCounter = profile.First;
        KnockbackCounter = profile.Second;

        // enemyStandardUpdate prioritizes ENEMYSTATUS_KNOCKBACK over
        // ENEMYSTATUS_DEAD. A health-zero hit disables collision immediately,
        // but the object remains visible and completes every recoil update
        // before its death handler runs on the following update.
        if (IsDead)
        {
            IsDead = false;
            Visible = true;
            _pendingKnockbackDeath = true;
        }

        Vector2 source = OracleObjectMath.ToPixelPosition(sourcePosition);
        Vector2 target = OracleObjectMath.ToPixelPosition(CurrentKnockbackPosition);
        // the collision pass aims from the struck object toward the item or
        // Link, then writes the opposite angle to Object.knockbackAngle.
        // Even coincident positions follow this path: $18 xor $10 = $08.
        KnockbackAngle =
            OracleObjectMovement.Shared.RelativeAngle(target, source) ^ ObjectAngle.HalfTurn;
        QueueRedraw();
    }

    internal void ApplySwordNoKnockback(
        Vector2 sourcePosition,
        EnemyKnockbackStrength strength)
    {
        if (IsDead || strength == EnemyKnockbackStrength.None)
            return;

        // COLLISIONEFFECT_SWORD_NO_KNOCKBACK uses ENEMYDMG_0c: the hit still
        // grants $20 invincibility updates and writes a zero knockbackCounter.
        InvincibilityCounter =
            _behavior.EnemySwordDamageProfiles[3].First;
        KnockbackCounter = 0;
        // ENEMYDMG_0c still sets flag$10: a zero recoil count does not
        // suppress publication of the source collision angle.
        KnockbackAngle = OracleObjectMovement.Shared.RelativeAngle(
            OracleObjectMath.ToPixelPosition(CurrentKnockbackPosition),
            OracleObjectMath.ToPixelPosition(sourcePosition)) ^ ObjectAngle.HalfTurn;
        QueueRedraw();
    }

    // ENEMYDMG_0c for species that own their zero-HP state machine.
    // The species keeps its own collision-enabled latch (including when
    // restoring incidental HP for a split or a delayed defeat animation).
    private protected bool TakeSpeciesNoKnockbackHit(Vector2 origin, int damage, ref bool collision)
    {
        if (!CollisionEnabled || InvincibilityCounter != 0 || NativeHitPending) return false;
        Health = Math.Max(0, Health - Math.Max(0, damage));
        if (Health == 0) collision = false;
        ApplySwordNoKnockback(origin, EnemyKnockbackStrength.Normal);
        DeferNativeHitStatus();
        return true;
    }

    internal virtual bool TakeDeferredNoKnockbackHit(Vector2 sourcePosition, int damage)
    {
        if (!CollisionEnabled || InvincibilityCounter != 0) return false;
        ApplyDamage(damage, invincibilityFrames: 0);
        // ENEMYDMG_0c still writes JUST_HIT and disables collision at zero HP.
        // Its zero recoil count leaves death for the next normal status dispatch.
        if (IsDead)
        {
            IsDead = false;
            Visible = true;
            _pendingKnockbackDeath = true;
        }
        ApplySwordNoKnockback(sourcePosition, EnemyKnockbackStrength.Normal);
        return true;
    }

    internal void ApplySwordBump(
        Vector2 sourcePosition,
        EnemyKnockbackStrength strength)
    {
        if (strength == EnemyKnockbackStrength.None)
            return;
        if (_knockbackMotion == EnemyKnockbackMotion.None ||
            _knockbackRoom is null)
        {
            throw new InvalidOperationException(
                $"{GetType().Name} accepted sword bump without a movement policy.");
        }

        // ENEMYCOLLISION_HARDHAT_BEETLE maps every ordinary sword response
        // to ENEMYDMG_14 and only the high-recoil attacks to ENEMYDMG_18.
        EnemyKnockbackStrength bumpStrength =
            strength == EnemyKnockbackStrength.High
                ? EnemyKnockbackStrength.High
                : EnemyKnockbackStrength.Normal;
        int profileIndex =
            (int)bumpStrength - (int)EnemyKnockbackStrength.Low;
        EnemyBehaviorPair profile =
            _behavior.EnemySwordDamageProfiles[profileIndex];

        // the source writes $eb/$e6. Its common post-update path increments
        // negative counters to zero and deliberately does not damage-blink.
        InvincibilityCounter = -profile.First;
        KnockbackCounter = profile.Second;
        Vector2 source = OracleObjectMath.ToPixelPosition(sourcePosition);
        Vector2 target =
            OracleObjectMath.ToPixelPosition(CurrentKnockbackPosition);
        KnockbackAngle =
            OracleObjectMovement.Shared.RelativeAngle(target, source) ^ ObjectAngle.HalfTurn;
        QueueRedraw();
    }

    // Native post-object melee writes JUST_HIT for the enemy's next visit,
    // where enemyStandardUpdate checks it before starting recoil.
    internal bool TakeDeferredSwordHit(Vector2 sourcePosition, int damage)
    {
        if (NativeHitPending || !TakeSwordHit(sourcePosition, damage)) return false;
        DeferNativeHitStatus();
        return true;
    }

    internal virtual bool TakeSwordHit(Vector2 sourcePosition, int damage)
    {
        if (IsDead || !CollisionEnabled || InvincibilityCounter != 0)
            return false;
        return ApplyDamage(damage, SwordInvincibilityFrames);
    }

    /// <summary>
    /// ENEMYDMG_$34/$28 leave an armored target unharmed, suppress repeated
    /// collisions with a negative invincibility counter, and apply no target
    /// knockback.
    /// </summary>
    private protected bool AcceptArmoredSwordHit(int invincibilityFrames)
    {
        if (invincibilityFrames <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(invincibilityFrames));
        }
        if (IsDead || !CollisionEnabled || InvincibilityCounter != 0)
            return false;

        InvincibilityCounter = -invincibilityFrames;
        KnockbackCounter = 0;
        DeferNativeHitStatus(); // ENEMYDMG_$34/$28 set JUST_HIT with no health loss.
        QueueRedraw();
        return true;
    }

    internal virtual bool TakeBurnHit(int damage) =>
        !IsDead && CollisionEnabled && ApplyDamage(damage, invincibilityFrames: 0);

    /// <summary>Tests live collision bounds only for an enabled, surviving enemy.</summary>
    public bool OverlapsLink(Vector2 linkPosition) =>
        !IsDead && CollisionEnabled &&
        Player.EnemyCollisionOverlaps(linkPosition, CollisionBounds);

    /// <returns>
    /// True when shared status handling consumes the enemy's update. Handlers
    /// that continue normal AI during hit/recoil can opt out of recoil motion.
    /// </returns>
    protected bool BeginFrame(bool advanceInvincibility = true, bool continueDuringHitAndKnockback = false,
        bool continueDuringJustHit = false)
    {
        if (ContinueHazard())
            return true;
        if (advanceInvincibility) AdvanceInvincibilityCounter();
        // enemyStandardUpdate dispatches JUST_HIT before decrementing
        // knockbackCounter or checking health. Post-update clears bit7.
        if (ConsumeNativeHitStatus())
            return !continueDuringHitAndKnockback && !continueDuringJustHit;
        if (_pendingKnockbackDeath && !HasActiveKnockback)
        {
            _pendingKnockbackDeath = false;
            _completedKnockbackDeath = true;
            CompleteKnockbackDeath();
            QueueRedraw();
            return true;
        }
        if (continueDuringHitAndKnockback && HasActiveKnockback)
        {
            // enemyStandardUpdate decrements this counter even for handlers
            // such as gel.s that ignore recoil motion and run normal AI.
            KnockbackCounter--;
            return false;
        }
        return UpdateKnockback();
    }

    /// <summary>
    /// Advances the signed common invincibility byte without dispatching the
    /// ordinary knockback path. Species with source-defined airborne recoil
    /// use this before their custom status handler.
    /// </summary>
    private protected void AdvanceInvincibilityCounter()
    {
        if (InvincibilityCounter == 0)
            return;
        InvincibilityCounter += InvincibilityCounter > 0 ? -1 : 1;
        QueueRedraw();
    }

    /// <summary>
    /// Applies a collision-table bump profile without assuming it came from a
    /// sword. The source stores negative invincibility for shield/shovel
    /// bumps, plus an angle directed away from the colliding item.
    /// </summary>
    private protected void ApplyCollisionBump(
        Vector2 sourcePosition,
        int invincibilityFrames,
        int knockbackFrames)
    {
        if (invincibilityFrames <= 0)
            throw new ArgumentOutOfRangeException(nameof(invincibilityFrames));
        if (knockbackFrames < 0)
            throw new ArgumentOutOfRangeException(nameof(knockbackFrames));

        InvincibilityCounter = -invincibilityFrames;
        KnockbackCounter = knockbackFrames;
        Vector2 source = OracleObjectMath.ToPixelPosition(sourcePosition);
        Vector2 target =
            OracleObjectMath.ToPixelPosition(CurrentKnockbackPosition);
        KnockbackAngle =
            OracleObjectMovement.Shared.RelativeAngle(target, source) ^ ObjectAngle.HalfTurn;
        QueueRedraw();
    }

    /// <summary>
    /// Applies ENEMYDMG_$10/$14/$18 using the corresponding imported common
    /// damage-table row. Shield collision mode $10 uses the first two rows.
    /// </summary>
    private protected void ApplyCollisionBump(
        Vector2 sourcePosition,
        EnemyKnockbackStrength strength)
    {
        int profileIndex =
            (int)strength - (int)EnemyKnockbackStrength.Low;
        if (profileIndex < 0 ||
            profileIndex >= _behavior.EnemySwordDamageProfiles.Count - 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(strength), strength, "Unknown enemy bump strength.");
        }
        EnemyBehaviorPair profile =
            _behavior.EnemySwordDamageProfiles[profileIndex];
        ApplyCollisionBump(
            sourcePosition,
            profile.First,
            profile.Second);
    }

    internal virtual bool TryApplyCollisionBump(
        Rect2 hitbox,
        Vector2 sourcePosition,
        EnemyKnockbackStrength strength)
    {
        if (IsDead || !CollisionEnabled || InvincibilityCounter != 0 ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(CollisionBounds, hitbox))
        {
            return false;
        }
        if (_knockbackMotion == EnemyKnockbackMotion.None ||
            _knockbackRoom is null)
        {
            throw new InvalidOperationException(
                $"{GetType().Name} accepted a shield bump without a " +
                "movement policy.");
        }

        ApplyCollisionBump(sourcePosition, strength);
        return true;
    }

    protected virtual int SwordInvincibilityFrames =>
        _behavior.EnemySwordDamageProfiles[1].First;

    protected void SetAnimation(int index)
    {
        int safeIndex = Mathf.Clamp(index, 0, _animationCount - 1);
        if (_animation.AnimationIndex != safeIndex || !_animation.HasFrames)
            RestartAnimation(safeIndex);
    }

    protected void RestartAnimation(int index) =>
        _animation.SetAnimation(Mathf.Clamp(index, 0, _animationCount - 1));

    protected void SetNativeAngleAnimation(int angle)
    {
        int index=CommonEnemyBehavior.Shared.AngleAnimations[angle].Value;
        if(index>=4)
        {
            int difference=(index-AnimationIndex)&255;
            if(difference==7||((difference-3)&255)<2)return;
            index=((angle+4)&ObjectAngle.CardinalMask)>>3;
        }
        SetAnimation(index);
    }

    protected void AdvanceAnimation(int decrement = 1) =>
        _animation.Advance(decrement);

    // Seasons ecom_seasonsFunc_4446 substitutes magnetic movement for the hazard check.
    private protected bool ApplyMagneticPull(Player? link)
    {
        if (link is null || _hazardRoom is null || link.Inventory.RuntimeState.Game != OracleGame.Seasons ||
            link.Inventory.RuntimeState.ReadField("wMagnetGloveState") == 0) return false;
        _hazardActive = false;
        int angle = OracleObjectMovement.Shared.RelativeAngle(Position, link.PrecisePosition);
        Position = EnemyTerrainMovement.ApplyGivenVelocity(this, _hazardRoom, Position, angle, ObjectSpeed.Speed80);
        return true;
    }

    /// <returns>
    /// True when ecom_checkHazards consumed the remainder of this enemy's
    /// handler update.
    /// </returns>
    protected bool CheckHazards(bool? holeAnimation = null)
    {
        if (_hazardRoom is null || _hazardActive ||
            (_hazardZ?.Invoke() ?? 0) < 0)
        {
            return false;
        }

        Vector2 pixels = OracleObjectMath.ToPixelPosition(Position);
        HazardType hazard = _hazardRoom.GetTerrainInfo(
            pixels + new Vector2(
                _behavior.EnemyHazards.FirstProbeX,
                _behavior.EnemyHazards.ProbeY)).Hazard;
        int xNudge = _behavior.EnemyHazards.FirstProbeX;
        if (hazard == HazardType.None)
        {
            hazard = _hazardRoom.GetTerrainInfo(
                pixels + new Vector2(
                    _behavior.EnemyHazards.SecondProbeX,
                    _behavior.EnemyHazards.ProbeY)).Hazard;
            xNudge = _behavior.EnemyHazards.SecondProbeX;
        }
        if (hazard == HazardType.None)
        {
            // ecom_checkHazards calls ecom_updateMovingPlatform even on a
            // state-zero visit, before the species' own movement or return.
            byte tile = _hazardRoom.GetMetatile(pixels + new Vector2(0, _behavior.EnemyHazards.ProbeY));
            if (TilePropertyDatabase.For(AssetRoot).EnemyConveyorAngle(_hazardRoom.ActiveCollisions, tile) is int angle)
            {
                var destination = EnemyTerrainMovement.ApplyGivenVelocity(this, _hazardRoom,
                    CurrentKnockbackPosition, angle, ObjectSpeed.Speed80);
                if (_setKnockbackPosition is not null) _setKnockbackPosition(destination);
                else Position = destination;
                QueueRedraw();
            }
            return false;
        }

        if (holeAnimation.HasValue) _animateWhileFallingInHole = holeAnimation.Value;
        BeginHazard(hazard, xNudge);
        UpdateActiveHazard();
        QueueRedraw();
        return true;
    }

    // species may gate the active hazard handler on another object's var3f.
    private protected bool ContinueHazard()
    {
        if (!_hazardActive) return false;
        UpdateActiveHazard();
        QueueRedraw();
        return true;
    }

    protected void Revive(int health)
    {
        IsDead = false;
        _pendingKnockbackDeath = false;
        _completedKnockbackDeath = false;
        _hazardActive = false;
        _hazardCounter = 0;
        _pendingHazardEffect = null;
        DiedInHazard = false;
        DeathHazard = HazardType.None;
        Health = health;
        InvincibilityCounter = 0;
        KnockbackCounter = 0;
        Visible = true;
    }

    protected void SetCollisionRadii(int radiusX, int radiusY)
    {
        if (radiusX <= 0)
            throw new ArgumentOutOfRangeException(nameof(radiusX));
        if (radiusY <= 0)
            throw new ArgumentOutOfRangeException(nameof(radiusY));
        _collisionRadiusX = radiusX;
        _collisionRadiusY = radiusY;
    }
    internal void SetNativeCollisionRadii(int radiusX, int radiusY)
    {
        if (radiusX is < 0 or > 255 || radiusY is < 0 or > 255)
            throw new ArgumentOutOfRangeException(nameof(radiusX));
        _collisionRadiusX = radiusX; _collisionRadiusY = radiusY;
    }

    protected void Finish()
    {
        _pendingKnockbackDeath = false;
        IsDead = true;
        Visible = false;
    }

    // collisionEffect25 clears health and collision immediately. var3f bit 7
    // suppresses the puff, sound and drop on the next enemy dispatch.
    internal void QueueSwallow()
    {
        Health = 0;
        SwallowPending = true;
    }

    internal void Swallow()
    {
        SwallowPending = false;
        Health = 0;
        _completedKnockbackDeath = false;
        Finish();
    }

    protected virtual void CompleteKnockbackDeath() => Finish();

    internal void KillFromParent()
    {
        Health = 0;
        _pendingKnockbackDeath = true;
    }

    // commonBossCode.s:enemyBoss_dead, after the species has retired its linked objects.
    private protected int AdvanceBossDeath(RoomEntityManager world, int id, ref bool started, int counter,
        ICollection<RoomEntitySpawn> spawns, int zHigh = 0)
    {
        return NativeBossDeathSequence.Advance(ref started, counter, world.DisableLinkCollisionsAndMenu,
            () => world.OnSoundRequested(SoundId.SndBossDead), () => Visible = !Visible,
            () => TrySpawnNativePart(new BossDeathExplosionSpawn(Position.Floor(), id, zHigh, NativeSubid: id, AllocatedByGetFreePartSlot: true), spawns),
            () =>
            {
                int music = world.NativeRoomMusicSource();
                world.SetNativeActiveMusic(music);
                world.OnSoundRequested(music);
                Finish();
            });
    }

    internal bool HasCompletedKnockbackDeath => _completedKnockbackDeath;

    internal bool TakeCompletedKnockbackDeath()
    {
        bool completed = _completedKnockbackDeath;
        _completedKnockbackDeath = false;
        return completed;
    }

    internal EnemyHazardEffectRequest? TakeHazardEffect()
    {
        EnemyHazardEffectRequest? effect = _pendingHazardEffect;
        _pendingHazardEffect = null;
        return effect;
    }

    internal void SetGlobalFrameCounter(int frameCounter) =>
        _globalFrameCounter = frameCounter & 0xff;

    // bank0.updateEnemies publishes oamFlags at the end of each slot's
    // visit, before the later collision pass can install a new hit timer.
    // The renderer retains that selection until another enemy visit.
    internal void PublishNativeStatusPalette()
    {
        bool damagePalette = !_statusPaletteSuppressed && InvincibilityCounter > 0 && (_globalFrameCounter & 4) == 0;
        if (_publishedDamagePalette == damagePalette) return;
        _publishedDamagePalette = damagePalette;
        QueueRedraw();
    }

    internal void SetStatusPaletteSuppressed(bool suppressed)
    {
        // bank0._updateEnemiesIfStateIsZero restores oamFlagsBackup even
        // when it skips an initialized enemy; its hit counter stays frozen.
        _statusPaletteSuppressed = suppressed;
        if (suppressed) PublishNativeStatusPalette();
    }

    public override void _Draw()
    {
        if (DrawsAnimation)
            DrawCurrentAnimation();
    }

    protected void DrawCurrentAnimation()
    {
        if (!_animation.HasFrames)
            return;
        DrawTexture(
            CurrentDrawTexture,
            (GaleCollisionDisabled ? _animation.CurrentOffset + new Vector2(0, GaleDrawZ) : AnimationDrawOffset) + TransitionDrawOffset);
    }

    protected bool ApplyDamage(int damage, int invincibilityFrames)
    {
        Health = Math.Max(0, Health - Math.Max(1, damage));
        if (Health == 0)
            Finish();
        else if (invincibilityFrames > 0)
            InvincibilityCounter = invincibilityFrames;
        return true;
    }

    // The logical object coordinate is also the knockback origin; sprite
    // presentation may round it to pixels. Diagnostics must read this live value.
    internal virtual Vector2 NativeLogicalPosition => CurrentKnockbackPosition;

    internal void PreventPassingGroundObject(Vector2 obstacle, int radiusY, int radiusX)
    {
        if ((_hazardZ?.Invoke() ?? 0) < 0) return;
        Vector2 position = CurrentKnockbackPosition;
        if (LinkObjectBlocking.ResolveOverlap(position, _collisionRadiusY, _collisionRadiusX,
                obstacle, radiusY, radiusX) is not { } hit) return;
        if (hit.Horizontal) position.X += hit.Coordinate - Mathf.Floor(position.X);
        else position.Y += hit.Coordinate - Mathf.Floor(position.Y);
        if (_setKnockbackPosition is not null) _setKnockbackPosition(position);
        else Position = position;
    }

    private Vector2 CurrentKnockbackPosition =>
        _knockbackPosition?.Invoke() ?? Position;

    private protected virtual bool UpdateKnockback()
    {
        if (!HasActiveKnockback)
            return false;

        KnockbackCounter--;
        // ecom_updateKnockback rotates the already-decremented byte. Dust
        // allocation precedes movement and failure does not stop recoil.
        if ((KnockbackCounter & 0x83) == 0x80)
            (TryCreateKnockbackDust ?? throw new InvalidOperationException(
                "ecom_updateKnockback high-bit recoil requires INTERAC$0f:$01 allocation."))
                (CurrentKnockbackPosition, (_hazardZ?.Invoke() ?? 0) >> 8);
        bool moved = MoveKnockback();
        if (!moved)
            KnockbackCounter &= 0x80;

        if (_knockbackChecksHazards && CheckHazards(_knockbackHoleAnimation))
        {
            QueueRedraw();
            return true;
        }
        QueueRedraw();
        return true;
    }

    private void BeginHazard(HazardType hazard, int xNudge)
    {
        DeathHazard = hazard;
        DiedInHazard = true;
        InvincibilityCounter = 0;
        KnockbackCounter = 0;
        _pendingKnockbackDeath = false;
        _completedKnockbackDeath = false;
        _hazardActive = true;
        _hazardCounter = _behavior.EnemyHazards.FallFrames;
        Position += new Vector2(xNudge, 0);
    }

    private void UpdateActiveHazard()
    {
        if (!_hazardActive)
            return;

        if (DeathHazard != HazardType.Hole)
        {
            CompleteHazard();
            return;
        }

        _hazardCounter--;
        if (_hazardCounter == 0)
        {
            CompleteHazard();
            return;
        }

        if ((_hazardCounter & _behavior.EnemyHazards.PullIntervalMask) == 0)
        {
            Vector2 pixels = OracleObjectMath.ToPixelPosition(Position);
            var target = new Vector2(
                (Mathf.FloorToInt(pixels.X) & 0xf0) + 8,
                ((Mathf.FloorToInt(pixels.Y) +
                    _behavior.EnemyHazards.ProbeY) & 0xf0) + 8);
            if (pixels == target)
            {
                CompleteHazard();
                return;
            }

            int angle = OracleObjectMovement.Shared.RelativeAngle(pixels, target);
            Position = EnemyTerrainMovement.ApplyGivenVelocity(this, _hazardRoom!, Position,
                angle, _behavior.EnemyHazards.PullSpeedRaw);
        }

        // the source subtracts three from animCounter (clamped at zero) and
        // then calls enemyAnimate. Zol and Gel deliberately use the variant
        // that leaves their current frame untouched.
        if (_animateWhileFallingInHole)
            AdvanceAnimation(_behavior.EnemyHazards.AnimationDecrement);
    }

    private void CompleteHazard()
    {
        _hazardActive = false;
        _hazardCounter = 0;
        _pendingHazardEffect = new EnemyHazardEffectRequest(
            Position, DeathHazard);
        Finish();
    }

    private bool MoveKnockback()
    {
        Vector2 position = CurrentKnockbackPosition;
        int speed = (KnockbackCounter & 0x80) != 0
            ? _behavior.EnemyKnockback.HighSpeedRaw : _behavior.EnemyKnockback.NormalSpeedRaw;
        EnemyAdjacentWallProbe walls =
            EnemyAdjacentWallResolver.Shared.Probe(
                position,
                KnockbackAngle,
                IsKnockbackCollision);

        if (_knockbackNativeSpeed is not null)
        {
            bool moved = EnemyTerrainMovement.ApplyGivenAdjacentWalls(ref position,
                KnockbackAngle, MovementVelocity(speed, KnockbackAngle), walls, _knockbackNativeSpeed());
            if (_setKnockbackPosition is not null) _setKnockbackPosition(position);
            else Position = position;
            return moved;
        }

        // at SPEED_200 every nonzero source component is at least $63, which
        // ecom_applyGivenVelocityGivenAdjacentWalls counts as movement even
        // when the high byte does not change.
        Vector2 movement =
            MovementDelta(
                speed,
                KnockbackAngle);
        if (walls.YBlocked)
            movement.Y = 0;
        if (walls.XBlocked)
            movement.X = 0;
        if (movement == Vector2.Zero)
            return false;

        Vector2 destination = position + movement;
        if (_setKnockbackPosition is not null)
            _setKnockbackPosition(destination);
        else
            Position = destination;
        return true;
    }

    private bool IsKnockbackCollision(Vector2I point)
    {
        if (_knockbackRoom is null ||
            point.X < 0 || point.X >= _knockbackRoom.Width ||
            point.Y < 0 || point.Y >= _knockbackRoom.Height)
        {
            return true;
        }

        return _knockbackMotion == EnemyKnockbackMotion.Terrain &&
            _knockbackRoom.IsSolid(point);
    }
}

internal enum EnemyKnockbackMotion
{
    None,
    Terrain,
    ScreenBoundary
}

internal readonly record struct EnemyHazardEffectRequest(
    Vector2 Position,
    HazardType Hazard);

internal readonly record struct EnemyCharacterConfiguration(
    string AssetRoot,
    int Health,
    int CollisionRadiusX,
    int CollisionRadiusY,
    Image Source,
    IReadOnlyList<string> Animations,
    int TileBase,
    int Palette,
    int? DamagePalette,
    bool SourceGrayscaleInverted)
{
    internal static EnemyCharacterConfiguration FromImported(
        ImportedEnemyDefinition record) =>
        new(
            record.AssetRoot,
            record.Health,
            record.RadiusX,
            record.RadiusY,
            EnemyVisualSource.LoadComposite(record.Sprites, record.AssetRoot),
            record.Animations,
            record.TileBase,
            record.Palette,
            record.Palette == 5 ? 2 : 5,
            record.SourceGrayscaleInverted);

    internal static EnemyCharacterConfiguration FromSprite(
        string assetRoot,
        int health,
        int collisionRadiusX,
        int collisionRadiusY,
        string spriteName,
        IReadOnlyList<string> animations,
        int tileBase,
        int palette) =>
        new(
            assetRoot,
            health,
            collisionRadiusX,
            collisionRadiusY,
            OracleGraphicsCache.LoadImage(
                assetRoot + $"gfx/{spriteName}.png"),
            animations,
            tileBase,
            palette,
            DamagePalette: palette == 5 ? 2 : 5,
            SourceGrayscaleInverted: true);
}
