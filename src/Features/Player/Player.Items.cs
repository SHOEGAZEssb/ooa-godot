namespace Oracles;

public partial class Player
{
	internal NativeItemChildPose CaptureNativeItemChildPose() => new(
		PrecisePosition, FacingVector, _world.SideScrolling ? _sideScrollAngle : _topDownMovementAngle, ItemCreationZFixed);

	private bool Started(int id, bool active) => active && (_startedParentItemAnimations & (1u << id)) != 0;
	private bool Signals(int id,bool active) => active && _linkItems.ParentAnimationSignalsItemUse(id);
	internal void NotifyParentItemAnimationStarted(int id, int slot = 2)
	{
		ParentItemAnimationState.Begin(_inventory.RuntimeState, slot, id, _linkItems.ParentAnimationPriority(id));
		if (_linkItems.ParentAnimationSignalsItemUse(id))
			_startedParentItemAnimations |= 1u << id;
	}

	// Native updateLinkInvincibilityCounter runs after the Link handler.
	internal void AdvanceLinkInvincibilityCounter(double delta = FixedUpdateClock.UpdateDelta)
	{
		if (_enemyInvincibilityFrames == 0.0f) return;
		float frameDelta = (float)delta * FixedUpdateClock.UpdatesPerSecond;
		bool flashes = _enemyInvincibilityFrames > 0.0f;
		_enemyInvincibilityFrames = flashes
			? Mathf.Max(0.0f, _enemyInvincibilityFrames - frameDelta)
			: Mathf.Min(0.0f, _enemyInvincibilityFrames + frameDelta);
		// The native helper writes actual OAM flags only for nonzero
		// invincibility, after Link dispatch. The final countdown visit
		// restores the backup even when the frame bit would flash red.
		if (NativeLinkOamPublished)
		{
			var memory = _inventory.RuntimeState;
			memory.SetWramByte(0xd01c, flashes && _enemyInvincibilityFrames > 0 && (_world.FrameCounter & 4) == 0
				? (byte)0x0d : memory.ReadWramByte(0xd01b));
		}
		QueueRedraw();
	}

	private void AdvanceItems(double delta, bool swordInitialized = false)
	{
		if (GaleActive) return;
		AdvanceLinkInvincibilityCounter(delta);

		// updateItems always admits state-zero children, even while the
		// pickup's object mask freezes the ordinary Link/item-parent pass.
		if (_forcedSwordParentInitializing) AdvancePendingSwordChildInitialization();

		if (ElectricShockActive) return;
		// updateLinkInvincibilityCounter is outside Link's $81 state gate;
		// item parents below it remain frozen without being cancelled.
		if (_world.PlayerUpdatesFrozen || _world.LinkDisabled) return;

		if (_enemyGrabUpdated || _collapseUpdated || EnemyGrabActive || WallmasterGrabActive || CollapsedActive)
		{
			return;
		}

		if (IsDying)
			return;

		// updateItems skips initialized items while wScrollMode is $08. Room
		// ordinary warps cancel the sword in BeginRoomWarpTransition;
		// cutscene05 retains the parent and child until the full reload.
		if (_world.IsTransitioning)
			return;

		if (_getItemStatePhase >= 2 || _forcedRespawnPhase == 2 || _squishAnimation is not null ||
			RespawnWaiting || RespawnRecovering)
		{
			// Link's forced state owns the parent pass. Physical item children
			// still run later, after a native held-item drop.
			return;
		}

		if (_nativeForcedMovementSelected || SpringLaunchActive || BackgroundScrollActive || _forcedState08Phase != 0)
		{
			// these forced states skip checkUseItems. Existing ITEM children
			// still advance; a consumed walk request retains its parents until
			// state0b initialization on the following Link update.
			return;
		}

		if (!ApplicationUpdateOwned) TransferSwordCollisionKnockback();
		AdvancePendingSwordChildInitialization();

		bool itemParentsFrozen = _world.DialogueOpen || _world.NativePaletteChanging || _world.RoomExitPending || _ledgeUpdatedInPhysics || _ringUpdatedInPhysics;
		if (!itemParentsFrozen && _world.SwordDisabled)
		{
			// clearParentItemIfCantUseSword belongs to sword parents.
			// wccd8 blocks new item allocation; an existing shovel continues.
			CancelSwordAttack();
		}

		if (_drowning || _fallingInHole || RespawnRecovering)
		{
			CancelSwordAttack();
			CancelShovelAction();
			return;
		}

		// linkState01 returns before checkUseItems during text. Initialized
		// sword parents retain their state; the unconditional child post pass
		// still publishes the existing geometry for collision resolution.
		if (IsAttacking && (swordInitialized || itemParentsFrozen || _swordUpdatedInPhysics)) ApplySwordCollision();
		if (IsAttacking && !_swordUpdatedInPhysics && !swordInitialized && !itemParentsFrozen)
		{
			_swordFrameAccumulator += delta * FixedUpdateClock.UpdatesPerSecond;
			while (_swordFrameAccumulator + 0.000001 >= 1.0 && IsAttacking)
			{
				_swordFrameAccumulator -= 1.0;
				AdvanceSwordFrame(IsSwordButtonHeld(), _lastMovementInput);
			}
			QueueRedraw();
		}
		if (!itemParentsFrozen && !_lowerParentsUpdatedInPhysics)
			AdvanceLowerItemParents(delta);
	}

