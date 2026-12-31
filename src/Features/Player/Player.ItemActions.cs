namespace Oracles;

public partial class Player
{
	internal void ClearNativeItemParents()
	{
		CancelNativeItemUsage();
	}

	internal void DiscardCarriedItemsForRoomLoad() => InterruptCarriedItems(discard: true);

	internal void ClearItemsForFullRoomLoad()
	{
		// loadingRoom/cutscene03 clear bank 1 before the destination is
		// initialized. Unlike linkCancelAllItemUsage, both parent and physical
		// child slots retire, including an independently flying ITEM $16.
		DiscardCarriedItemsForRoomLoad();
		ClearNativeItemParents();
	}

	internal void DisableInstruments(int frames) => _inventory.RuntimeState.SetField("wInstrumentsDisabledCounter", checked((byte)frames));

	private void InterruptCarriedItems(bool discard, bool preserveSeedShooter = false, bool preserveBoomerang = false, bool scriptedDrop = false)
	{
		if (_world is null)
			return;
		_world.InterruptBomb(this, discard);
		if (scriptedDrop && !discard) _world.DropBraceletForScript(this);
		else _world.InterruptBracelet(this, discard);
		if (!preserveSeedShooter) _world.InterruptSeedShooter();
		InterruptSwitchHook(discard);
		CancelSomaria();
		_world.CancelBiggoron();
		if (!preserveBoomerang) _world.ClearBoomerangParent();
		_world.ClearBombchuParent();
	}

	internal const int NativeHarpSongAnimation = 0x1e;

	/// <summary>
	/// LINK_ANIM_MODE_HARP_2 ($1e) shows one frame after four 52-update phrases before INTERAC_PLAY_HARP_SONG
	/// enters state 6.
	/// </summary>
	internal void BeginHarpPose()
	{
		_harpRenderer ??= new CutsceneSpriteRenderer(AssetRoot);
		_cutsceneHarpFrames ??=
			NewGameIntroDatabase.For(AssetRoot).SpriteFrames("link-harp");
		_harpFrames = _cutsceneHarpFrames;
		if (_harpFrames.Length != 13)
		{
			throw new InvalidOperationException(
				"Expected thirteen LINK_ANIM_MODE_HARP_2 presentation frames.");
		}

		_harpFrame = 0;
		_harpFrameTicks = _harpFrames[0].Duration;
		_harpPoseActive = true;
		_walking = false;

		QueueRedraw();
	}

	private void BeginPlayableHarpPose(bool flute = false)
	{
		_harpRenderer ??= new CutsceneSpriteRenderer(AssetRoot);
		_harpFrames = flute ? new FluteDatabase(AssetRoot).Frames :
			_itemHarpFrames ??= NewGameIntroDatabase.For(AssetRoot).SpriteFrames("link-harp-item");
		if (_harpFrames.Length != (flute ? 7 : 17))
		{
			throw new InvalidOperationException(
				$"Expected {(flute ? 7 : 17)} playable {(flute ? "flute" : "harp")} animation frames.");
		}

		_harpFrame = 0;
		_harpFrameTicks = _harpFrames[0].Duration;
		_harpPoseActive = true;
		_walking = false;

		QueueRedraw();
	}

	internal void AdvanceHarpPose()
	{
		if (!_harpPoseActive || _harpFrames is null)
			return;

        // The script interaction calls specialObjectAnimate on Link after
        // state08 consumes wcc50. Its cursor owns the pose and counter;
        // the playable harp/flute parent has a separate native animation.
        var memory = _inventory.RuntimeState;
        if (!IsUsingHarp && memory.ReadWramByte(0xd030) == NativeHarpSongAnimation)
        {
            var animation = LinkNativeAnimationDatabase.For(AssetRoot);
            animation.Animate(memory);
            _harpFrame = animation.FrameIndex(memory, NativeHarpSongAnimation, _harpFrames.Length);
            _harpFrameTicks = memory.ReadWramByte(0xd020);
            QueueRedraw();
            return;
        }

		_harpFrameTicks--;
		if (_harpFrameTicks > 0)
			return;
		if (_harpFrame + 1 < _harpFrames.Length)
			_harpFrame++;
		_harpFrameTicks = _harpFrames[_harpFrame].Duration;
		QueueRedraw();
	}

	internal void EndHarpPose()
	{
		if (!_harpPoseActive)
			return;
		_harpPoseActive = false;
		_harpFrame = 0;
		_harpFrameTicks = 0;
		QueueRedraw();
	}

