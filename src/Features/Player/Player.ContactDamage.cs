namespace Oracles;

public partial class Player
{
    private int _pendingContactDamageRaw;
    private bool _nativeContactSignal;
    private int? _nativeContactMask, _nativeCompanionContactMask;

    // applyDamageToLink ORs the source object's live var3e into the
    // target's one-pass contact byte. Unrepresented collision writers
    // still provide the existing nonzero gameplay signal, not guessed bits.
    private void PublishNativeContactMask(int? mask)
    {
        if (_tasProtectionDiagnosticEnabled && mask is null)
        {
            var frames = new System.Diagnostics.StackTrace(1, false).GetFrames();
            _tasUnknownContactWriter = string.Join(" > ", frames.Take(7).Select(frame =>
            {
                var method = frame.GetMethod();
                return $"{method?.DeclaringType?.Name}.{method?.Name}";
            }));
        }
        if (!_nativeContactSignal) _nativeContactMask = mask;
        else if (_nativeContactMask is int previous && mask is int next)
            _nativeContactMask = previous | next;
        else _nativeContactMask = null;
        _nativeContactSignal = true;
    }

    private void ClearNativeContactMask()
    {
        _nativeContactSignal = false;
        _nativeContactMask = null;
    }
    private bool _tasProtectionDiagnosticEnabled;
    private string? _tasProtectionWriter;
    private string? _tasUnknownContactWriter;

    internal string? CaptureTasProtectionWriter()
    {
        _tasProtectionDiagnosticEnabled = true;
        return _enemyInvincibilityFrames == -128 ? _tasProtectionWriter : null;
    }

    private void RecordTasProtectionWriter(int counter)
    {
        if (!_tasProtectionDiagnosticEnabled || counter != -128) return;
        // Diagnostic only, opt-in on TAS capture. Keep method names, not paths
        // or raw ROM bytes; capture the actual source call, not a guessed owner.
        var frames = new System.Diagnostics.StackTrace(1, false).GetFrames();
        _tasProtectionWriter = string.Join(" > ", frames.Take(7).Select(frame =>
        {
            var method = frame.GetMethod();
            return $"{method?.DeclaringType?.Name}.{method?.Name}";
        }));
    }

    // w1Link.var2a is a one-object-pass publication, independently of the
    // damageToApply byte which remains pending until a consuming handler runs.
    internal bool NativeContactSignal => _nativeContactSignal;
    internal int? NativeContactMask => _nativeContactSignal ? _nativeContactMask : null;
    internal int NativeDamageAccumulator => _damageAccumulator;
    internal int NativeKnockbackAngle => _enemyKnockbackAngle;
    internal int PendingContactDamageRaw => _pendingContactDamageRaw;

    internal void TransferNativeCompanionContact()
    {
        // raft.s:@transferKnockbackToLink copies the pending collision before
        // either raft or Link decrements recoil. Only var2a/2b are cleared.
        OracleRuntimeState memory = _inventory.RuntimeState;
        if (_enemyInvincibilityFrames == 0 && !_nativeContactSignal)
        {
            if (memory.ReadWramByte(CompanionRuntimeState.ContactSignal) == 0) return;
            ReadCompanionContact(memory);
        }
        memory.SetWramByte(CompanionRuntimeState.ContactSignal, 0);
        _nativeCompanionContactMask = null;
        memory.SetWramByte(CompanionRuntimeState.InvincibilityCounter, 0);
    }

    // specialObjects.s:func_410d@companion runs after Link and before collisions.
    // A hit on the animal reaches Link at the next rider copy. While recovering,
    // Link instead publishes his remaining counters back to the animal.
    internal void SynchronizeAnimalContact()
    {
        var memory = _inventory.RuntimeState;
        if (!_nativeContactSignal && _enemyInvincibilityFrames == 0 && _enemyKnockbackFrames == 0 &&
            memory.ReadWramByte(CompanionRuntimeState.DamageToApply) != 0)
            ReadCompanionContact(memory);
        else
            WriteCompanionContact(_pendingContactDamageRaw, _nativeContactSignal,
                (int)_enemyInvincibilityFrames, _enemyKnockbackAngle, (int)_enemyKnockbackFrames, NativeContactMask);
    }