	private void AdvanceLowerItemParents(double delta)
	{
		// ITEM_PUNCH is a slot-2 parent. Its terminal visit must retire
		// before Link samples movement, like the other lower item parents.
		if (IsUsingPunch && !Started(TreasureId.Punch, IsUsingPunch))
		{
			_punchFrameAccumulator += delta * FixedUpdateClock.UpdatesPerSecond;
			while (_punchFrameAccumulator + 0.000001 >= 1.0 && IsUsingPunch)
			{
				_punchFrameAccumulator -= 1.0;
				AdvancePunchFrame();
			}
			QueueRedraw();
		}
		if (IsUsingShovel && !Started(TreasureId.Shovel, IsUsingShovel))
		{
			_shovelFrameAccumulator += delta * FixedUpdateClock.UpdatesPerSecond;
			while (_shovelFrameAccumulator + 0.000001 >= 1.0 && IsUsingShovel)
			{
				_shovelFrameAccumulator -= 1.0;
				AdvanceShovelFrame();
			}
			QueueRedraw();
		}
		if (_seedParent.Id != 0 && !Started(_seedParent.Id, true))
		{
			_seedParent.Accumulator += delta * FixedUpdateClock.UpdatesPerSecond;
			while (_seedParent.Accumulator + 0.000001 >= 1.0 &&
				_seedParent.Id != 0)
			{
				_seedParent.Accumulator -= 1.0;
				AdvanceSeedSatchelFrame();
			}
			QueueRedraw();
		}
	}

	private string? _featherAfterMagnet;

	private bool ProcessItemInput(ref Vector2 input, bool checkTileWarps = true)
	{
		AdvanceSwordJinxForItemUse();
		bool immobilized = ProcessItemParents(input, checkTileWarps);
		if (UsingMagnet) UpdateMagnetGloves(ref input);
		if (_featherAfterMagnet is { } button)
		{
			_featherAfterMagnet = null;
			TryStartFeatherJump(button);
		}
		if (!Started(TreasureId.Boomerang, IsUsingBoomerang) && !_world.ItemUsageDisabled &&
			!_companionRideControlled && _world.UpdateBoomerangParent(this))
			input = _lastMovementInput = Vector2.Zero;
		if(!Started(TreasureId.BiggoronSword,IsUsingBiggoron))
			_world.UpdateBiggoronParent(_world.SwordDisabled || _world.SwordJinxed || _world.Underwater ||
				_world.SideScrolling && HasMermaidSuit &&
				(_world.SideScrollActiveTiles.ActiveType&SideScrollTileType.Water)!=0);
		if (!Started(TreasureId.RodOfSeasons, IsUsingRodOfSeasons))
			UpdateRodParent();
		// ParentItem5 follows lower parents within checkUseItems, before
		// Link movement/standing animation can publish Pegasus dust cues.
		AdvanceSwordParentBeforeMovement(input);
		AdvanceLowerItemParents(_linkPhysicsDelta);
		_lowerParentsUpdatedInPhysics = true;
		if (InstrumentParentActive && !IsUsingHarp)
			StartHarpAction(_inventory.RuntimeState.ReadWramByte(0xd501) == TreasureId.Flute);
		// ParentItem5 publishes before Link can enter movement or standing animation.
		if (IsUsingHarp)
		{
			_harpFrameAccumulator += _linkPhysicsDelta * FixedUpdateClock.UpdatesPerSecond;
			while (_harpFrameAccumulator + 0.000001 >= 1.0 && IsUsingHarp)
			{
				_harpFrameAccumulator -= 1.0;
				AdvanceHarpAction();
			}
			QueueRedraw();
		}
		UpdateShieldState(Input.IsActionPressed("attack"), Input.IsActionPressed("item"));
		if (immobilized && !AdmitsUnderwaterParentMomentum && _world.PlayingInstrument == 0 && !_topDownAirborne && !_world.SideScrolling &&
			_enemyKnockbackFrames == 0 &&
			!_world.RidingObject && !_world.DialogueOpen)
		{
			// the shared lift/throw and aiming parents lock Link's coordinates, not his
			// underlying walk cursor. Native recoil takes its own animation
			// path instead of advancing WALK during a locked item visit. Other early item returns retain their
			// own animation policy.
			if (_world.BombParentActive || _world.BraceletParentActive || IsUsingPunch || IsUsingSeedShooter || IsUsingSwitchHook)
				AdvanceGroundWalkAnimation(input, movementLocked: true);
			else
				ResetLinkWalkAnimation();
		}
		return immobilized;
	}