	private void AdvanceRocsCapeParent()
	{
		for (int slot = 0; slot < _capeParents.Length; slot++)
		{
			if (_capeParents[slot] is not { } parent) continue;
			if (parent) { _capeParents[slot] = false; continue; }
			if (!_capeJumpEligible || !(_sideScrollAirborne || _topDownAirborne) ||
				CapeGliding || !ParentItemButtons.IsHeld(_inventory.RuntimeState, slot + 3, Input.IsActionPressed("attack"), Input.IsActionPressed("item")))
			{
				_capeParents[slot] = null;
				ParentItemButtons.Set(_inventory.RuntimeState, slot + 3, 0);
				continue;
			}
			TopDownAirParameters parameters = TopDownAirDatabase.For(AssetRoot).Parameters;
			int speedZ = _world.SideScrolling ? _sideScrollSpeedZ : _topDownAirSpeedZ;
			// compareHlToBc returns $ff below BC; inc a / ret z rejects it.
			if (speedZ < parameters.CapeMinimumSpeedZ) continue;

			if (_world.SideScrolling)
			{
				_sideScrollSpeedZ = parameters.CapeSpeedZ;
				_sideScrollReducedGravity = true;
			}
			else
			{
				_topDownAirSpeedZ = parameters.CapeSpeedZ;
				_topDownReducedGravity = true;
			}
			_scriptedLinkAnimationMode = null;
			LinkNativeAnimationDatabase.For(AssetRoot).Set(_inventory.RuntimeState, 0x19);
			_airborneLinkAnimationMode = AirborneLinkAnimationMode.RocsCape;
			_capeParents[slot] = null;
			ParentItemButtons.Set(_inventory.RuntimeState, slot + 3, 0);
			_world.PlaySound(parameters.CapeSound);
		}
	}

	private void CancelNativeItemUsage()
	{
		ClearCapeParents();
		// linkCancelAllItemUsage drops held items and clears parent slots.
		// Physical ITEM children keep their own lifetime and update phase.
		_world.ClearItemParents(this);
		ClearShieldParent();
		CancelSwordAttack();
		CancelShovelAction();
		CancelPunchAction();
		CancelSeedSatchelAction();
		_startedParentItemAnimations = 0;
	}

	internal bool TryBlockWithShield(Rect2 targetBounds, int minimumLevel = 1)
	{
		if (!IsUsingShield || _inventory.ShieldLevel < minimumLevel)
			return false;

		if (!RoomEntityManager.ObjectCollisionXYOverlaps(targetBounds, ShieldCollisionBounds))
			return false;

		// projectile modes $06/$07 select COLLISIONEFFECT_$1f for shield
		// collision types $01-$03. LINKDMG_$20 contributes only SND_CLINK2;
		// the projectile receives ENEMYDMG_$34 and enters its bounce state.
		_world.PlaySound(SoundId.SndClink2);
		return true;
	}

	internal void UpdateShieldForValidation(bool attackHeld, bool itemHeld)
	{
		if (!_itemAllocationBlockedThisUpdate && !IsUsingHarp)
		{
			if (attackHeld && _inventory.EquippedA == TreasureId.Shield) TryAllocateParentItem5(TreasureId.Shield, 1);
			if (itemHeld && _inventory.EquippedB == TreasureId.Shield) TryAllocateParentItem5(TreasureId.Shield, 2);
		}
		UpdateShieldState(attackHeld, itemHeld);
	}

	private void UpdateShieldState(bool attackHeld, bool itemHeld)
	{
		if (ShieldParentActive && !ParentItemButtons.IsHeld(_inventory.RuntimeState, 5, attackHeld, itemHeld))
		{
			ClearShieldParent();
		}

		bool shieldUsable = _activeTransformation == 0 &&
			// shieldParent.s checks swimming and underwater independently
			// of checkUseItems' A/B allocation gates.
			!TopDownSwimming && !SideScrollSwimming && !_world.Underwater &&
			!_world.ItemUsageDisabled && !_cutsceneControlled &&
			!_minecartRideControlled &&
			!_drowning && !_fallingInHole &&
			_ledgeJumpState == LedgeJumpState.None &&
			_inventory.ShieldLevel > 0;
		if (!shieldUsable)
		{
			ClearShieldParent();
			return;
		}

		bool next = ShieldParentActive &&
			!IsUsingItem &&
			!IsCarryingObject &&
			// checkNoOtherParentItemsInUse includes Bracelet state0 while
			// it seeks a wall, before it claims a pull/lift animation.
			!_world.BraceletParentActive &&
			!_world.BombParentActive;
		if (next && !ShieldParentInitialized)
		{
			ShieldParentInitialized = true;
			_world.PlaySound(_linkItems.Constants.ShieldSound);
		}
		byte shield = next ? checked((byte)_inventory.ShieldLevel) : (byte)0;
		if (_inventory.RuntimeState.ReadField("wUsingShield") == shield)
			return;
		_inventory.RuntimeState.SetField("wUsingShield", shield);
		QueueRedraw();
	}