    private void ReadCompanionContact(OracleRuntimeState memory)
    {
        _pendingContactDamageRaw = unchecked((sbyte)memory.ReadWramByte(CompanionRuntimeState.DamageToApply));
        int mask = memory.ReadWramByte(CompanionRuntimeState.ContactSignal);
        _nativeContactSignal = mask != 0;
        _nativeContactMask = _nativeContactSignal && _nativeCompanionContactMask == mask ? mask : null;
        _enemyInvincibilityFrames = unchecked((sbyte)memory.ReadWramByte(CompanionRuntimeState.InvincibilityCounter));
        _enemyKnockbackAngle = memory.ReadWramByte(CompanionRuntimeState.KnockbackAngle);
        _enemyKnockbackFrames = memory.ReadWramByte(CompanionRuntimeState.KnockbackCounter);
    }

    private void WriteCompanionContact(int raw, bool signal, int invincibility, int angle, int knockback,
        int? nativeMask = null, bool accumulateContact = false)
    {
        var memory = _inventory.RuntimeState;
        memory.SetWramByte(CompanionRuntimeState.DamageToApply, unchecked((byte)raw));
        if (accumulateContact && signal)
            AccumulateCompanionContactMask(nativeMask);
        else
        {
            // func_410d copies the rider's entire contact byte, rather than
            // adding another collision to the active D1 object's accumulator.
            _nativeCompanionContactMask = signal ? nativeMask : null;
            memory.SetWramByte(CompanionRuntimeState.ContactSignal, (byte)(signal ? nativeMask ?? 1 : 0));
        }
        memory.SetWramByte(CompanionRuntimeState.InvincibilityCounter, unchecked((byte)invincibility));
        memory.SetWramByte(CompanionRuntimeState.KnockbackAngle, (byte)angle);
        memory.SetWramByte(CompanionRuntimeState.KnockbackCounter, (byte)knockback);
    }

    private void AccumulateCompanionContactMask(int? nativeMask)
    {
        var memory = _inventory.RuntimeState;
        int previous = memory.ReadWramByte(CompanionRuntimeState.ContactSignal);
        // applyDamageToLink ORs var3e into the target's existing var2a. A
        // previous unrepresented writer must keep the merged mask unknown.
        _nativeCompanionContactMask = nativeMask is int mask &&
            (previous == 0 || _nativeCompanionContactMask == previous) ? previous | mask : null;
        memory.SetWramByte(CompanionRuntimeState.ContactSignal, (byte)(previous | (nativeMask ?? 1)));
    }

    private void ClearContactDamage()
    {
        // clearLinkObject/full room loading and resetLinkInvincibility clear
        // both bytes. Coordinate-only scrolling does not reset either byte.
        _pendingContactDamageRaw = 0;
        ClearNativeContactMask();
        _nativeCompanionContactMask = null;
    }

    private bool ConsumeContactDamageBeforeStateDispatch()
    {
        if (WallmasterGrabActive) return false; // linkState0c never calls updateLinkDamageTaken.
        if (SubrosiaWarpActive && !SubrosiaWarpPending) return false; // state0a has no normal-state palette/damage gate.
        // commonCode.updateLinkDamageTaken is called by state01, transformed
        // state1, animal-rider state1 and grabbed state0d substate1. The latter
        // has no text/palette/scroll gate. Other represented states retain the
        // pending byte; their explicit damage calls remain immediate.
        if (EnemyGrabActive)
        {
            if (_enemyGrabSubstate != 1) return false;
        }
        else
        {
            if (_deathPending || _deathAnimationActive || _getItemStatePhase >= 2 ||
                _forcedRespawnPhase >= 2 || _forcedState08Phase >= 2 ||
                _nativeForcedMovementSelected || SpringLaunchActive ||
                _ledgeJumpState != LedgeJumpState.None || _squishAnimation is not null ||
                RespawnWaiting || RespawnRecovering ||
                _fallingInHole || _drowning && _topDownDrownPhase >= 2 ||
                _newGameSlowFalling || _roomWarpFallActive || _roomWarpFallCollapsed ||
                _cutsceneControlled || GaleActive && _galePending < 2)
                return false;
            // normal Link writes this before its palette/scroll return. Other
            // special-object IDs call damage without that state01 publication.
            if (_activeTransformation == 0 && !_companionRideControlled && !_world.LinkDisabled)
                SetNativePushAnimationOverride(0x80);
            if (_world.NativePaletteChanging || _world.ScreenScrolling && !_companionRideControlled)
                return true; // native handler returns before damage, input and parents.
        }

        if (_pendingContactDamageRaw != 0)
        {
            int raw = RingEffects.ModifyIncomingDamageRaw(_inventory, _pendingContactDamageRaw);
            _pendingContactDamageRaw = 0; // linkApplyDamage clears before arithmetic/death/potion.
            ApplyRawDamage(raw);
        }
        // linkApplyDamage uses the live var2a signal, even for harmless
        // shield recoil. A palette/scroll update may have already cleared it.
        if (_nativeContactSignal)
            _enemyKnockbackFrames = RingEffects.KnockbackFrames(_inventory, (int)_enemyKnockbackFrames);
        return false;
    }

