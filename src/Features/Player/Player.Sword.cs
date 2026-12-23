namespace Oracles;

public partial class Player
{
	private (int Direction, bool Poke)? _pendingSwordTileHit;
	private bool _swordChildAllocated;
	internal bool NativeSwordChildAllocated => _swordChildAllocated;
	internal int? NativeSwordParentState => _forcedSwordParentInitializing ? 1 : _swordState switch
	{
		SwordActionState.Swing => 1,
		SwordActionState.Held => 2,
		SwordActionState.Charged => 3,
		SwordActionState.Spin => 4,
		SwordActionState.Poke => _swordPokeReturnsToHeld && _swordStateFrame >= _linkItems.Constants.SwordPokeFrames ? 6 : 5,
		_ => null
	};
	internal int? NativeSwordParentSubid => _forcedSwordParentInitializing || _swordState is SwordActionState.Swing or SwordActionState.Spin
		? 0 : _swordState == SwordActionState.Poke ? (_swordPokeReturnsToHeld ? 1 : 0) : null;
	internal int? NativeSwordChildState => !_swordChildAllocated ? null : _swordChildInitializationPending ? 0 :
		_swordState == SwordActionState.Poke
			? _swordPokeReturnsToHeld && _swordStateFrame >= _linkItems.Constants.SwordPokeFrames ? 1 : null
			: NativeSwordParentState;
	// parentItemUsage.s initializes forced spin with $f1, not the ordinary item usage byte.
	internal int? NativeSwordParentEnabled => _forcedSwordParentInitializing ? 0xf1 : null;

	private void QueueSwordTileHit(int direction, bool poke = false)
	{
		_pendingSwordTileHit = (direction, poke);
		if (!ApplicationUpdateOwned) UpdateSwordItemPost();
	}

	// items/postUpdate.s: interactions still see the previous sword probe during this pass.
	internal void UpdateSwordItemPost()
	{
		// itemCode05 transfers recoil after Link physics and before the
		// following collision scan can write another ITEM knockback.
		TransferSwordCollisionKnockback();
		if (_pendingSwordTileHit is not { } hit) return;
		_pendingSwordTileHit = null;
		_world.ApplySwordTileHit(this, hit.Direction, hit.Poke);
	}

	public Rect2 GetSwordHitbox()
	{
		if (!IsAttacking || _swordState == SwordActionState.Poke && !_swordPokeCollisionEnabled)
			return new Rect2(Position, Vector2.Zero);
		return GetSwordHitbox(Position, GetSwordArcIndex(), _linkItems);
	}

	internal static Rect2 GetSwordHitboxForValidation(Vector2 position, int arcIndex, string assetRoot) =>
		GetSwordHitbox(position, arcIndex, LinkItemDatabase.For(assetRoot));

	private static Rect2 GetSwordHitbox(Vector2 position, int arcIndex, LinkItemDatabase items)
	{
		SwordArc arc = items.SwordArc(arcIndex);
		Vector2 center = position + new Vector2(arc.OffsetX, arc.OffsetY);
		return new Rect2(
			center - new Vector2(arc.RadiusX, arc.RadiusY),
			new Vector2(arc.RadiusX * 2, arc.RadiusY * 2));
	}

	public void StartSwordAttack() => StartSwordAttack(null, Vector2.Zero);

	internal void StartSwordAttackForValidation(Vector2 facingInput) =>
		StartSwordAttack(null, facingInput);