	private void ClearShieldParent()
	{
		bool redraw = IsUsingShield;
		ClearParentItem5(TreasureId.Shield);
		_inventory.RuntimeState.SetField("wUsingShield", 0);
		if (redraw)
			QueueRedraw();
	}

	private void SuspendShield()
	{
		if (!IsUsingShield)
			return;
		_inventory.RuntimeState.SetField("wUsingShield", 0);
		QueueRedraw();
	}

	private void StartBiggoronAction(Vector2 input)
	{
		if(!_inventory.HasTreasure(TreasureId.BiggoronSword) || IsUsingHarp || IsCarryingObject) return;
		int current=IsUsingBiggoron?TreasureId.BiggoronSword:IsUsingPunch?TreasureId.Punch:
			IsUsingSwitchHook?TreasureId.SwitchHook:IsAttacking?TreasureId.Sword:
			IsUsingSeedShooter?TreasureId.Shooter:_world.BombParentActive?TreasureId.Bombs:
			IsUsingShovel?TreasureId.Shovel:_world.BraceletParentActive?TreasureId.Bracelet:IsUsingSomaria?TreasureId.CaneOfSomaria:0;
		Span<ParentItemSlotState> slots=stackalloc ParentItemSlotState[4];
		CollectFreeItemParents(slots);
		if(current!=0) slots[0]=new((byte)(current is TreasureId.BiggoronSword or TreasureId.Punch?0xff:
			_parentItemUsage.Item(current).Enabled),(byte)current);
		if(_parentItemUsage.ChooseSlot(TreasureId.BiggoronSword,slots)!=2) return;
		if (IsUsingRodOfSeasons) ClearRodParent();
		CancelSwordAttack(); CancelPunchAction();
		_usingShovel=false; _shovelFrame=0; _shovelFrameAccumulator=0;
		if(_world.SwordDisabled || _world.SwordJinxed)
		{
			CancelSomaria(); _world.PlaySound(SoundId.SndError); return;
		}
		bool underwater=_world.Underwater || _world.SideScrolling && HasMermaidSuit &&
			(_world.SideScrollActiveTiles.ActiveType&SideScrollTileType.Water)!=0;
		if(underwater) { CancelSomaria(); return; }
		if(input.LengthSquared()>0.01f) UpdateFacing(input);
		_world.BeginBiggoron(this); _walking=false;
		QueueRedraw();
	}

	private void StartBoomerangAction(Vector2 input, bool primaryButton)
	{
		if (_inventory.BoomerangLevel == 0 || IsCarryingObject || IsHoldingItemOneHand ||
			IsHoldingItemTwoHands || IsUsingHarp) return;
		Span<ParentItemSlotState> slots = stackalloc ParentItemSlotState[4];
		CollectFreeItemParents(slots);
		int slot = _parentItemUsage.ChooseSlot(TreasureId.Boomerang, slots);
		if (slot < 0) return;
		// ParentItem3 dispatches before ParentItem4, including physical
		// allocation. An A-Bombchu reservation must create its child first.
		if (_world.BombchuParentAllocated && _world.BombchuParentSlot < slot)
			InitializeBombchuParentForUpdate();
		// boomerangParent state0 samples wLinkAngle for the child, but
		// parentItemLoadAnimationAndIncState disables Link's turning first.
		// Preserve his facing even when the launch angle differs from it.
		if (!_world.TryBeginBoomerang(this, slot, primaryButton)) return;
		_walking = false;

		QueueRedraw();
	}