	public bool ApplyDamage(int quarters)
	{
		return ApplyDamage(quarters, RingDamageSource.Generic);
	}

	internal bool ApplyDamage(int quarters, RingDamageSource source)
	{
		int raw = RingEffects.IncomingDamageRaw(_inventory, quarters, source);
		return ApplyRawDamage(raw);
	}

	private bool ApplyRawDamage(int raw)
	{
		if (raw == 0 || _inventory.HealthQuarters == 0) return false;
		_damageAccumulator = (_damageAccumulator + raw) & 0xff;
		int damage = 0;
		if ((_damageAccumulator & 0x80) != 0)
		{
			damage = (0x100 - _damageAccumulator + 1) / 2;
			_damageAccumulator = (_damageAccumulator + damage * 2) & 0xff;
		}
		bool hadPotion = _inventory.HasTreasure(TreasureId.Potion);
		ApplyUnmodifiedDamage(damage);
		if (_inventory.HealthQuarters == 0) _damageAccumulator = 0;
		else if (hadPotion && !_inventory.HasTreasure(TreasureId.Potion)) _damageAccumulator = 1;
		// a half-quarter hit can leave displayed health unchanged and still
		// trigger sound, invincibility and knockback in the collision caller.
		return true;
	}

	private bool ApplyUnmodifiedDamage(int quarters)
	{
		bool applied = quarters > 0 && _inventory.ApplyDamage(quarters);
		if (applied && _inventory.HealthQuarters == 0)
			_deathPending = true;
		return applied;
	}

	public bool ApplyEnemyContactDamage(Vector2 sourcePosition, int quarters) =>
		ApplyEnemyContactDamage(
			sourcePosition, quarters, RingDamageSource.Generic);

    // bank0.objectCheckCollidedWithLink, with the original optional
    // not-dead/not-grabbing and height gates. Unlike the script command,
    // this predicate does not change invincibility or knockback.
    internal bool NativeInteractionOverlaps(Rect2 bounds, int actorZ, bool ignoreHeight)
    {
        var memory = _inventory.RuntimeState;
        if (!ignoreHeight && ((memory.ReadField("wLinkGrabState") & 0xbe) != 0 ||
            memory.ReadField("wLinkDeathTrigger") != 0 ||
            !RoomEntityManager.ObjectCollisionZOverlaps(EnemyContactZ, actorZ, 7))) return false;
        return NativeActiveLinkOverlaps(bounds);
    }

    // bank0.objectCheckCollidedWithLink reads the active D0/D1 object's
    // own Z and collision radii, even when the displayed rider is offset.
    internal bool NativeActiveLinkOverlaps(Rect2 bounds, int? actorZ = null)
    {
        var memory = _inventory.RuntimeState;
        bool mounted = CompanionRuntimeState.ControlsLink(memory);
        int linkZ = mounted ? unchecked((sbyte)memory.ReadWramByte(0xd10f)) : unchecked((sbyte)ObjectZHigh);
        if (actorZ is int z && !RoomEntityManager.ObjectCollisionZOverlaps(linkZ, z, 7)) return false;
        if (mounted)
        {
            var radii = CompanionRuntimeState.ReadCollisionRadii(memory);
            return RoomEntityManager.ObjectCollisionXYOverlaps(bounds,
                new Rect2(EnemyContactPosition - radii, radii * 2));
        }
        return EnemyCollisionOverlaps(EnemyContactPosition, bounds, NativeLinkCollisionRadii);
    }