	private void StartSwordAttack(string? buttonAction, Vector2 facingInput)
	{
		if (!_world.AdmitEquippedItem(this, TreasureId.Sword)) return;
		// ITEM_SWORD can allocate w1ParentItem2 while the Harp occupies
		// w1ParentItem5, but clearParentItemIfCantUseSword observes the
		// Harp's wcc95 bit 7 and deletes the sword before state 0 can run.
		// Preserve that instrument-specific exclusion before state 0 can
		// consume RNG, play a slash sound, or create the weapon child.
		// Satchel occupies a different parent slot and keeps its own
		// movement lock when the sword is initialized.
		if (IsUsingHarp || IsUsingBiggoron)
			return;
		// checkUseItems reserves ParentItem2 before visiting it. A higher
		// priority sword may replace an active shovel, even after a menu
		// changes its button assignment; the existing shovel child survives.
		if (!TryReplaceShovelParent(TreasureId.Sword)) return;
		if (IsAttacking && !SwordCanRestart)
			return;
		if (_world.SwordJinxed)
		{
			CancelSomaria();
			_world.PlaySound(SoundId.SndError);
			return;
		}
		CancelSomaria();
		if (facingInput.LengthSquared() > 0.01f)
			UpdateFacing(facingInput);
		_swordState = SwordActionState.Swing;
		_inventory.RuntimeState.SetField("wcc63", 0);
		NotifyParentItemAnimationStarted(TreasureId.Sword);
		// updateSpecialObjects seeds var2f bit 7 from the tileset;
		// linkState01_sidescroll also sets it for Mermaid Suit water.
		// parentItemLoadAnimationAndIncState latches mode $22/$2d here.
		_swordUnderwaterAnimation = !_raftRideControlled &&
			(_world.Underwater || _world.SideScrolling &&
				HasMermaidSuit &&
				(_world.SideScrollActiveTiles.ActiveType &
					SideScrollTileType.Water) != 0);
		_swordMinecartAnimation = _minecartRideControlled && !_swordUnderwaterAnimation;
		_swordStateFrame = 0;
		_swordChargeCounter = _linkItems.Constants.SwordChargeCounter;
		_swordFrameAccumulator = 0.0;
		ParentItemButtons.SetAction(_inventory.RuntimeState, 2, buttonAction);
		_swordPokeReturnsToHeld = false;
		_walking = false;
		_swordPokeCollisionEnabled = false;
		StartSwordChildInitialization();
		QueueRedraw();
	}

	// swordParent state0 creates the child; itemCode05 state0 runs in the item pass.
	private void StartSwordChildInitialization()
	{
        NativePunchWeapon.Clear(_inventory.RuntimeState);
		_swordChildAllocated = true;
		// swordParent state 0 clears the replaced weapon object, including its
		// contact signal. A restarted swing cannot inherit the previous hit.
		PendingSwordContact = SwordContactFlags.None;
		if (_linkPhysicsActive)
			_swordChildInitializationPending = true;
		else
			InitializeSwordChild();
	}

	private void AdvancePendingSwordChildInitialization()
	{
		if (!_swordChildInitializationPending) return;
		_swordChildInitializationPending = false;
		InitializeSwordChild();
	}

	private void InitializeSwordChild()
	{
		int sound = _linkItems.SwordSlashSound(
			_random.Next().Value & 0x07);
		_world.PlaySound(sound);
		byte whimsicalRoll = 0xff;
		if (_inventory.IsRingActive(RingId.Whimsical))
		{
			whimsicalRoll = _random.Next().Value;
			if (whimsicalRoll == 0)
				_world.PlaySound(SoundId.SndLightning);
		}
		_currentSwordDamage = RingEffects.SwordDamage(
			_inventory, _inventory.SwordLevel, whimsicalRoll);
		// the forced sword parent skips setting its Double-Edged contact byte.
		_doubleEdgedDamagePending = !_forcedSwordParentInitializing &&
			_inventory.IsRingActive(RingId.DoubleEdged) &&
			_inventory.HealthQuarters >= 5;
		QueueRedraw();
	}

	private void CancelSwordAttack()
	{
		_pendingSwordTileHit = null;
		ParentItemAnimationState.Clear(_inventory.RuntimeState, 2, TreasureId.Sword);
		_swordChildInitializationPending = false;
		_swordChildAllocated = false;
		PendingSwordContact = SwordContactFlags.None;
		_forcedSwordParentInitializing = false;
		_inventory.RuntimeState.SetField("wcc63", 0);
		bool changed = IsAttacking;
		_swordState = SwordActionState.None;
		_swordUnderwaterAnimation = false;
		_swordMinecartAnimation = false;
		_swordStateFrame = 0;
		_swordChargeCounter = 0;
		_swordFrameAccumulator = 0.0;
		_swordPokeReturnsToHeld = false;
		_currentSwordDamage = 0;
		_doubleEdgedDamagePending = false;
		_swordPokeCollisionEnabled = false;
		if (changed)
			QueueRedraw();
	}

