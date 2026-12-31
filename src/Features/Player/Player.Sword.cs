namespace Oracles;

public partial class Player
{
	private (int Direction, bool Poke)? _pendingSwordTileHit;
	private bool _swordChildAllocated;
	private byte _nativeSwordFlashCounter;
	private byte _nativeSwordChildOamFlags;
	private int? _nativeSwordPokeChildState;
	private bool _nativeSwordDamagePublished;
	// Child var31 retains the level's ordinary base. var3a is the
	// actual damage source consumed by itemCalculateSwordDamage.
	private int _nativeSwordLevelDamage, _nativeSwordBaseDamage;
	internal int? NativeSwordChildBaseDamage => _swordChildAllocated && !_swordChildInitializationPending
		? unchecked((byte)-_nativeSwordBaseDamage) : null;
	internal int? NativeSwordChildLevelDamage => _swordChildAllocated && !_swordChildInitializationPending
		? unchecked((byte)-_nativeSwordLevelDamage) : null;

	private void RefreshSwordContactDamage()
	{
		_currentSwordDamage = _nativeSwordParentDoubleEdged
			? _nativeSwordBaseDamage + 8
			: RingEffects.SwordDamageFromBase(_inventory, _nativeSwordBaseDamage);
	}
	private byte _nativeSwordParentSubid, _nativeSwordChildVisibleFlags, _nativeSwordParentEnabled;
	private bool _nativeSwordParentDoubleEdged;
	private NativeItemChildPose _nativeSwordChildBirthPose;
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
	internal int? NativeSwordParentSubid => NativeSwordParentState.HasValue ? _nativeSwordParentSubid : null;
	// state6 initializes the charge counter; state2 decrements it and the
	// charged/poke states retain that byte, including the unsigned underflow.
	internal int? NativeSwordParentCounter1 => _swordState is SwordActionState.Held or SwordActionState.Charged or SwordActionState.Poke
		? unchecked((byte)_swordChargeCounter) : null;
	internal int NativeSwordChildVisibleFlags => _nativeSwordChildVisibleFlags;
	internal int NativeSwordChildOamFlags => _nativeSwordChildOamFlags;
	internal int? NativeSwordChildFlashCounter => _swordChildAllocated && NativeSwordChildState == 3
		? _nativeSwordFlashCounter : null;
	internal int NativeSwordChildDirection => _nativeSwordChildBirthPose.Direction;
	internal int NativeSwordChildAngle => unchecked((byte)_nativeSwordChildBirthPose.Angle);
	// Item.damage is the signed contact-damage byte selected by the post pass.
	// The actual combat magnitude is authoritative, not the level's base table.
	internal int? NativeSwordChildDamage => _swordChildAllocated && _nativeSwordDamagePublished
		? unchecked((byte)-_currentSwordDamage) : null;
	internal (int Index, SwordArc Geometry)? NativeSwordContactArc
	{
		get
		{
			// ITEM post always updates collision geometry and position, even
			// when swordParent temporarily clears collisionType during a poke.
			// GetSwordHitbox remains disabled independently.
			if (!_swordChildAllocated || !_nativeSwordDamagePublished || !IsAttacking) return null;
			int index = GetSwordArcIndex();
			return (index, _linkItems.SwordArc(index));
		}
	}
	internal int? NativeSwordChildState => !_swordChildAllocated ? null : _swordChildInitializationPending ? 0 :
		_swordState == SwordActionState.Poke
			? _swordPokeReturnsToHeld && _swordStateFrame >= _linkItems.Constants.SwordPokeFrames ? 1 : _nativeSwordPokeChildState
			: NativeSwordParentState;
	// Actual retained ITEM.collisionType. The parent and child handlers
	// write on different visits; a frozen child does not adopt its new state.
	internal int NativeSwordChildCollisionType { get; private set; }
	private int NativeLevelSwordCollisionType => 0x80 | SwordCollision.Type(SwordActionState.Swing, _inventory.SwordLevel);
	internal void AdvanceNativeSwordCollisionType(bool itemPassFrozen)
	{
		if (!_swordChildAllocated || _swordChildInitializationPending || itemPassFrozen) return;
		if (_swordState == SwordActionState.Spin)
			NativeSwordChildCollisionType = 0x80 | ItemCollisionType.SwordSpin;
		// sword.s @state3 increments ITEM.counter1 on the admitted child
		// visit, not on the parent charge-state clock. Both palette selection
		// and slot capture consume this actual timer.
		if (NativeSwordChildState == 3)
		{
			_nativeSwordFlashCounter = unchecked((byte)(_nativeSwordFlashCounter + 1));
			_nativeSwordChildOamFlags = (_nativeSwordFlashCounter & 4) == 0 ? (byte)0x0d : (byte)8;
		}
		else if (NativeSwordChildState is 1 or 4 or 6)
			_nativeSwordChildOamFlags = 8; // itemData $05 and sword.s state1/state4/state6
	}
	internal int? NativeSwordParentEnabled => NativeSwordParentState.HasValue ? _nativeSwordParentEnabled : null;
	internal int? NativeSwordParentDamageModifier => NativeSwordParentState.HasValue
		? (_nativeSwordParentDoubleEdged ? 0xf8 : 0) : null;