	// bank0.clearVariousLinkVariables, used before and during the Hook
	// parent's active handler. Keep target speed/terrain mode intact.
	internal void ClearNativeLinkPlanarVelocity()
	{
		_topDownMovementAngle = _sideScrollAngle = 0xff;
		_topDownMovementSpeedRaw = _sideScrollSpeedRaw = 0;
		_topDownMovementVelocityCounter = _sideScrollVelocityCounter = 0;
		_topDownMermaidImpulseCounter = _sideScrollMermaidImpulseCounter = 0;
        // The native Hook parent just wrote physical angle=$ff and
        // speed=$00. These are known registers even when Link's own
        // movement handler is suppressed by the parent.
        _nativePlanarMotionPublished = !_world.SideScrolling;
        _nativeSideScrollMotionPublished = _world.SideScrolling;
        _nativeSwimmingMotionPublished = false;
        if (HasMermaidSuit && _world.Underwater)
        {
            _nativeMermaidImpulsePublished = !_world.SideScrolling;
            _nativeSideMermaidImpulsePublished = _world.SideScrolling;
        }
		_inventory.RuntimeState.SetWramByte(0xd036, 0);
	}

	private bool ProcessItemParents(Vector2 input, bool checkTileWarps)
	{
		_bombchuParentInitializedThisUpdate = false;
		// checkUseItems samples grab state before allocating A, then B, before any parent updates.
		// checkUseItems skips fresh allocations while wLinkInAir bit 7 is set,
		// but still advances previously active parents (ordinary Feather jumps use low bits).
		_itemAllocationBlockedThisUpdate |= (_inventory.RuntimeState.ReadField("wLinkInAir") & 0x80) != 0 ||
			NativeMovementSuppressed || _carriedObjectPose ||
			_braceletActionPose is BraceletActionPose.Pull or BraceletActionPose.PullStrain or BraceletActionPose.LiftHigh;
		bool primarySuppressed = PrimaryItemAllocationSuppressed;
		AdmitParentItem5(primarySuppressed);
		bool eligible = !_itemAllocationBlockedThisUpdate && !_world.ItemUsageDisabled && _activeTransformation == 0 &&
			!IsCarryingObject && !IsHoldingItemOneHand && !IsHoldingItemTwoHands && !IsUsingHarp;
		if (eligible && !primarySuppressed && Input.IsActionJustPressed("attack") && _inventory.EquippedA == TreasureId.Bombchus)
			ReserveBombchuParent();
		bool immobilized = ProcessOtherItemParents(input, checkTileWarps);
		if (eligible && !SecondaryItemAllocationSuppressed &&
			Input.IsActionJustPressed("item") && _inventory.EquippedB == TreasureId.Bombchus)
			ReserveBombchuParent();
		// ParentItem2 runs before the satchel in ParentItem3/4, no matter
		// which face button reserved it first. Capture the child pose now.
		InitializeSeedSatchelParent();
		InitializeBombchuParentForUpdate();
		if (!_bombchuParentInitializedThisUpdate) _world.UpdateBombchuParent();
		return immobilized;
	}