    internal bool CheckScriptCollisionIgnoringHeight(Rect2 bounds)
    {
        var memory = _inventory.RuntimeState;
        bool mounted = CompanionRuntimeState.ControlsLink(memory);
        // Native scripts read w1Link.yh/xh, not the projected screen position.
        // During scrolling the two coordinates intentionally differ.
        var position = mounted ? CompanionRuntimeState.Read(memory).Position : PrecisePosition;
        if (!EnemyCollisionOverlaps(position, bounds)) return false;

        ApplyNativeScriptProtection();
        return true;
    }

    // scripting.s:func_0c_4177 is shared by checkabutton, disablemenu and
    // script collision checks. It writes through the actual active Link object.
    internal void ApplyNativeScriptProtection()
    {
        var memory = _inventory.RuntimeState;
        const byte protection = 0x80;
        if (CompanionRuntimeState.ControlsLink(memory))
        {
            memory.SetWramByte(CompanionRuntimeState.InvincibilityCounter, protection);
            memory.SetWramByte(CompanionRuntimeState.KnockbackCounter, 0);
        }
        else ApplyInteractionInvincibility(protection);
    }

	internal void ApplyInteractionInvincibility(int frames)
	{
		_enemyInvincibilityFrames = -frames;
		RecordTasProtectionWriter(-frames);
		_enemyKnockbackFrames = 0;
	}

    // LINKDMG_1c publishes the contact signal and angle without changing
    // damage, invincibility, knockback duration, animation or sound.
    internal void PublishNativeHarmlessContact(Vector2 sourcePosition, int? nativeContactMask = null)
    {
        int angle = OracleObjectMovement.Shared.RelativeAngle(sourcePosition, EnemyContactPosition);
        if (_companionRideControlled || _minecartRideControlled)
        {
            var memory = _inventory.RuntimeState;
            AccumulateCompanionContactMask(nativeContactMask);
            memory.SetWramByte(CompanionRuntimeState.KnockbackAngle, (byte)angle);
            return;
        }
        PublishNativeContactMask(nativeContactMask);
        _enemyKnockbackAngle = angle;
    }

    // collisionEffect01..04 select the same imported LINKDMG rows in both games.
    internal bool ApplyNativeLinkContactEffect(Vector2 origin, int quarters, int effect, bool allowZeroDamage = false, int? nativeContactMask = null)
    {
        if (effect is < CollisionEffect.DamageLinkLowKnockback or > CollisionEffect.DamageLinkNoKnockback)
            throw new ArgumentOutOfRangeException(nameof(effect));
        var profile = CommonEnemyBehavior.Shared.LinkContactDamageProfiles[effect - CollisionEffect.DamageLinkLowKnockback];
        return ApplyEnemyContactDamage(origin, quarters, RingDamageSource.Generic,
            profile.First, profile.Second, allowZeroDamage, nativeContactMask);
    }