	private void InitializeNativeSwordParent(bool forced = false)
	{
		// initializeParentItem uses the imported allocation priority; state0
		// raises bit7. Forced state08 starts with $f1 instead.
		_nativeSwordParentEnabled = forced ? (byte)0xf1 : (byte)(_parentItemUsage.Item(ItemId.Sword).Enabled | 0x80);
		_nativeSwordParentDoubleEdged = !forced && _inventory.HealthQuarters >= 5 && _inventory.IsRingActive(RingId.DoubleEdged);
		int mode = _swordUnderwaterAnimation ? 0x2d : _swordMinecartAnimation ? 0x26 : 0x22;
		LinkNativeAnimationDatabase.For(AssetRoot).Set(_inventory.RuntimeState, mode, 0xd2);
	}

	private int AdvanceNativeSwordParentAnimation()
	{
		var memory = _inventory.RuntimeState;
		LinkNativeAnimationDatabase.For(AssetRoot).Animate(memory, 0xd2);
		return memory.ReadWramByte(0xd221);
	}

	internal bool NativeItemUnderwater => _inventory.RuntimeState.Game == OracleGame.Ages &&
		(_world.Underwater || _world.SideScrolling && HasMermaidSuit &&
			(_world.SideScrollActiveTiles.ActiveType & SideScrollTileType.Water) != 0);