	private void InitializeBombchuParentForUpdate() =>
		_bombchuParentInitializedThisUpdate |= _world.InitializeBombchuParent(this);

	private void CollectFreeItemParents(Span<ParentItemSlotState> slots)
	{
		slots.Clear();
		if (UsingMagnet) slots[0] = new(_inventory.RuntimeState.ReadWramByte(0xd200), ItemId.MagnetGloves);
		if (IsUsingRodOfSeasons) slots[0] = new(_inventory.RuntimeState.ReadWramByte(0xd200), TreasureId.RodOfSeasons);
		if (IsUsingSeedShooter)
			slots[0] = new((byte)_parentItemUsage.Item(TreasureId.Shooter).Enabled, TreasureId.Shooter);
		if (_seedParent.Id != 0) slots[_seedParent.Slot - 2] = new((byte)_parentItemUsage.Item(_seedParent.Id).Enabled, (byte)_seedParent.Id);
		if (_pendingSeedSatchelSlot != 0)
			slots[_pendingSeedSatchelSlot - 2] = new((byte)_parentItemUsage.Item(TreasureId.SeedSatchel).Enabled, TreasureId.SeedSatchel);
		if (IsUsingBoomerang) slots[_world.BoomerangParentSlot - 2] = new(1, TreasureId.Boomerang);
		if (_world.BombchuParentAllocated) slots[_world.BombchuParentSlot - 2] = new(1, TreasureId.Bombchus);
		for (int index = 0; index < _capeParents.Length; index++)
			if (_capeParents[index].HasValue) slots[index + 1] = new(1,TreasureId.Feather);
	}

	private void ReserveBombchuParent()
	{
		Span<ParentItemSlotState> slots = stackalloc ParentItemSlotState[4];
		CollectFreeItemParents(slots);
		int slot = _parentItemUsage.ChooseSlot(TreasureId.Bombchus, slots);
		if (slot >= 0) _world.TryBeginBombchu(this, slot);
	}

	private void ReleaseReplaceableParent(bool primarySuppressed)
	{
		int parent = _world.ReleasedThrowParentItem;
		if (parent == 0 && IsUsingSeedShooter) parent = TreasureId.Shooter;
		if (parent == 0 || _itemAllocationBlockedThisUpdate || _world.ItemUsageDisabled ||
			_world.SwordDisabled || _activeTransformation != 0 || TopDownSwimming)
			return;

		Span<ParentItemSlotState> slots = stackalloc ParentItemSlotState[4];
		CollectFreeItemParents(slots);
		slots[0] = new((byte)_parentItemUsage.Item(parent).Enabled, (byte)parent);
		// checkUseItems reserves A then B before updating any old parent.
		// A replacement clears only its parent, not an independent projectile.
		if ((!primarySuppressed && AdmitsReplacement(_inventory.EquippedA, "attack", slots)) ||
			(!SecondaryItemAllocationSuppressed && AdmitsReplacement(_inventory.EquippedB, "item", slots)))
		{
			if (parent == TreasureId.Shooter)
				_world.InterruptSeedShooter();
			else
				_world.ReleaseThrowParent(this);
		}
	}

	private bool AdmitsReplacement(int id, string action, ReadOnlySpan<ParentItemSlotState> slots)
	{
		if (id is <= 0 or >= 0x20) return false;
		var usage = _parentItemUsage.Item(id);
		return usage.Selector == 3 &&
			(usage.JustPressed ? Input.IsActionJustPressed(action) : Input.IsActionPressed(action)) &&
			_parentItemUsage.ChooseSlot(id, slots) == 2;
	}