	public void StartShovelAction()
	{
		CancelSomaria();
		// shovelParent state0 uses checkLinkOnGround, including swimming,
		// underwater var2f bit 7 and wLinkObjectIndex's mounted bit.
		// chooseParentItemSlot's selector3 replaces an equal-priority shovel
		// parent on a fresh press. Its physical child has a separate lifetime.
		if (IsUsingItem && !IsUsingShovel || !IsOnGroundForBracelet)
			return;
		// shovelParent initializes its animation before Link's turning pass;
		// the parent disables turning and retains the preceding facing.
		_usingShovel = true;
		NotifyParentItemAnimationStarted(TreasureId.Shovel);
		_shovelFrame = 0;
		_shovelFrameAccumulator = 0.0;
		_walking = false;

		QueueRedraw();
	}

	private void CancelShovelAction()
	{
		ClearShovelParent();
		CancelSeedSatchelAction();
		CancelPunchAction();
		CancelHarpAction();
	}

	// clearParentItemH retires the outgoing parent, not the physical child.
	private void ClearShovelParent()
	{
		if (IsUsingShovel) ParentItemAnimationState.Clear(_inventory.RuntimeState, 2, TreasureId.Shovel);
		bool changed = IsUsingShovel;
		_usingShovel = false;
		_shovelFrame = 0;
		_shovelFrameAccumulator = 0.0;
		if (changed)
			QueueRedraw();
	}

	private bool TryReplaceShovelParent(int itemId)
	{
		if (!IsUsingShovel) return true;
		Span<ParentItemSlotState> parents = stackalloc ParentItemSlotState[4];
		CollectFreeItemParents(parents);
		parents[0] = new((byte)_parentItemUsage.Item(TreasureId.Shovel).Enabled, TreasureId.Shovel);
		if (_parentItemUsage.ChooseSlot(itemId, parents) != 2) return false;
		ClearShovelParent();
		return true;
	}

	internal void StartHarpActionForValidation() => StartHarpAction();

	private void StartHarpAction(bool flute = false)
	{
		if (IsUsingHarp) return;
		int id = flute ? TreasureId.Flute : TreasureId.Harp;
		if (!InstrumentParentActive && !TryAllocateParentItem5(id, _inventory.EquippedA == id ? 1 : 2)) return;
		if (_inventory.RuntimeState.ReadField("wInstrumentsDisabledCounter") != 0 || _raftRideControlled || ShieldParentActive ||
			IsUsingItem || _world.BombchuParentAllocated || !IsOnGroundForBracelet ||
			_pullingIntoHole || _drowning || _fallingInHole)
		{
			ClearParentItem5(id);
			return;
		}
		int frames = flute ? _world.BeginFlute(this) : _world.BeginHarp(this);
		if (frames <= 0)
		{
			ClearParentItem5(id);
			return;
		}
		_inventory.RuntimeState.SetWramByte(0xd504, 1);
		NotifyParentItemAnimationStarted(id, 5);
		_harpActionUpdate = 0;
		_harpActionFrames = frames;
		_harpFrameAccumulator = 0.0;
		BeginPlayableHarpPose(flute);
        PublishInstrumentParentAnimation();
	}

    private void PublishInstrumentParentAnimation()
    {
        var memory = _inventory.RuntimeState;
        // harpFluteParent.s decrements the raw native counter before
        // advancing the parent animation, including on the startup visit.
        memory.SetWramByte(0xd506, unchecked((byte)-_harpActionUpdate));
        memory.SetWramByte(0xd520, checked((byte)_harpFrameTicks));
        memory.SetWramByte(0xd521, checked((byte)_world.InstrumentAnimationParameter(_harpActionUpdate + 1)));
    }

	private void AdvanceHarpAction()
	{
		// harpFluteParent.s state1 clears bit7 before each note/animation visit.
		SetNativeLinkCollisionEnabled(false);
		_harpActionUpdate++;
		_world.AdvanceHarp(this, _harpActionUpdate);
		AdvanceHarpPose();
        PublishInstrumentParentAnimation();
		if (_harpActionUpdate < _harpActionFrames)
			return;

		SetNativeLinkCollisionEnabled(true); // terminal parent visit restores bit7.
		int completedSong = _inventory.RuntimeState.ReadWramByte(0xd501)==TreasureId.Flute ? 0xff : _inventory.SelectedHarpSong;
		if (completedSong==0xff) _world.CompleteHarp(this,completedSong);
		ClearParentItem5(TreasureId.Harp);
		ClearParentItem5(TreasureId.Flute);
		_harpActionUpdate = 0;
		_harpActionFrames = 0;
		_harpFrameAccumulator = 0.0;
		EndHarpPose();
		if (completedSong!=0xff) _world.CompleteHarp(this, completedSong);
	}