	private bool IsSwordButtonHeld() =>
		ParentItemButtons.IsHeld(_inventory.RuntimeState, 2, Input.IsActionPressed("attack"), Input.IsActionPressed("item"));

	private void AdvanceSwordParentBeforeMovement(Vector2 input)
	{
		if (_swordUpdatedInPhysics || _world.PlayerUpdatesFrozen || _world.LinkDisabled || _world.NativePaletteChanging) return;
		AdvanceSwordJinxForItemUse();
		_swordUpdatedInPhysics = true;
		if (_world.SwordDisabled || _world.SwordJinxed)
			CancelSwordAttack();
		else if (IsAttacking && !Started(TreasureId.Sword, IsAttacking))
		{
			// checkUseItems advances existing parents before Link reads
			// wLinkImmobilized. Bit 7 of wLinkInAir skips allocation only.
			// Current child collision is published after movement; the parent
			// consumes the preceding post-object contact signal instead.
			_swordParentBeforeMovement = true;
			try { AdvanceSwordFrame(IsSwordButtonHeld(), input); }
			finally { _swordParentBeforeMovement = false; }
		}
	}

	private void AdvanceSwordJinxForItemUse()
	{
		if (_swordJinxUpdatedInPhysics || _world.IsTransitioning || _world.DialogueOpen ||
			_world.PlayerUpdatesFrozen || _world.LinkDisabled || _world.NativePaletteChanging) return;
		_swordJinxUpdatedInPhysics = true;
		_world.AdvanceSwordJinxCounter();
	}

	internal void AdvanceSwordForValidation(
		int frames,
		bool buttonHeld,
		Vector2 movementInput = default)
	{
		_lastMovementInput = movementInput;
		for (int frame = 0; frame < frames && IsAttacking; frame++)
			AdvanceSwordFrame(buttonHeld, movementInput);
		QueueRedraw();
	}