	// The native allocator visits A/B before ParentItem2 runs, then dispatches
	// Feather in ParentItem3/4. A released throw retains its animation and
	// movement lock but no longer owns wLinkGrabState.
	// Feather's selector uses the lower parent slots. Dispatch its state0
	// after a compatible live ParentItem2 has visited, including its release.
	private void AdmitFeatherBesideParent2(bool primarySuppressed)
	{
		if (_itemAllocationBlockedThisUpdate || _world.ItemUsageDisabled ||
			_world.SwordDisabled || _activeTransformation != 0)
			return;
		if (!primarySuppressed && _inventory.EquippedA == TreasureId.Feather &&
			Input.IsActionJustPressed("attack") && _world.AdmitEquippedItem(this, TreasureId.Feather))
			TryStartFeatherJump("attack");
		if (!SecondaryItemAllocationSuppressed && _inventory.EquippedB == TreasureId.Feather &&
			Input.IsActionJustPressed("item") && _world.AdmitEquippedItem(this, TreasureId.Feather))
			TryStartFeatherJump("item");
	}

	private bool FinishGrabParentUpdate(bool checkTileWarps,
		bool releasedThrowAtInput, bool primarySuppressed)
	{
		if (releasedThrowAtInput)
		{
			AdmitFeatherBesideParent2(primarySuppressed);
			// linkState01 always reaches linkUpdateInAir before its grounded
			// immobilization check. The throw animation itself remains owned by
			// ParentItem2, and the original air path preserves turning locks.
			if (_topDownAirborne || _sideScrollAirborne) return false;
		}
		_walking = false;
		Position = OracleObjectMath.ToPixelPosition(_precisePosition);
		// item-owned ground movement does not suppress func_60e9.
		if (checkTileWarps && !_topDownAirborne) _world.CheckTileWarp(this);
		QueueRedraw();
		return true;
	}