	internal bool ApplyEnemyContactDamage(
		Vector2 sourcePosition,
		int quarters,
		RingDamageSource source,
		int invincibilityFrames = EnemyInvincibilityFrames,
		int knockbackFrames = EnemyKnockbackFrames,
		bool allowZeroDamage = false,
        int? nativeContactMask = null)
	{
		// the native collision caller has already checked target XY/Z.
		// Ordinary Feather air does not disable Link's collision flag.
		if (!PatchCollisionsEnabled ||
			IsDying || _enemyInvincibilityFrames != 0.0f ||
			_enemyKnockbackFrames > 0.0f || quarters < 0 || quarters == 0 && !allowZeroDamage)
			return false;
		// collisionEffects.s retains all five angle bits, including oblique recoil.
		int angle = OracleObjectMovement.Shared.RelativeAngle(sourcePosition, EnemyContactPosition);
		if (source == RingDamageSource.OwnBomb)
		{
			// bombs.s explicitly calls linkApplyDamage during the item pass.
			if (quarters != 0 && !ApplyDamage(quarters, source)) return false;
			// The bomb writes var2a=$01 before linkApplyDamage, retaining it
			// through the remaining item/collision pass.
			PublishNativeContactMask(1);
		}
		else
		{
			if (_minecartRideControlled)
			{
				// @checkHitLink writes the active D1 object. The minecart branch
				// of func_410d copies only coordinates, not its hit back to Link.
				_world.PlaySound(SoundId.SndDamageLink);
				WriteCompanionContact(-2 * quarters, true, invincibilityFrames, angle, knockbackFrames, nativeContactMask, accumulateContact: true);
				return true;
			}
			int raw = RingEffects.ContactDamageRaw(_inventory, quarters, source);
			if (quarters != 0 && raw == 0) return false;
			_world.PlaySound(SoundId.SndDamageLink);
			if (_companionRideControlled)
			{
				// @checkHitLink targets wLinkObjectIndex ($d1), not the rider.
				WriteCompanionContact(raw, true, invincibilityFrames, angle, knockbackFrames, nativeContactMask, accumulateContact: true);
				return true;
			}
			_pendingContactDamageRaw = raw;
			PublishNativeContactMask(nativeContactMask);
		}

		_enemyInvincibilityFrames = invincibilityFrames;
		RecordTasProtectionWriter(invincibilityFrames);
		_enemyKnockbackFrames = source == RingDamageSource.OwnBomb
			? RingEffects.KnockbackFrames(_inventory, knockbackFrames) : knockbackFrames;
		_enemyKnockbackAngle = angle;
		_walking = false;

		if (source == RingDamageSource.OwnBomb)
			InterruptCarriedItems(discard: false);
		QueueRedraw();
		return true;
	}

	/// <summary>
	/// SHIELD_BUMP applies LINKDMG_$10/$14 recoil and negative invincibility without health loss or flashing.
	/// Steadfast still applies.
	/// </summary>
	internal void ApplyShieldCollisionRecoil(
		Vector2 sourcePosition,
		int invincibilityFrames,
		int knockbackFrames, int? nativeContactMask = null)
	{
		if (!CanAcceptShieldCollision)
		{
			throw new InvalidOperationException(
				"Link accepted shield recoil while collision-disabled.");
		}
		// the shield branch of enemyCheckCollisions supplies wShieldY/X to
		// @handleCollision. Recoil is directed toward that contact point,
		// whose one-pixel sideways offset can change the quantized angle.
		ApplyCollisionRecoil(sourcePosition, invincibilityFrames, knockbackFrames,ShieldCollisionBounds.GetCenter(), nativeContactMask);
	}

    internal void ApplyMedusaBeamShieldRecoil(int angle)
    { _enemyKnockbackAngle=angle; _enemyKnockbackFrames=0x18; }

	internal void SetNativeContactRecoilCounters(int counter, int? angle = null)
	{
		if (angle.HasValue) _enemyKnockbackAngle = angle.Value;
		_enemyInvincibilityFrames = counter;
		RecordTasProtectionWriter(counter);
		_enemyKnockbackFrames = counter;
	}

	internal bool TryApplyHarmlessContactRecoil(Vector2 sourcePosition, int invincibilityFrames = 0x0f, int knockbackFrames = 0x13,
        int? nativeContactMask = null)
	{
		if (!PatchCollisionsEnabled || IsDying ||
			_enemyInvincibilityFrames != 0 || _enemyKnockbackFrames != 0) return false;
		ApplyCollisionRecoil(sourcePosition, invincibilityFrames, knockbackFrames, nativeContactMask: nativeContactMask);
		return true;
	}