	private void AdvanceSwordFrame(bool buttonHeld, Vector2 movementInput)
	{
		// swordParent state 2 checks the button before wall/enemy signals.
		// State 3 deliberately keeps the opposite order before spin release.
		if (_swordState == SwordActionState.Held &&
			(!buttonHeld || _minecartRideControlled || _raftRideControlled))
		{
			CancelSwordAttack();
			return;
		}
		var previousContact = PendingSwordContact;
		PendingSwordContact = SwordContactFlags.None;
		if (previousContact != SwordContactFlags.None)
		{
			// ITEM_SWORD.var2a survives the child updates. A swung sword
			// consumes its enemy contact in swordParent state 6 at the end
			// of the swing, including the one-shot Double-Edged penalty.
			if (_swordState == SwordActionState.Swing)
				PendingSwordContact = previousContact;
			else if ((previousContact & SwordContactFlags.Enemy) != 0)
				ApplySwordContactRingDamage();
			if (_swordState == SwordActionState.Poke && _swordPokeReturnsToHeld &&
				_swordStateFrame >= _linkItems.Constants.SwordPokeFrames)
			{
				CancelSwordAttack();
				return;
			}
			if (_swordState is SwordActionState.Held or SwordActionState.Charged)
			{
				TriggerSwordPoke(returnsToHeld: false);
				return;
			}
		}
		switch (_swordState)
		{
			case SwordActionState.Swing:
				_swordStateFrame++;
				if (_swordStateFrame ==
					_linkItems.Constants.SwordTileHitFrame)
				{
					if (!_swordMinecartAnimation)
						QueueSwordTileHit((int)_facing * 2);
					TryCreateSwordBeamFromSwing();
				}
				if (_swordStateFrame >=
					(_swordMinecartAnimation
						? _linkItems.Constants.MinecartSwordSwingFrames
						: _linkItems.Constants.SwordSwingFrames))
				{
					// swordParent state 6 deletes the sword when Link's main
					// object is the minecart or raft. The swing is usable,
					// but cannot be held or charged during the ride.
					if (PendingSwordContact != SwordContactFlags.None || !buttonHeld || _minecartRideControlled || _raftRideControlled)
					{
						if ((PendingSwordContact & SwordContactFlags.Enemy) != 0) ApplySwordContactRingDamage();
						CancelSwordAttack();
						return;
					}
					EnterSwordHeldState();
				}
				ApplySwordCollision();
				break;

			case SwordActionState.Held:
				if (_raftRideControlled)
				{
					CancelSwordAttack();
					return;
				}
				if (ApplySwordCollision())
				{
					TriggerSwordPoke(returnsToHeld: false);
					return;
				}
				if (CheckSwordPoke(movementInput))
					return;
				if (!buttonHeld)
				{
					CancelSwordAttack();
					return;
				}
				_swordChargeCounter -= RingEffects.SwordChargeStep(_inventory);
				if (_swordChargeCounter < 0)
				{
					if (RingEffects.EnergyBeamOnCharge(_inventory))
					{
						_world.TryCreateSwordBeam(this, (int)_facing);
						TriggerEnergySwordPoke();
						break;
					}
					_swordState = SwordActionState.Charged;
					_swordStateFrame = 0;
					_world.PlaySound(SoundId.SndChargeSword);
				}
				break;

			case SwordActionState.Charged:
				if (ApplySwordCollision())
				{
					TriggerSwordPoke(returnsToHeld: false);
					return;
				}
				if (CheckSwordPoke(movementInput))
					return;
				if (!buttonHeld)
					BeginSwordSpin();
				else
					_swordStateFrame++;
				break;

			case SwordActionState.Poke:
				_swordStateFrame++;
				if (_swordStateFrame <
					// a wall poke's terminal animation update selects state
					// $06; the following parent update returns to held/deletes.
					_linkItems.Constants.SwordPokeFrames + (_swordPokeReturnsToHeld ? 1 : 0))
				{
					if (_swordPokeReturnsToHeld && _swordStateFrame == _linkItems.Constants.SwordPokeFrames)
					{
						// parent state $05 selects child state $06; the live
						// child pass reinitializes normal level collision and
						// base damage before parent state $06 runs next time.
						_swordPokeCollisionEnabled = true;
						_currentSwordDamage = RingEffects.SwordDamage(
							_inventory, _inventory.SwordLevel, 0xff, initialSwing: false);
					}
					if (_swordPokeCollisionEnabled) ApplySwordCollision();
					break;
				}
				if (_swordPokeReturnsToHeld && buttonHeld && !_raftRideControlled)
				{
					EnterSwordHeldState();
					ApplySwordCollision();
				}
				else
					CancelSwordAttack();
				break;

			case SwordActionState.Spin:
				int previousPhase = GetSpinArcPhase();
				_swordStateFrame++;
				if (_swordStateFrame >= RingEffects.SwordSpinFrames(
					_inventory, _linkItems.Constants.SwordSpinFrames,
					_linkItems.Constants.SpinPhaseStarts[^1]))
				{
					_world.ApplySwordTileHit(this, 8, swordPoke: false);
					CancelSwordAttack();
					return;
				}
				int phase = GetSpinArcPhase();
				if (phase != previousPhase)
					QueueSwordTileHit(((int)_facing * 2 + phase) & 7);
				ApplySwordCollision();
				break;
		}
		QueueRedraw();
	}

	private void EnterSwordHeldState()
	{
		_inventory.RuntimeState.SetWramByte(0xd23f, 0);
		_inventory.RuntimeState.SetField("wcc63", 1);
		_swordState = SwordActionState.Held;
		_swordStateFrame = 0;
		_swordChargeCounter = _linkItems.Constants.SwordChargeCounter;
		_swordPokeReturnsToHeld = false;
		// swordParent state 6 clears its Double-Edged modifier; child state 2
		// restores the level's base damage from var31, including Whimsical.
		_doubleEdgedDamagePending = false;
		_currentSwordDamage = RingEffects.SwordDamage(
			_inventory, _inventory.SwordLevel, 0xff, initialSwing: false);
	}

	private bool CheckSwordPoke(Vector2 movementInput)
	{
		// checkUseItems runs before this update's adjacent-wall publication.
		if (!RoomCollision.IsPushingAgainstWall(NativeAdjacentWalls, FacingVector, movementInput))
			return false;

		TriggerSwordPoke(returnsToHeld: true);
		QueueSwordTileHit((int)_facing * 2, poke: true);
		return true;
	}