	private void CancelHarpAction()
	{
		bool changed = IsUsingHarp;
		ClearParentItem5(TreasureId.Harp);
		ClearParentItem5(TreasureId.Flute);
		_harpActionUpdate = 0;
		_harpActionFrames = 0;
		_harpFrameAccumulator = 0.0;
		if (changed)
		{
			_world.CancelHarp();
			EndHarpPose();
		}
	}

	internal void AdvanceHarpForValidation(int frames)
	{
		for (int frame = 0; frame < frames && IsUsingHarp; frame++)
			AdvanceHarpAction();
		QueueRedraw();
	}

	// checkItemUsed only substitutes ITEM_PUNCH for the pressed empty button.
	private bool CanPunchWith(int equippedItem) => equippedItem == TreasureId.None &&
		(_inventory.RuntimeState.ReadField("wInBoxingMatch") != 0 ||
		 RingEffects.CanPunch(_inventory, _inventory.EquippedA == TreasureId.None && _inventory.EquippedB == TreasureId.None));

	internal void StartPunchActionForValidation(Vector2 facingInput) =>
		StartPunchAction(facingInput);

	private void StartPunchAction(Vector2 facingInput)
	{
		if (IsUsingItem)
		{
			return;
		}
		if (facingInput.LengthSquared() > 0.01f)
			UpdateFacing(facingInput);
		_usingPunch = true;
		NotifyParentItemAnimationStarted(0x02);
		_expertPunch = RingEffects.UsesExpertPunch(_inventory);
		_punchFrame = 0;
		_punchDamage = _expertPunch ? 4 : 1;
		_punchFrameAccumulator = 0.0;
		_walking = false;

        NativePunchWeapon.Allocate(_inventory.RuntimeState, CaptureNativeItemChildPose(), _expertPunch);
        if (!ApplicationUpdateOwned)
        {
            AdvancePunchWeapon(false);
            UpdatePunchWeaponPost();
        }
		QueueRedraw();
	}

	private void AdvancePunchFrame()
	{
		_punchFrame++;
        if (!ApplicationUpdateOwned)
        {
            AdvancePunchWeapon(false);
            UpdatePunchWeaponPost();
        }
		int duration = _expertPunch ? ExpertPunchFrames : FistPunchFrames;
		// parentItemCode_punch@state1 checks the preceding parameter before
		// advancing it, retaining the newly published terminal pose one update.
		if (_punchFrame > duration)
			CancelPunchAction();
	}

    internal bool NativeShooterChildActive => NativeShooterWeapon.Active(_inventory.RuntimeState);

    internal void AdvanceShooterWeapon()
    {
        if (!NativeShooterChildActive) return;
        NativeShooterWeapon.Advance(_inventory.RuntimeState,
            ObjectCollisionDatabase.For(AssetRoot).ItemAttributes(ItemId.Shooter),
            ItemGraphicsHeaders.For(AssetRoot).GetInitialOamFlags(ItemId.Shooter));
    }

    internal void UpdateShooterWeaponPost()
    {
        if (!NativeShooterChildActive) return;
        NativeShooterWeapon.Publish(_inventory.RuntimeState, PrecisePosition, _world.RaisedFloorOffset, ObjectZHigh);
    }

    internal bool NativePunchChildActive => NativePunchWeapon.Active(_inventory.RuntimeState);
    internal bool NativePunchChildExpert => NativePunchChildActive && NativePunchWeapon.Expert(_inventory.RuntimeState);

    internal void AdvancePunchWeapon(bool frozen)
    {
        if (!NativePunchChildActive) return;
        var attributes = ObjectCollisionDatabase.For(AssetRoot).ItemAttributes(ItemId.Punch);
        if (!NativePunchWeapon.Advance(_inventory.RuntimeState, attributes, frozen)) return;
        if (NativePunchChildExpert)
            _world.ApplyExpertsRingTileHit(this, (int)_facing * 2);
        _world.PlaySound(NativePunchChildExpert ? SoundId.SndExplosion : SoundId.SndStrike);
    }

    internal void UpdatePunchWeaponPost()
    {
        if (!NativePunchChildActive) return;
        var arc = _linkItems.SwordArc(24 + (int)_facing);
        var hitbox = NativePunchWeapon.Publish(_inventory.RuntimeState, arc, PrecisePosition,
            _world.RaisedFloorOffset, unchecked((sbyte)ObjectZHigh));
        _world.ApplySwordHit(this, hitbox);
    }