	private void ApplyCollisionRecoil(Vector2 sourcePosition, int invincibilityFrames, int knockbackFrames,Vector2? collisionTarget=null, int? nativeContactMask = null)
	{
		if (invincibilityFrames < 0)
			throw new ArgumentOutOfRangeException(nameof(invincibilityFrames));
		if (knockbackFrames <= 0)
			throw new ArgumentOutOfRangeException(nameof(knockbackFrames));

		_enemyInvincibilityFrames = -invincibilityFrames;
		RecordTasProtectionWriter(-invincibilityFrames);
		_enemyKnockbackFrames = knockbackFrames;
		PublishNativeContactMask(nativeContactMask);
		int angle = OracleObjectMovement.Shared.RelativeAngle(
			sourcePosition,
			collisionTarget??Position);
		_enemyKnockbackAngle = angle;
		_walking = false;

		QueueRedraw();
	}

	/// <summary>Maple writes recoil directly, bypassing damage, invincibility and Steadfast.</summary>
	internal bool ApplyMapleKnockback(Vector2 sourcePosition)
	{
		if (_braceletLiftCollisionsDisabled || IsDying)
			return false;

		int angle = sourcePosition == Position
			? ((OracleObjectMovement.Shared.RelativeAngle(
				Vector2.Zero, -(Vector2)FacingVector)) & ObjectAngle.CardinalMask)
			: (OracleObjectMovement.Shared.RelativeAngle(
				sourcePosition, Position) & ObjectAngle.CardinalMask);
		_enemyKnockbackFrames = 0x18;
		_enemyKnockbackAngle = angle;
		_walking = false;

		InterruptCarriedItems(discard: false);
		ClearShieldParent();
		CancelSwordAttack();
		CancelShovelAction();
		QueueRedraw();
		return true;
	}

	// The native child owns the pending recoil until itemTransferKnockbackToLink
	// consumes its counter. A retained angle with zero counter has no effect.
	internal int NativeSwordPendingRecoilCounter => _pendingSwordKnockbackFrames;
	internal int? NativeSwordPendingRecoilAngle => _pendingSwordKnockbackFrames != 0 ? _pendingSwordKnockbackAngle : null;

	/// <summary>COLLISIONEFFECT_$15-$17 stores recoil on ITEM_SWORD for transfer after Link's next physics step.</summary>
	internal void QueueSwordCollisionKnockback(
		Vector2 sourcePosition,
		int frames)
	{
		if (frames <= 0)
			return;

		_pendingSwordKnockbackFrames = frames;
		int angle = OracleObjectMovement.Shared.RelativeAngle(
			sourcePosition,
			Position);
		_pendingSwordKnockbackAngle = angle;
	}

	internal void TransferSwordCollisionKnockback()
	{
		if (_pendingSwordKnockbackFrames == 0)
			return;

		int frames = _pendingSwordKnockbackFrames;
		int angle = _pendingSwordKnockbackAngle;
		_pendingSwordKnockbackFrames = 0;
		_pendingSwordKnockbackAngle = 0;
		TransferItemKnockback(frames, angle);
	}

	internal void TransferItemKnockback(int frames, int angle)
	{
		// itemTransferKnockbackToLink preserves a longer live counter but
		// always replaces Link's knockback angle.
		if (frames >= _enemyKnockbackFrames)
			_enemyKnockbackFrames = frames;
		_enemyKnockbackAngle = angle;
	}