	private void TriggerEnergySwordPoke()
	{
		// ENERGY_RING branches directly to @triggerSwordPoke after attempting
		// to allocate ITEM_SWORD_BEAM. It does so even when the one-beam
		// object cap prevents allocation, and does not play the charge sound.
		TriggerSwordPoke(returnsToHeld: false);
		// ENERGY_RING jumps below the normal poke's collisionType clear.
		// The child stays in state 2 with ITEMCOLLISION_SWORD_HELD ($09).
		_swordPokeCollisionEnabled = true;
		ApplySwordCollision();
	}

	private void TriggerSwordPoke(bool returnsToHeld)
	{
		_inventory.RuntimeState.SetWramByte(0xd23f, 8);
		_swordState = SwordActionState.Poke;
		_swordStateFrame = 0;
		_swordPokeReturnsToHeld = returnsToHeld;
		_swordPokeCollisionEnabled = false;
		_walking = false;
	}

	private void TryCreateSwordBeamFromSwing()
	{
		if (_inventory.SwordLevel < 2)
			return;
		int missingHealth = _inventory.MaxHealthQuarters -
			_inventory.HealthQuarters;
		if (missingHealth <=
			RingEffects.SwordBeamMaximumMissingQuarters(_inventory))
		{
			_world.TryCreateSwordBeam(this, (int)_facing);
		}
	}

	private void BeginSwordSpin()
	{
		_inventory.RuntimeState.SetWramByte(0xd23f, 0x0f);
		_inventory.RuntimeState.SetField("wcc63", 0x02);
		_swordState = SwordActionState.Spin;
		_swordStateFrame = 0;
		// sword.s state 4 doubles var3a before the post pass applies rings.
		_currentSwordDamage = RingEffects.SwordDamage(
			_inventory, _inventory.SwordLevel, 0xff, initialSwing: false, baseMultiplier: 2);
		_walking = false;
		_world.PlaySound(SoundId.SndSwordSpin);
		// swordParent.s clears animParameter bit 6 on release. The initial arc
		// retains the swing's last tile until the next animation marker.
		ApplySwordCollision();
	}

	private bool ApplySwordCollision()
	{
		if (_swordParentBeforeMovement) return false;
		Rect2 hitbox = GetSwordHitbox();
		if (hitbox.Size == Vector2.Zero ||
			!_world.ApplySwordHit(this, hitbox))
		{
			return false;
		}
		ApplySwordContactRingDamage();
		return true;
	}

	internal void QueueSwordEnemyContact(SwordContactFlags flags = SwordContactFlags.Enemy) => PendingSwordContact |= flags;

	private void ApplySwordContactRingDamage()
	{
		if (!_doubleEdgedDamagePending) return;
		// swordParent.s @enemyContact adds var3a ($f8) to w1Link.damageToApply.
		// Link consumes the byte on his next damage update, after the swing ends.
		const int doubleEdgedDamageRaw = -8;
		_pendingContactDamageRaw = unchecked((sbyte)(_pendingContactDamageRaw + doubleEdgedDamageRaw));
		_doubleEdgedDamagePending = false;
	}

	private int GetSwordPosePhase()
	{
		return _swordState switch
		{
			SwordActionState.Swing =>
				_linkItems.SwingPhase(_swordStateFrame),
			SwordActionState.Poke =>
				_swordStateFrame <
					_linkItems.Constants.SwordTileHitFrame
					? 2
					: 3,
			_ => 3
		};
	}

	private Facing GetSwordPoseFacing() => _swordState == SwordActionState.Spin
		? (Facing)((((int)_facing * 2 + GetSpinArcPhase()) & 7) >> 1)
		: _facing;

	private int GetSwordArcIndex()
	{
		if (_swordState == SwordActionState.Spin)
			return 16 + (((int)_facing * 2 + GetSpinArcPhase()) & 7);
		if (_swordState == SwordActionState.Swing && _swordMinecartAnimation)
			return (int)_facing + _linkItems.Constants.MinecartSwingArcPhases[
				_linkItems.SwingPhase(_swordStateFrame)] * 4;
		return (int)_facing + GetSwordPosePhase() * 4;
	}

	private int GetSpinArcPhase()
	{
		int phase = _linkItems.SpinPhase(_swordStateFrame);
		return phase == 8 ? 0 : phase;
	}
}