	private void CancelPunchAction()
	{
		if (IsUsingPunch) ParentItemAnimationState.Clear(_inventory.RuntimeState, 2, 0x02);
		bool changed = IsUsingPunch;
		_usingPunch = false;
		_expertPunch = false;
		_punchFrame = 0;
		_punchDamage = 0;
		_punchFrameAccumulator = 0.0;
		if (changed)
			QueueRedraw();
	}

	internal void AdvancePunchForValidation(int frames)
	{
		for (int frame = 0; frame < frames && IsUsingPunch; frame++)
			AdvancePunchFrame();
		QueueRedraw();
	}

	private int _pendingSeedSatchelSlot;
	internal void StartSeedSatchelAction()
	{
		ReserveSeedSatchelParent();
		InitializeSeedSatchelParent();
	}

	private void ReserveSeedSatchelParent()
	{
		// selector2 uses ParentItem3/4 independently of the fixed sword/Cane parent.
		// retain the satchel's own single-parent cap during that overlap.
		if (OtherItemAnimationActive && !IsUsingSomaria && !IsUsingBiggoron && !IsUsingRodOfSeasons && !IsUsingBombchu && !IsUsingBoomerang ||
			IsUsingSeedSatchel || _pendingSeedSatchelSlot != 0)
			return;

		Span<ParentItemSlotState> slots = stackalloc ParentItemSlotState[4];
		CollectFreeItemParents(slots);
		int slot = _parentItemUsage.ChooseSlot(TreasureId.SeedSatchel, slots);
		if (slot < 0) return;
		_pendingSeedSatchelSlot = slot;
	}

	private void InitializeSeedSatchelParent()
	{
		int slot = _pendingSeedSatchelSlot;
		_pendingSeedSatchelSlot = 0;
		if (slot == 0) return;
		// lower throw parents initialize before the later Satchel parent.
		if (_world.BombchuParentAllocated && _world.BombchuParentSlot < slot)
			InitializeBombchuParentForUpdate();
		// parentItemCode_satchel retains Link.direction. Its ordinary seed
		// branch locks turning before the later Link movement handler.
		int actionFrames = _world.TryUseSeedSatchel(this);
		if (actionFrames <= 0)
			return;
		BeginSeedParent(TreasureId.SeedSatchel, slot, actionFrames);
	}

	private void BeginSeedParent(int item, int slot, int actionFrames)
	{
		_seedParentId = item;
		_seedSatchelParentSlot = slot;
		NotifyParentItemAnimationStarted(item, slot);
		_seedSatchelFrame = 0;
		_seedSatchelActionFrames = actionFrames;
		_seedSatchelFrameAccumulator = 0.0;
		_walking = false;

		QueueRedraw();
	}

	private void AdvanceSeedSatchelFrame()
	{
		_seedSatchelFrame++;
		// parentItemGenericState1 checks the retained animation terminator
		// before animating, so deletion follows the final animation update.
		if (_seedSatchelFrame > _seedSatchelActionFrames)
			CancelSeedSatchelAction();
	}

	private void CancelSeedSatchelAction()
	{
		_pendingSeedSatchelSlot = 0;
		if (_seedParentId != 0) ParentItemAnimationState.Clear(_inventory.RuntimeState, _seedSatchelParentSlot, _seedParentId);
		bool changed = _seedParentId != 0;
		_seedParentId = 0;
		_seedSatchelFrame = 0;
		_seedSatchelActionFrames = 0;
		_seedSatchelFrameAccumulator = 0.0;
		if (changed)
			QueueRedraw();
	}

	internal void AdvanceSeedSatchelForValidation(int frames)
	{
		for (int frame = 0; frame < frames && IsUsingSeedSatchel; frame++)
			AdvanceSeedSatchelFrame();
		QueueRedraw();
	}

	private void AdvanceShovelFrame()
	{
		_shovelFrame++;
		if (_shovelFrame == _linkItems.Constants.ShovelDigFrame)
		{
			// shovelParent creates its child before movement; itemCode15
			// performs the tile contact in the following updateItems pass.
			if (!_world.TryCreateShovelChild(this, _precisePosition + ShovelChildOffset))
				ClearShovelParent();
		}
		if (_shovelFrame >= _linkItems.Constants.ShovelActionFrames)
		{
			CancelShovelAction();
			return;
		}
		QueueRedraw();
	}
}