	private bool ProcessOtherItemParents(Vector2 input, bool checkTileWarps)
	{
		bool primaryItemInputSuppressed = PrimaryItemAllocationSuppressed;
		bool primaryPressed =
			Input.IsActionPressed("attack") &&
			!primaryItemInputSuppressed;
		bool secondaryPressed = Input.IsActionPressed("item");
		bool itemButtonJustPressed =
			(Input.IsActionJustPressed("attack") &&
				!primaryItemInputSuppressed) ||
			Input.IsActionJustPressed("item");
		ReleaseReplaceableParent(primaryItemInputSuppressed);
		bool releasedThrowAtInput = _world.ReleasedThrowParentItem != 0;
		// satchel selector 2 can allocate beside an existing ParentItem2 or
		// Boomerang. Its $22 state0 clears itself without changing Link's
		// animation or movement locks, so it remains usable during those
		// actions. Sample allocation eligibility before their parent updates.
		if (!_itemAllocationBlockedThisUpdate && !_world.ItemUsageDisabled &&
			_activeTransformation == 0 && !_raftRideControlled && !IsUsingHarp &&
			!IsUsingSeedSatchel && _inventory.SatchelSelectedSeeds == 2 &&
			(!primaryItemInputSuppressed && Input.IsActionJustPressed("attack") &&
				_inventory.EquippedA == TreasureId.SeedSatchel ||
			 !SecondaryItemAllocationSuppressed && Input.IsActionJustPressed("item") && _inventory.EquippedB == TreasureId.SeedSatchel))
			_world.TryUseSeedSatchel(this);
		// chooseParentItemSlot precedes the Bracelet parent's release check.
		// Keep that input-phase observation even if UpdateBracelet clears it.
		bool braceletParentAtInput = _world.BraceletParentActive;
		if(!_itemAllocationBlockedThisUpdate && !_world.ItemUsageDisabled && _activeTransformation==0 &&
			(!primaryItemInputSuppressed && Input.IsActionJustPressed("attack") && _inventory.EquippedA==TreasureId.BiggoronSword ||
			 !SecondaryItemAllocationSuppressed && Input.IsActionJustPressed("item") && _inventory.EquippedB==TreasureId.BiggoronSword))
			StartBiggoronAction(input);
		if (_world.UpdateBomb(this, input, itemButtonJustPressed))
		{
			if (_raftRideControlled && input.LengthSquared() > 0.01f)
				UpdateFacing(input);
			return FinishGrabParentUpdate(checkTileWarps, releasedThrowAtInput, primaryItemInputSuppressed);
		}
		if (!_raftRideControlled && _world.UpdateBracelet(
				this,
				input,
				primaryPressed,
				secondaryPressed,
				itemButtonJustPressed))
			return FinishGrabParentUpdate(checkTileWarps, releasedThrowAtInput, primaryItemInputSuppressed);
		if (IsUsingSwitchHook)
		{
			AdvanceSwitchHookAirState();
			_walking = false;

			if (checkTileWarps && !_topDownAirborne) _world.CheckTileWarp(this);
			QueueRedraw();
			return true;
		}
		if (_world.SeedShooterActive && _world.UpdateSeedShooter(
				this, input, primaryPressed, secondaryPressed,
				DirectionalInputJustPressed()))
		{
			// checkUseItems also admits Feather into ParentItem3/4 while
			// Shooter owns ParentItem2. Its jump runs after the aiming/release
			// state handler and before linkUpdateInAir.
			AdmitFeatherBesideParent2(primaryItemInputSuppressed);
			// The terminal parent visit clears its own movement lock before
			// linkState01 integrates input. Do not retry parent allocation here.
			if (!_world.SeedShooterActive) return false;
			if (_raftRideControlled && input.LengthSquared() > 0.01f)
				UpdateFacing(input);
			_walking = false;

			Position = OracleObjectMath.ToPixelPosition(_precisePosition);
			// shooter immobilization only owns movement; func_60e9 still
			// checks the final standing tile after the object passes.
			if (checkTileWarps && !_topDownAirborne) _world.CheckTileWarp(this);
			QueueRedraw();
			// linkState01 updates the aiming parent before linkUpdateInAir.
			// Immobilization blocks ground movement, while a Feather jump
			// still integrates gravity and its airborne planar velocity.
			return !_topDownAirborne;
		}

		// checkUseItems allocates A, then B, before updating ParentItem2.
		// A same/higher-priority B reservation replaces A even if B's own
		// state0 will fail later. Do not run A's handler or spend its ammo.
		if (_itemAllocationBlockedThisUpdate) return false;
		ParentItemUsage primaryUsage = _inventory.EquippedA is > 0 and < 0x20
			? _parentItemUsage.Item(_inventory.EquippedA) : default;
		ParentItemUsage secondaryUsage = _inventory.EquippedB is > 0 and < 0x20
			? _parentItemUsage.Item(_inventory.EquippedB) : default;
		// itemUsageParameterTable selects held versus edge for ParentItem2.
		// In particular, Bracelet must retry admission after a held button
		// crosses a room transition or a previous allocation was blocked.
		bool primaryRequested = primaryUsage.Selector == 3 && !primaryUsage.JustPressed
		    ? primaryPressed : Input.IsActionJustPressed("attack");
		bool secondaryRequested = secondaryUsage.Selector == 3 && !secondaryUsage.JustPressed
		    ? secondaryPressed : Input.IsActionJustPressed("item");
		bool secondaryReplacesPrimary = !primaryItemInputSuppressed &&
			!SecondaryItemAllocationSuppressed &&
			primaryRequested && secondaryRequested &&
			primaryUsage.Selector == 3 && secondaryUsage.Selector == 3 &&
			secondaryUsage.Enabled >= primaryUsage.Enabled;
		if (_activeTransformation == 0 &&
			!secondaryReplacesPrimary &&
			primaryRequested && !_world.SwordDisabled && _world.AdmitEquippedItem(this, _inventory.EquippedA))
		{
			if (!IsUsingItem || IsUsingSomaria)
			{
				if (!primaryItemInputSuppressed &&
					!_world.ItemUsageDisabled &&
					!_minecartRideControlled &&
					_inventory.EquippedA == TreasureId.Bombs &&
					_world.TryUseBomb(this))
					return true;
				if (!primaryItemInputSuppressed &&
					!_world.ItemUsageDisabled &&
					!_minecartRideControlled && !_raftRideControlled &&
					_inventory.EquippedA == TreasureId.Bracelet &&
					_world.TryUseBracelet(this, primaryButton: true))
					return true;
				if (!primaryItemInputSuppressed &&
					!_world.ItemUsageDisabled &&
					!_minecartRideControlled && !_raftRideControlled &&
					CanPunchWith(_inventory.EquippedA))
				{
					StartPunchAction(input);
					return true;
				}
			}
			if (primaryItemInputSuppressed)
			{
				// linkUpdateFlippersSpeed reads BTN_A directly. While Link is
				// swimming with Flippers, checkUseItems checks only B,
				// including when A holds ITEM_SWORD. In side-view swimming,
				// var2f bit 7 enables both buttons for the Mermaid Suit.
			}
			else if (_world.ItemUsageDisabled)
			{
				// wInShop routes A/B to checkShopInput instead of updating
				// either equipped parent item. Interaction remains available.
			}
			else if (_inventory.EquippedA == TreasureId.Sword)
				StartSwordAttack("attack", input);
			else if (_inventory.EquippedA == TreasureId.Boomerang)
				StartBoomerangAction(input, primaryButton: true);
			else if (_world.HandleGameItemInput(this, _inventory.EquippedA, input,
				primaryButton: true, primaryInputSuppressed: false, braceletParentAtInput))
			{
				if (checkTileWarps) _world.CheckTileWarp(this);
				return true;
			}
			else if (DispatchRemainingItemParent(_inventory.EquippedA, input, primaryButton: true))
			{
				if (checkTileWarps && !_topDownAirborne) _world.CheckTileWarp(this);
				return !_topDownAirborne;
			}
		}
		if (_activeTransformation == 0 && !SecondaryItemAllocationSuppressed &&
			secondaryRequested && !_world.SwordDisabled && _world.AdmitEquippedItem(this, _inventory.EquippedB))
		{
			bool wasGrabbing = GrabStateActive;
			if (Input.IsActionJustPressed("item") && !_minecartRideControlled && !_raftRideControlled &&
				!IsUsingItem &&
				_world.TrySecondaryInteract(this))
			{
				return !JustGrabbedShopStock(wasGrabbing);
			}
			if (_world.ItemUsageDisabled)
			{
				// the secondary button can still lift or return shop stock.
			}
			else if ((!IsUsingItem || IsUsingSomaria) &&
				!_minecartRideControlled &&
				_inventory.EquippedB == TreasureId.Bombs)
			{
				if (_world.TryUseBomb(this))
					return true;
			}
			else if (!IsUsingItem &&
				!_minecartRideControlled && !_raftRideControlled &&
				CanPunchWith(_inventory.EquippedB))
			{
				StartPunchAction(input);
			}
			else if ((!IsUsingItem || IsUsingSomaria) &&
				!_minecartRideControlled && !_raftRideControlled &&
				_inventory.EquippedB == TreasureId.Bracelet)
			{
				if (_world.TryUseBracelet(this, primaryButton: false))
					return true;
			}
			else if (_world.HandleGameItemInput(this, _inventory.EquippedB, input,
				primaryButton: false, primaryInputSuppressed: primaryItemInputSuppressed, braceletParentAtInput))
			{
				if (checkTileWarps) _world.CheckTileWarp(this);
				return true;
			}
			else if (_inventory.EquippedB == TreasureId.Sword)
			{
				StartSwordAttack("item", input);
			}
			else if (_inventory.EquippedB == TreasureId.Boomerang)
				StartBoomerangAction(input, primaryButton: false);
			else if (DispatchRemainingItemParent(_inventory.EquippedB, input, primaryButton: false))
			{
				if (checkTileWarps && !_topDownAirborne) _world.CheckTileWarp(this);
				return !_topDownAirborne;
			}
		}

		return false;
	}
	// these four handlers are shared after the source-specific A/B admission
	// paths. Only the Shooter's successful state-zero owns this early return.
	private bool DispatchRemainingItemParent(int item, Vector2 input, bool primaryButton)
	{
		switch (item)
		{
			case TreasureId.Shovel when !_minecartRideControlled && !_raftRideControlled:
				StartShovelAction();
				break;
			case TreasureId.Feather when !_minecartRideControlled && !_raftRideControlled:
				// ParentItem2 releases the gloves before the Feather tests wMagnetGloveState.
				string button = primaryButton ? "attack" : "item";
				if (UsingMagnet) _featherAfterMagnet = button;
				else TryStartFeatherJump(button);
				break;
			case TreasureId.SeedSatchel when !_raftRideControlled:
				ReserveSeedSatchelParent();
				break;
			case TreasureId.Shooter:
				return _world.TryBeginSeedShooter(this, primaryButton, input);
		}
		return false;
	}
}