	private void SetNativeSwordParentAnimation(int mode) =>
		LinkNativeAnimationDatabase.For(AssetRoot).Set(_inventory.RuntimeState, mode, 0xd2);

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
		if (_swordChildAllocated && !_swordChildInitializationPending)
		{
			// itemCode05Post calculates the contact byte on every visit
			// using the retained child base and live ring/parent modifier.
			RefreshSwordContactDamage();
			_nativeSwordDamagePublished = true;
		}
		// items/postUpdate.s:updateSwingableItemAnimation consumes bit6
		// on the live parent after all object handlers, including a frozen
		// sword child. The queued geometry below already owns the tile hit.
		var memory = _inventory.RuntimeState;
		if (_swordChildAllocated && NativeSwordParentState.HasValue &&
			memory.ReadWramByte(0xd201) == ItemId.Sword)
			memory.SetWramByte(0xd221, (byte)(memory.ReadWramByte(0xd221) & ~0x40));
		if (_pendingSwordTileHit is not { } hit) return;
		_pendingSwordTileHit = null;
		_world.ApplySwordTileHit(this, hit.Direction, hit.Poke);
	}

	public Rect2 GetSwordHitbox()
	{
		if (!IsAttacking || _swordState == SwordActionState.Poke && !_swordPokeCollisionEnabled)
			return new Rect2(Position, Vector2.Zero);
		var arc = _linkItems.SwordArc(GetSwordArcIndex());
		Vector2 center = SwordContactCenter(arc);
		return new Rect2(center - new Vector2(arc.RadiusX, arc.RadiusY),
			new Vector2(arc.RadiusX * 2, arc.RadiusY * 2));
	}

	// itemSetPositionInSwordArc overwrites only the high position bytes.
	// Use the original logical contact center for gameplay as well as the
	// physical-slot view, including the actual Ages raised-floor owner.
	private Vector2 SwordContactCenter(SwordArc arc)
	{
		var center = NativeLinkObjectPose.Capture(this).WithItemOffset(this, new(arc.OffsetX, arc.OffsetY));
		return new((int)center.X & 255, (int)center.Y & 255);
	}

	internal (int X, int Y, int Z)? NativeSwordContactPosition
	{
		get
		{
			if (NativeSwordContactArc is not { } arc) return null;
			var center = SwordContactCenter(arc.Geometry);
			var birth = OracleObjectPosition.FromPixels(_nativeSwordChildBirthPose.Position);
			return (((int)center.X << 8) | (birth.XFixed & 255),
				((int)center.Y << 8) | (birth.YFixed & 255),
				unchecked((short)((MeleeItemZ << 8) | (_nativeSwordChildBirthPose.ZFixed & 255))));
		}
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
		if (NativeSwordParentState.HasValue && !SwordCanRestart)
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
		InitializeNativeSwordParent();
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
		_nativeSwordFlashCounter = 0;
		_nativeSwordDamagePublished = false;
		NativeWeaponSlot.PublishParentRelation(_inventory.RuntimeState);
		_nativeSwordParentSubid = 0;
		_nativeSwordChildVisibleFlags = 0;
		_nativeSwordChildOamFlags = 0;
		NativeSwordChildCollisionType = 0;
		// itemCreateChildWithID copies the live Link direction/angle at birth.
		// itemCode05Post changes high XYZ, not those two retained registers.
		_nativeSwordChildBirthPose = CaptureNativeItemChildPose();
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
		// sword.s state zero ends in objectSetVisible82.
		_nativeSwordChildVisibleFlags = 0x82;
		_nativeSwordChildOamFlags = 8; // itemData $05 loads common bank1, palette0.
		NativeSwordChildCollisionType = NativeLevelSwordCollisionType;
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
		_nativeSwordLevelDamage = RingEffects.BaseSwordDamage(_inventory.SwordLevel);
		_nativeSwordBaseDamage = _inventory.IsRingActive(RingId.Whimsical)
			? whimsicalRoll == 0 ? 12 : 1
			: _nativeSwordLevelDamage;
		RefreshSwordContactDamage();
		// the forced sword parent skips setting its Double-Edged contact byte.
		_doubleEdgedDamagePending = !_forcedSwordParentInitializing &&
			_inventory.IsRingActive(RingId.DoubleEdged) &&
			_inventory.HealthQuarters >= 5;
		QueueRedraw();
	}

	private void CancelSwordAttack()
	{
		_pendingSwordTileHit = null;
		_nativeSwordParentEnabled = 0;
		_nativeSwordParentDoubleEdged = false;
		ParentItemAnimationState.Clear(_inventory.RuntimeState, 2, TreasureId.Sword);
		_swordChildInitializationPending = false;
		_swordChildAllocated = false;
		_nativeSwordFlashCounter = 0;
		_nativeSwordDamagePublished = false;
		_nativeSwordParentSubid = _nativeSwordChildVisibleFlags = _nativeSwordChildOamFlags = 0;
		NativeSwordChildCollisionType = 0;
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
		_currentSwordDamage = _nativeSwordLevelDamage = _nativeSwordBaseDamage = 0;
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
		{
			AdvanceSwordFrame(buttonHeld, movementInput);
			AdvanceNativeSwordCollisionType(itemPassFrozen: false);
		}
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
		// @checkAndRetForSwordPoke clears the real parent subtype before
		// inspecting contact or the previous wall signal.
		if (_swordState is SwordActionState.Held or SwordActionState.Charged)
			_nativeSwordParentSubid = 0;
		var previousContact = PendingSwordContact;
		PendingSwordContact = SwordContactFlags.None;
		if (previousContact != SwordContactFlags.None)
		{
			// ITEM_SWORD.var2a survives the child updates. A swung sword
			// consumes its enemy contact in swordParent state 6 at the end
			// of the swing, including the one-shot Double-Edged penalty.
			if (_swordState is SwordActionState.Swing or SwordActionState.Spin)
				// state4 also retains the live contact through the spin;
				// it never consumes it before deleting the weapon.
				PendingSwordContact = previousContact;
			else if (_swordState == SwordActionState.Poke &&
				(!_swordPokeReturnsToHeld || _swordStateFrame < _linkItems.Constants.SwordPokeFrames))
			{
				// swordParent state5 never consumes the child's contact.
				// A return-to-held poke clears it on the terminal animation
				// visit before state6; subtype zero deletes the child.
				PendingSwordContact = previousContact;
			}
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
				PendingSwordContact = previousContact;
				// Exactly $04 uses the same return-to-held poke as a wall.
				TriggerSwordPoke(returnsToHeld: previousContact == SwordContactFlags.EnemySword);
				return;
			}
		}
		switch (_swordState)
		{
			case SwordActionState.Swing:
				// swordParent state1 uses the actual imported animation marker,
				// not a guessed frame count, to lower allocation priority.
				int swingMarker = AdvanceNativeSwordParentAnimation();
				if (swingMarker != 0 && !_nativeSwordParentDoubleEdged)
					_nativeSwordParentEnabled &= 0x7f;
				if ((swingMarker & 0x80) == 0 && (swingMarker & 0x20) != 0)
					_inventory.RuntimeState.SetWramByte(0xd221, (byte)(swingMarker & ~0x20));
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
					_nativeSwordParentEnabled |= 0x80;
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
				// State6 is a later retained visit, not another animation step.
				if (!_swordPokeReturnsToHeld || _swordStateFrame < _linkItems.Constants.SwordPokeFrames)
					AdvanceNativeSwordParentAnimation();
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
						NativeSwordChildCollisionType = NativeLevelSwordCollisionType;
						PendingSwordContact = SwordContactFlags.None;
						_nativeSwordLevelDamage = RingEffects.BaseSwordDamage(_inventory.SwordLevel);
						_nativeSwordBaseDamage = _nativeSwordLevelDamage;
						RefreshSwordContactDamage();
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
				int spinMarker = AdvanceNativeSwordParentAnimation();
				if ((spinMarker & 0x80) != 0)
					_inventory.RuntimeState.SetWramByte(0xd221, (byte)(spinMarker & 0x7f));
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
		NativeSwordChildCollisionType = 0x80 | ItemCollisionType.SwordHeld;
		_swordStateFrame = 0;
		_swordChargeCounter = _linkItems.Constants.SwordChargeCounter;
		_swordPokeReturnsToHeld = false;
		// swordParent state 6 clears its Double-Edged modifier; child state 2
		// restores the level's base damage from var31, including Whimsical.
		_doubleEdgedDamagePending = false;
		_nativeSwordParentDoubleEdged = false;
		_nativeSwordBaseDamage = _nativeSwordLevelDamage;
		RefreshSwordContactDamage();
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
		NativeSwordChildCollisionType = 0x80 | ItemCollisionType.SwordHeld;
		ApplySwordCollision();
	}

	private void TriggerSwordPoke(bool returnsToHeld)
	{
		_inventory.RuntimeState.SetWramByte(0xd23f, 8);
		// @checkAndRetForSwordPoke clears child collisionType, not its
		// dispatch register. Retain the actual admitted child state until
		// parent state05's terminal visit selects child state06.
		_nativeSwordPokeChildState = NativeSwordChildState;
		_swordState = SwordActionState.Poke;
		SetNativeSwordParentAnimation(NativeItemUnderwater ? 0x2c : 0x1f);
		_swordStateFrame = 0;
		_swordPokeReturnsToHeld = returnsToHeld;
		_nativeSwordParentSubid = returnsToHeld ? (byte)1 : (byte)0;
		_swordPokeCollisionEnabled = false;
		NativeSwordChildCollisionType = 0;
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
		if (!ApplicationUpdateOwned) AdvanceNativeSwordCollisionType(itemPassFrozen: false);
		SetNativeSwordParentAnimation((NativeItemUnderwater ? 0x30 : 0x28) + (int)_facing);
		var memory = _inventory.RuntimeState;
		memory.SetWramByte(0xd221, (byte)(memory.ReadWramByte(0xd221) & ~0x40));
		_swordStateFrame = 0;
		// swordParent's spin entry doubles the retained child var3a.
		// A forced spin can start directly from Whimsical's rolled base.
		_nativeSwordBaseDamage *= 2;
		RefreshSwordContactDamage();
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