	private void AdvanceKnockbackAfterItemParents(
		double delta, bool recoilItemImmobilized, Vector2 recoilMovementStart)
	{
		float frameDelta = (float)delta * FixedUpdateClock.UpdatesPerSecond;
		// the raft already decremented Link's counter and moved itself at
		// SPEED_100. Link still runs his own SPEED_140 recoil here; func_410d
		// replaces his position only after items/interactions have read it.
		// Preserve that second decrement and the phase-local scratch writes.
		if (_world.SideScrolling)
		{
			int decrement = _sideScrollAirborne ? 2 : 1;
			float nextCounter = _enemyKnockbackFrames - decrement;
			if (nextCounter >= 0.0f)
			{
				_enemyKnockbackFrames = nextCounter;
				// linkAdjustGivenAngleInSidescrollingArea writes the horizontal angle back.
				_enemyKnockbackAngle = SideScrollHorizontalAngle(_enemyKnockbackAngle);
				ApplySideScrollVelocity(
					_world.SideScrollParameters.KnockbackSpeed,
					_enemyKnockbackAngle,
					allowWallSlide: false);
			}
			else
			{
				_enemyKnockbackFrames = 0.0f;
			}

			Vector2 sideInput = Input.GetVector(
				"move_left", "move_right", "move_up", "move_down");
			if (_world.MovementDisabled)
				sideInput = Vector2.Zero;
			_lastMovementInput = sideInput;
			UpdateSideScrollMovement(
				delta,
				sideInput,
				// linkState01_sidescroll applies recoil first, then
				// state 2 still swims unless wLinkImmobilized is set.
				movementAllowed: _sideScrollAirborne || SideScrollSwimming ||
					_enemyKnockbackFrames == 0 && !recoilItemImmobilized &&
					!IsUsingBoomerang && (!IsUsingItem || SwordAllowsMovement));
		}
		else
		{
			// linkUpdateKnockback calls the native collision helper,
			// including tile-edge adjustment and its scratch writes.
			AdvanceTopDownKnockback(delta);
			// linkState01@notInAir reaches func_5631 while recoil remains.
			// On ice that actual source tail changes the retained movement
			// angle to recoil's angle, leaving its previous speed alone.
			if (!_topDownAirborne && _enemyKnockbackFrames > 0 && UsesTopDownIcePhysics)
				_topDownMovementAngle = _enemyKnockbackAngle;
			if (_topDownAirborne)
			{
				// linkState01 always runs linkUpdateInAir after recoil.
				// Retained jump momentum adds its own planar step, and
				// landing resumes ground input only after recoil clears.
				Position = OracleObjectMath.ToPixelPosition(_precisePosition);
				UpdateTopDownAirMovement(delta, _lastMovementInput,
					!recoilItemImmobilized && !IsUsingBoomerang && (!IsUsingItem || SwordAllowsMovement),
					recoilMovementStart);
				return;
			}
		}
		// linkUpdateKnockback still moves at counter zero. The normal
		// handler then resumes grounded movement in this same update;
		// checkUseItems and the adjacent-wall probe have already run;
		// both displacements consume the same native wall publication.
		if (!_world.SideScrolling && !_topDownAirborne && !TopDownSwimming &&
			_enemyKnockbackFrames == 0 &&
			!recoilItemImmobilized)
		{
			AdvanceMovementAfterItemParents(delta, _lastMovementInput, recoilMovementStart, retainAdjacentWalls: true);
			return;
		}
		_walking = false;
		Position = OracleObjectMath.ToPixelPosition(_precisePosition);
		if (_world.SideScrolling && !_world.CheckTileWarp(this))
			_world.CheckRoomExit(this);
		else if (!_world.SideScrolling && !_topDownAirborne)
			// linkUpdateKnockback returns from Link's handler, not from
			// cutscene01: func_60e9 still runs after the object passes.
			_world.CheckTileWarp(this);
		QueueRedraw();
	}

	private void AdvanceTopDownKnockback(double delta)
	{
		float frameDelta = (float)delta * FixedUpdateClock.UpdatesPerSecond;
		float nextCounter = _enemyKnockbackFrames - (_topDownAirborne ? 2 : 1) * frameDelta;
		// a borrow clears recoil without another step; zero still moves.
		if (nextCounter >= 0)
			_precisePosition += _world.ResolveNativeMovement(_precisePosition,0x32,
				_enemyKnockbackAngle,allowWallSlide:true,adjacentWalls:NativeAdjacentWalls) * frameDelta;
		_enemyKnockbackFrames = Mathf.Max(0,nextCounter);
	}

	internal void ResetEnemyInvincibility()
	{
		_enemyInvincibilityFrames = 0.0f;
	}

	internal void ResetLinkInvincibility()
	{
		// resetLinkInvincibility clears the whole collision/damage/recoil
		// block. The portal's IPlayerRestriction owns collision eligibility.
		PublishNativeLinkCollisionType(0);
		if (NativeLinkOamPublished)
			_inventory.RuntimeState.SetWramByte(0xd01c, _inventory.RuntimeState.ReadWramByte(0xd01b));
		ClearInteractionKnockback(clearInvincibility: true);
		ClearContactDamage();
		_enemyKnockbackAngle = 0;
		_pendingSwordKnockbackFrames = 0;
		_pendingSwordKnockbackAngle = 0;
	}
}
