

namespace Oracles;

public partial class Player
{
	internal bool NativeState08Active => _forcedState08Phase >= 2;
    // Bounded TAS gap diagnostics: expose the actual owner and stored
    // motion when no planar publication is available, not inferred bytes.
    internal object? CaptureTasMotionOwnerContext() =>
        _inventory is null || _world is null || !NativeObjectSlotAllocated ||
        _nativePlanarMotionPublished && NativeDispatchState.HasValue && !(_nativeContactSignal && _nativeContactMask is null) ? null : new
    {
        control = _scriptControl.ToString(),
        cutscene = _cutsceneControlled,
        owner = _cutsceneControlOwner?.GetType().Name,
        dispatch = NativeDispatchState,
        allocated = NativeObjectSlotAllocated,
        planar_angle = _topDownMovementAngle,
        planar_speed = _topDownMovementSpeedRaw,
        side_known = _nativeSideScrollMotionPublished,
        swim_known = _nativeSwimmingMotionPublished,
        init_pending = _nativeInitializationPending,
        init_retains = _nativeInitializationRetainsPlanarMotion,
        roomload_state_zero = _nativeRoomLoadStateZeroPending,
        forced_pose_phase = _forcedState08Phase,
        frozen = _world.PlayerUpdatesFrozen,
        link_disabled = _world.LinkDisabled,
        transitioning = _world.IsTransitioning,
        stationary_arrival = _world.NativeStationaryArrivalNormalLink,
        walking_arrival = _world.NativeLinkWalkingWarp,
        room_pack = _world.NativeRoomPackTransition,
        timewarp_source = _world.NativeTimeWarpSourceLink,
        screen_scroll = _world.ScreenScrolling,
        cutscene_direct_source = _world.NativeCutsceneNormalSourceTransition,
        pending_ordinary_warp = _world.NativePendingOrdinaryLinkWarp,
        non_normal_source = NativeNonNormalInteractionState,
        unrepresented_source = NativeUnrepresentedInteractionState,
        death_pending = _deathPending,
        trampoline = TrampolineActive,
        contact_mask = NativeContactMask,
        unknown_contact_writer = _nativeContactSignal && _nativeContactMask is null ? _tasUnknownContactWriter : null
    };
	internal bool FacesTileWallForInteraction
	{
		get
		{
			// checkFacingBottomOfTile reads the preceding adjacentWalls
			// publication, requiring both probes on the selected side.
			int mask=FacingVector == Vector2I.Up ? 0xc0 : FacingVector == Vector2I.Right ? 0x03 :
				FacingVector == Vector2I.Down ? 0x30 : 0x0c;
			return (NativeAdjacentWalls&mask) == mask;
		}
	}
	// INTERAC$33/$dc read w1Link.state, not whether movement/input is enabled.
	// These are the already represented owner/lifetime predicates for the
	// shared interaction gate. Keep their meaning when exposing the state.
	private bool NativeNonNormalInteractionState =>
		_world.NativeLinkWalkingWarp || _world.NativeLinkFadeSourceWarp || _world.NativeTimeWarpArrivalRegisters.HasValue ||
		((_holeWarpActive || _subrosiaWarpActive) &&
		_inventory.RuntimeState.ReadField("wLinkForceState") != WarpingState) ||
		_ringTransformationRequested != 0 || _getItemStatePhase >= 2 || _forcedRespawnPhase >= 2 ||
		_nativeForcedMovementSelected || SpringLaunchActive || BackgroundScrollActive ||
		_ledgeJumpState != LedgeJumpState.None || _deathAnimationActive || EnemyGrabActive ||
		WallmasterGrabActive || CollapsedActive || _squishAnimation is not null ||
		GaleActive && _galePending < 2 || _forcedState08Phase >= 2 ||
		RespawnWaiting || RespawnRecovering || _fallingInHole || _drowning && _topDownDrownPhase >= 2;

	private bool NativeUnrepresentedInteractionState =>
		_cutsceneControlled && _scriptControl is not (ScriptControl.ForcedState08 or ScriptControl.SimulatedInput) && !NativeNormalFreezeActive &&
		_forcedState08Phase == 0 && _getItemStatePhase == 0 ||
		_getItemOneHandPose || _getItemTwoHandPose || _newGameSlowFalling ||
		_roomWarpFallActive || _roomWarpFallCollapsed ||
		_drowning && !_world.SideScrolling && _topDownDrownPhase == 0;

	internal bool NativeNormalStateForInteraction
	{
		get
		{
			// Pending requests remain normal until Link consumes them. Ordinary
			// item use, shock, jumping, swimming and minecart movement do not
			// change the normal handler; riding animals use ID9/state1.
			if (NativeNonNormalInteractionState) return false;
			if (NativeUnrepresentedInteractionState)
				throw new NotSupportedException("INTERAC$33 Link state gate reached a control mode whose native state boundary is not represented.");
			return true;
		}
	}

	// Resolve the actual active handler rather than infer state from the
	// displayed pose or wDisabledObjects. A pending forced request is not
	// an active handler. Room-transition phases that do not yet publish a
	// complete native state remain unknown until their owners are modeled.
	internal int? NativeDispatchState
	{
		get
		{
			int? id = NativeDispatchId;
            if (NativeExternalIdPending || NativeTokayTheftHandoffPending) return _inventory.RuntimeState.ReadWramByte(LinkStateAddress);
			if (id == SpecialObjectId.LinkRidingAnimal) return 1;
			if (NativeRegisterOwnedSpecialDispatch) return _inventory.RuntimeState.ReadWramByte(LinkStateAddress);
			if (NativeNayruMotion.HasValue || NativeImpaLinkMotion.HasValue || NativeSeasonsOpeningDispatch.HasValue) return 1;
			if (NativeNayruSceneDispatch is { } scene) return scene.State;
			if (id != SpecialObjectId.Link) return null;
			// setLinkIDOverride clears Object.state immediately, while
			// updateSpecialObjects consumes the new ID on the next visit.
			if ((_inventory.RuntimeState.ReadField("wLinkIDOverride") & OverrideBit) != 0) return 0;
			if (_nativeRoomLoadStateZeroPending || _nativeInitializationPending) return 0;
			if (_nativeSummonedWarpState || _world.NativeTimeWarpArrivalRegisters.HasValue) return WarpingState;
			if (_forcedRespawnPhase >= 2) return 0x02;
			if (_deathAnimationActive) return 0x03;
			if (_getItemStatePhase >= 2) return 0x04;
			if (SpringLaunchActive) return SpringLaunchState;
			if (GaleActive && _galePending < 2) return _galeReturning && !_galeReturnPending ? WarpingState : 0x07;
			if (_forcedState08Phase >= 2) return 0x08;
			if (_ambiState >= 0) return 0x09;
			if (_trampolinePhase is TrampolinePhase.Initialize or TrampolinePhase.Launch or
				TrampolinePhase.Ceiling or TrampolinePhase.Stunned or TrampolinePhase.Falling) return 0x09;
			if (_world.NativeLinkWalkingWarp || _world.NativeLinkFadeSourceWarp || (_holeWarpActive || _subrosiaWarpActive) &&
				_inventory.RuntimeState.ReadField("wLinkForceState") != WarpingState ||
				_newGameSlowFalling || _roomWarpFallActive && !TrampolineActive) return WarpingState;
			if (_nativeForcedMovementSelected) return 0x0b;
			if (WallmasterGrabActive) return 0x0c;
			if (EnemyGrabActive) return 0x0d;
			if (BackgroundScrollActive) return BackgroundScrollState;
			if (_palaceTossSubstate >= 0) return 0x0f;
			if (_squishAnimation is not null) return 0x11;
			if (_ledgeJumpState != LedgeJumpState.None) return 0x12;
			if (CollapsedActive) return 0x14;
			// bank1 scrolling and cutscene05 preserve normal Link's object.
			// A full warp or vehicle changes ownership independently and
			// must not be inferred from its presentation transition.
			bool retainsNormalObject = (_world.NativeCutsceneNormalSourceTransition || _world.NativeUnderwaterSourceFade || _world.NativePendingOrdinaryLinkWarp || _world.NativeTimeWarpSourceLink || _world.NativeStationaryArrivalNormalLink || _world.NativeRoomPackTransition ||
				_world.ScreenScrolling && (_inventory.RuntimeState.ReadField("wScrollMode") & 0x0e) != 0) &&
				!CompanionRideActive && (!MinecartRideActive && !RaftRideActive || NativeMountedLinkRetainsNormalObject);
			if (_world.IsTransitioning && !retainsNormalObject || TrampolineActive || _deathPending ||
				NativeNonNormalInteractionState || NativeUnrepresentedInteractionState) return null;
			return 1;
		}
	}

	// These special-object owners dispatch the same live D002-D006 register
	// bytes as their original routines. Other external cutscene presentation
	// controllers have not yet modeled the actual native handler.
	private bool NativeRegisterOwnedSpecialDispatch =>
		_inventory.RuntimeState.ReadWramByte(LinkIdAddress) == CutsceneLinkId &&
		(_agesLinkPathOwner is not null || _cutsceneControlOwner is TokayTheftEvent ||
		 _rescueWalk is not null || _captureRoom is not null) || SubrosianDanceActive;

	// Normal Link consumes the ID override / room initialization that
	// clears these physical registers. State01 does not rewrite them:
	// retain the real bytes, including values left by an earlier owner.
	private (int Substate, int Counter)? NativeNayruMotion =>
        NativeDispatchId == CutsceneLinkId && _externalNativeLinkOwner is NayruIntroEvent nayru
            ? nayru.ActiveNativeLinkMotion : null;

	private (int State, int Substate)? NativeNayruSceneDispatch =>
        NativeDispatchId == CutsceneLinkId && _externalNativeLinkOwner is NayruIntroEvent nayru
            ? nayru.NativeLinkSceneDispatch : null;

	// The Ages Impa subtypes have one external dispatch owner. Do not
	// reinterpret the request byte as a handler already admitted by the ROM.
	private (int Substate, int? Counter, bool AngleKnown, bool SpeedKnown)? NativeImpaLinkMotion
	{
		get
		{
			if (NativeDispatchId != CutsceneLinkId || _externalNativeLinkOwner is not ImpaIntroEvent impa ||
				_inventory.RuntimeState.ReadField("wLinkIDOverride") != 0) return null;
			return _inventory.RuntimeState.ReadWramByte(LinkSubIdAddress) switch
			{
				1 when impa.NativeEncounterLinkMotion is { } encounter =>
					(encounter.Substate, encounter.Counter, encounter.Substate >= 1, encounter.Substate >= 1),
				2 when impa.NativeStonePositioningMotion is { } stone =>
					(stone.Substate, stone.Counter, true, stone.SpeedKnown),
				6 when impa.NativeStonePushSubstate is int push => (push, null, true, true),
				_ => null
			};
		}
	}

	// These concrete source owners called linkCutscene_initOam_setVisible_incState
	// and their admitted state1 paths retain its physical visual registers.
	internal bool NativeCutsceneAppearancePublished => NativeLinkOamPublished &&
		(NativeImpaLinkMotion.HasValue || NativeSeasonsOpeningDispatch.HasValue || NativeAgesLinkPathCursor.HasValue ||
		 NativeDispatchId == CutsceneLinkId && !NativeExternalIdPending && NativeDispatchState == 1 &&
		 _externalNativeLinkOwner is NayruIntroEvent { NativeLinkAppearanceInitialized: true } || NativeDispatchId == CutsceneLinkId &&
		 _cutsceneControlOwner is TokayTheftEvent && _inventory.RuntimeState.ReadField("wLinkIDOverride") == 0 &&
		 _inventory.RuntimeState.ReadWramByte(LinkSubIdAddress) == 7 && NativeDispatchState == 1);

    // setLinkIDOverride clears only D002-D005. The pending Seasons dance
    // request keeps the prior normal Link palette and visibility until the
    // source special-object dispatch admits the replacement.
    // setLinkIDOverride does not touch the old normal body's appearance.
    // The old ID and cleared dispatch payload remain live until the next
    // original special-object visit consumes the request.
    internal bool NativePendingNormalIdOverride => NativeDispatchId == SpecialObjectId.Link &&
        (_inventory.RuntimeState.ReadField("wLinkIDOverride") & OverrideBit) != 0 && NativeDispatchState == 0;
    internal bool NativeSeasonsOpeningHandoffPending => NativeExternalIdPending &&
        _externalNativeLinkOwner is SeasonsOpeningLink && NativeDispatchId == SpecialObjectId.Link &&
        _inventory.RuntimeState.ReadWramByte(LinkSubIdAddress) is 1 or 2;
    internal bool NativeSeasonsDanceHandoffPending => NativeSeasonsOpeningHandoffPending &&
        _inventory.RuntimeState.ReadWramByte(LinkSubIdAddress) == 1;

    // loadingRoom cleared the D0 object; the first standing visit has
    // not yet installed the normal OAM and visibility registers.
    internal bool NativeClearedRoomLoadAppearance => _nativeRoomLoadStateZeroPending &&
        NativeDispatchId == SpecialObjectId.Link && NativeDispatchState == 0;

    internal int? NativeSeasonsDancePartnerPage => NativeSeasonsOpeningDispatch.HasValue &&
        _externalNativeLinkOwner is SeasonsOpeningLink opening ? opening.NativeDancePartnerPage : null;

    private (int Substate, int? Counter)? NativeSeasonsOpeningDispatch =>
        NativeDispatchId == CutsceneLinkId && _externalNativeLinkOwner is SeasonsOpeningLink opening &&
        _inventory.RuntimeState.ReadField("wLinkIDOverride") == 0 ? opening.NativeLinkDispatch : null;

    internal bool NativeFadeSourceOamRetained => NativeDispatchId == SpecialObjectId.Link &&
        _world.NativeLinkFadeSourceWarp && NativeLinkOamPublished;
	internal bool NativeTimeWarpRegistersRetained => NativeDispatchId == SpecialObjectId.Link &&
        _world.NativeTimeWarpArrivalRegisters.HasValue && NativeLinkOamPublished;
    private bool NativeNormalLinkRegisters => NativeDispatchId == SpecialObjectId.Link && NativeDispatchState == 1;
    internal bool NativeClearedRoomLoadWallProbe => _nativeRoomLoadStateZeroPending && NativeDispatchId == SpecialObjectId.Link && NativeWallProbeComparable;

	internal int? NativeDispatchSubId => NativePendingNormalIdOverride || NativeExternalIdPending || NativeTokayTheftHandoffPending || NativeRegisterOwnedSpecialDispatch || NativeNormalLinkRegisters || NativeImpaLinkMotion.HasValue || NativeSeasonsOpeningDispatch.HasValue ||
		(_externalNativeLinkOwner is NayruIntroEvent && NativeDispatchId == CutsceneLinkId)
		? _inventory.RuntimeState.ReadWramByte(LinkSubIdAddress) : null;

	internal int? NativeDispatchVar03 => NativePendingNormalIdOverride || NativeRegisterOwnedSpecialDispatch && _agesLinkPathOwner is not null ||
		NativeNormalLinkRegisters ? _inventory.RuntimeState.ReadWramByte(0xd003) : null;

	// Normal Link retains its actual D005 register through state01's early
	// returns; the forced handlers below own their own published substates.
	// Unrepresented script controls remain unknown.
	internal int? NativeDispatchSubstate(int state) => NativePendingNormalIdOverride || NativeExternalIdPending || NativeTokayTheftHandoffPending
        ? _inventory.RuntimeState.ReadWramByte(0xd005) : NativeImpaLinkMotion is { } impa ? impa.Substate :
        NativeSeasonsOpeningDispatch is { } opening ? opening.Substate :
        NativeNayruMotion is { } motion ? motion.Substate :
        NativeNayruSceneDispatch is { } scene ? scene.Substate : NativeClearedRoomLoadAppearance ? NativeLinkSubstate : NativeRegisterOwnedSpecialDispatch
		? NativeLinkSubstate : state switch
	{
		0x01 when NativeDispatchId == SpecialObjectId.Link => NativeLinkSubstate,
		0x02 or 0x04 or SpringLaunchState or 0x08 or 0x0b or BackgroundScrollState => NativeLinkSubstate,
		0x07 => _galeMenuReady || _galeReturning ? 2 : _galePending == 1 ? 0 : 1,
		0x09 when _ambiState >= 0 => _ambiState,
		WarpingState when NativeSummonedWarpRegistersRetained => NativeLinkSubstate,
		WarpingState when _world.NativeTimeWarpArrivalRegisters is { } timeWarp => timeWarp.Substate,
		WarpingState when _world.NativeWalkingWarpCounter.HasValue => 1,
        WarpingState when _world.NativeLinkFadeSourceWarp => _world.NativeWalkingFadeSourceSelected ? 1 : 0,
		WarpingState when _holeWarpActive || _subrosiaWarpActive ||
			_nativeRoomWarpFallAnimation && _roomWarpFallActive && !TrampolineActive => NativeLinkSubstate,
		0x0c when WallmasterGrabActive => _wallmasterGrabSubstate,
		0x0d when EnemyGrabActive => _enemyGrabSubstate,
		0x12 => _ledgeJumpState switch
		{
			LedgeJumpState.Airborne or LedgeJumpState.AirborneAfterScroll => 1,
			LedgeJumpState.AirborneBeforeScroll => 2,
			LedgeJumpState.WaitingForScroll or LedgeJumpState.LandingSetupAfterScroll => 3,
			_ => null
		},
		0x0f => _palaceTossSubstate,
		0x14 => _collapseSubstate,
		_ => null
	};

	private bool NativeNormalSwimmingRegisters => NativeNormalLinkRegisters &&
		!CompanionRideActive && !MinecartRideActive && !RaftRideActive;

	internal int? NativeDispatchCounter1(int state) => NativeImpaLinkMotion is { } impa ? impa.Counter :
        NativeSeasonsOpeningDispatch is { } opening ? opening.Counter :
        NativeNayruMotion is { } motion ? motion.Counter :
        NativeNayruSceneDispatch.HasValue ? null : NativeRegisterOwnedSpecialDispatch
		? state == 1 && (_cutsceneControlOwner is TokayTheftEvent ||
			MoblinCaptureActive && NativeLinkSubstate is 1 or 2 or 4) ? NativeLinkCounter : null
		: state switch
	{
		// The native swim entry and flipper stroke share counter1. The
		// active movement owner holds the actual countdown; idle retained
		// bytes outside that handler remain unrepresented.
		0x01 when NativeNormalSwimmingRegisters && TopDownSwimmingState == 2 && !TopDownAirborne => TopDownSwimmingEntryCounter,
		0x01 when NativeNormalSwimmingRegisters && TopDownSwimmingState == 3 && !TopDownAirborne &&
			!HasMermaidSuit && TopDownSwimBurstState != 0 => TopDownSwimBurstCounter,
		0x01 when NativeNormalSwimmingRegisters && SideScrollSwimmingState == 2 && !SideScrollAirborne &&
			!HasMermaidSuit && SideScrollSwimBurstState != 0 => SideScrollSwimBurstCounter,
		0x02 when NativeLinkSubstate is 2 or 3 => NativeLinkCounter,
		SpringLaunchState when NativeLinkSubstate is >= 1 and <= 3 => NativeLinkCounter,
		0x0b when NativeLinkSubstate == 1 => NativeLinkCounter,
		0x09 when _ambiState is >= 1 and <= 5 => _ambiCounter,
		WarpingState when _world.NativeTimeWarpArrivalRegisters is { } timeWarp => timeWarp.Counter,
		WarpingState when _world.NativeWalkingWarpCounter is int warpCounter => warpCounter,
        WarpingState when _world.NativeWalkingFadeSourceSelected => 0,
		WarpingState when _nativeRoomWarpFallAnimation && _roomWarpFallCollapsed && !TrampolineActive => NativeLinkCounter,
		WarpingState when _subrosiaWarpActive && NativeLinkSubstate is 1 or 3 or 5 => NativeLinkCounter,
		0x0f when _palaceTossSubstate is 1 or 2 => _palaceTossCounter,
		0x14 when _collapseSubstate == 1 => _collapseCounter,
		_ => null
	};

	private bool _nativeMermaidImpulsePublished, _nativeSideMermaidImpulsePublished;
	// linkUpdateVelocity@mermaidSuit updates $3e during actual movement.
	// Only compare the admitted owner; a dry/other handler can retain a
	// byte without consuming the Mermaid impulse.
	internal int? NativeMermaidImpulse => !NativeNormalSwimmingRegisters ? null :
		_nativeSideMermaidImpulsePublished ? _sideScrollMermaidImpulseCounter :
		_nativeMermaidImpulsePublished ? _topDownMermaidImpulseCounter : null;

	private bool _nativeFlipperStrokePublished;
	private void PublishNativeFlipperStroke(int state)
	{
		_inventory.RuntimeState.SetWramByte(0xd035, checked((byte)state));
		_nativeFlipperStrokePublished = true;
	}

	// A previous source write to $35 survives ordinary ground and state08
	// no-write visits; it is not the reset value of a presentation swim mode.
	internal int? NativeRetainedFlipperStroke => _nativeFlipperStrokePublished &&
		NativeDispatchId == SpecialObjectId.Link && NativeDispatchState is 1 or 8 &&
		!NativeRegisterOwnedSpecialDispatch && !CompanionRideActive && !MinecartRideActive && !RaftRideActive
		? _inventory.RuntimeState.ReadWramByte(0xd035) : null;

	// linkUpdateFlippersSpeed dispatches on $35; linkSetSwimmingSpeed
	// initializes it at water entry. The normal Mermaid handler is distinct.
	internal int? NativeFlipperStrokeState => !NativeRegisterOwnedSpecialDispatch && NativeNormalSwimmingRegisters && !HasMermaidSuit
		? TopDownSwimmingState is 2 or 3 && !TopDownAirborne ? TopDownSwimBurstState
		: SideScrollSwimmingState == 2 && !SideScrollAirborne ? SideScrollSwimBurstState : null
		: null;

	// The native convergence routine uses speedTmp, var12 and var13.
	// During an admitted ordinary Flippers swim these are the actual
	// target speed, phase countdown and interval consumed by movement.
	internal (int TargetSpeed, int Phase, int Interval)? NativeFlipperConvergence =>
		NativeFlipperStrokeState is null ? null :
		TopDownSwimmingState is 2 or 3 && !TopDownAirborne
			? (_topDownSwimTargetSpeedRaw, _topDownSwimVelocityCounter, _topDownSwimmingData.Parameters.VelocityInterval)
			: (_sideScrollTargetSpeedRaw, _sideScrollVelocityCounter, _sideScrollVelocityInterval);

	// updateLinkSpeed_withParam always writes speedTmp on an admitted
	// ground movement visit. var12/13 belong to the live icy/underwater
	// convergence handler; normal terrain can retain them from other owners.
	internal int? NativeGroundTargetSpeed => (NativeNormalSwimmingRegisters ||
		NativeDispatchId == SpecialObjectId.Link && NativeDispatchState == 0x0b && NativeLinkSubstate == 1) &&
		!NativeRegisterOwnedSpecialDispatch && _nativeGroundTargetPublished && !TopDownAirborne
			? _topDownMovementTargetSpeedRaw : null;

	internal int? NativeGroundTerrainMode => NativeGroundTargetSpeed is not null ? _topDownMovementTerrainMode : null;

	internal (int Phase, int Interval)? NativeGroundConvergence => NativeGroundTargetSpeed is not null &&
		_nativeGroundConvergencePublished
			? (_topDownMovementVelocityCounter, _topDownMovementVelocityInterval) : null;

	private bool _nativeSideScrollTargetPublished;
	private bool _nativeSideScrollIcePublished;
	internal (int TargetSpeed, int TerrainMode)? NativeSideScrollTarget => NativeNormalSwimmingRegisters &&
		!NativeRegisterOwnedSpecialDispatch && _nativeSideScrollTargetPublished && _nativeSideScrollMotionPublished
		? (_sideScrollTargetSpeedRaw, _nativeSideScrollIcePublished ? 0x88 : 0) : null;
	internal (int Phase, int Interval)? NativeSideScrollGroundConvergence =>
		NativeSideScrollTarget is not null && _nativeSideScrollIcePublished
			? (_sideScrollVelocityCounter, _sideScrollVelocityInterval) : null;

	// Normal ground velocity and the shared forced movement handlers own
	// the actual planar angle/speed. Other movement modes use different
	// source registers or have not yet modeled their retained raw bytes.
	internal bool NativePlanarMotionPublished => _nativePlanarMotionPublished;
	internal bool NativeNormalMotionPublished =>
		_nativePlanarMotionPublished || _nativeSideScrollMotionPublished || _nativeSwimmingMotionPublished;
	private bool NativeNayruPlanarMotion => NativeNayruMotion is { } motion &&
        (NativeDispatchSubId == 3 && motion.Substate >= 5 || NativeDispatchSubId == 4 && motion.Substate >= 3);

	internal int? NativeDispatchAngle(int state) => state == 0 && _nativeRoomLoadStateZeroPending &&
        NativeDispatchId == SpecialObjectId.Link && _nativePlanarMotionPublished ? NativePlanarAngle : NativeSeasonsOpeningDispatch.HasValue &&
        _externalNativeLinkOwner is SeasonsOpeningLink opening && opening.NativePlanarMotion is { } planar ? planar.Angle :
        NativeImpaLinkMotion is { } impa
        ? impa.AngleKnown ? NativePlanarAngle : null : NativeNayruMotion.HasValue ? NativeNayruPlanarMotion ? NativePlanarAngle : null :
        NativeNayruSceneDispatch.HasValue ? null : NativeRegisterOwnedSpecialDispatch
		? state == 1 && _agesLinkPathOwner is not null ? _inventory.RuntimeState.ReadWramByte(0xd009) : null
		: state == WarpingState && (_world.NativeWalkingWarpCounter.HasValue || _world.NativeWalkingFadeSourceSelected || _world.NativeTimeWarpArrivalMotionOwner && _nativePlanarMotionPublished) ? NativePlanarAngle
		: state == 7 && NativeGaleRegistersRetained ? NativePlanarAngle
		: state == 0x12 && _ledgeJumpState != LedgeJumpState.None ? AngleForVector(_ledgeDirection)
		// specialObjectSetCoordinatesToRespawnYX cancels the real movement
		// angle on the coordinate-copy visit, not on request selection.
		: (state == 2 && NativeLinkSubstate is 2 or 3 && _nativeRespawnAnglePublished ||
            state == 1 && _nativeRespawnTerminalAngle)
			? (_world.SideScrolling ? _sideScrollAngle : _topDownMovementAngle)
		: state is 1 or 4 or 8 && _nativeSideScrollMotionPublished ? _sideScrollAngle
		: state is 1 or 4 or 8 && _nativeSwimmingMotionPublished ? _topDownSwimAngle
		: state is 1 or 4 or 8 && _nativePlanarMotionPublished ||
			state == 0x0b && (NativeLinkSubstate == 1 || _nativePlanarMotionPublished) ||
			state == SpringLaunchState && NativeLinkSubstate != 0 ? NativePlanarAngle : null;
	internal int? NativeDispatchSpeed(int state) => state == 0 && _nativeRoomLoadStateZeroPending &&
        NativeDispatchId == SpecialObjectId.Link && _nativePlanarMotionPublished ? NativePlanarSpeed : NativeSeasonsOpeningDispatch.HasValue &&
        _externalNativeLinkOwner is SeasonsOpeningLink opening && opening.NativePlanarMotion is { } planar ? planar.Speed :
        NativeImpaLinkMotion is { } impa
        ? impa.SpeedKnown ? NativePlanarSpeed : null : NativeNayruMotion.HasValue ? NativeNayruPlanarMotion ? NativePlanarSpeed : null :
        NativeNayruSceneDispatch.HasValue ? null : NativeRegisterOwnedSpecialDispatch
		? state == 1 && _agesLinkPathOwner is not null ? _inventory.RuntimeState.ReadWramByte(0xd010) : null
		: state == WarpingState && (_world.NativeWalkingWarpCounter.HasValue || _world.NativeWalkingFadeSourceSelected || _world.NativeTimeWarpArrivalMotionOwner && _nativePlanarMotionPublished) ? NativePlanarSpeed
		: state == 7 && NativeGaleRegistersRetained ? NativePlanarSpeed
		: state == 0x12 && _ledgeJumpState != LedgeJumpState.None ? _ledgeSpeedRaw
        : state == 1 && _nativeDrowningEntrySpeedPublished ? NativePlanarSpeed
		: state is 1 or 4 or 8 && _nativeSideScrollMotionPublished ? _sideScrollSpeedRaw
		: state is 1 or 4 or 8 && _nativeSwimmingMotionPublished ? _topDownSwimSpeedRaw
		: state is 1 or 4 or 8 && _nativePlanarMotionPublished ||
			state == 0x0b && (NativeLinkSubstate == 1 || _nativePlanarMotionPublished) ||
			state == SpringLaunchState && NativeLinkSubstate != 0 ? NativePlanarSpeed : null;

	// Link's movement handlers own different managed vertical-velocity
	// registers. Only publish the currently represented airborne owner:
	// grounded and scripted states can retain a previous physical speedZ.
	internal int? NativeDispatchSpeedZ(int state)
	{
        if (NativeSeasonsOpeningDispatch.HasValue && _externalNativeLinkOwner is SeasonsOpeningLink opening)
            return opening.NativeVerticalSpeed;
		if (NativeDispatchId != SpecialObjectId.Link) return null;
		if (state == 0x12 && _ledgeJumpState != LedgeJumpState.None) return _ledgeSpeedZ;
		if (state == WarpingState)
		{
			if (NativeSummonedWarpRegistersRetained && _newGameSlowFalling)
				return _newGameFallSpeedZ;
			if (_nativeRoomWarpFallAnimation && _roomWarpFallActive && !_roomWarpFallCollapsed && !TrampolineActive)
				return _roomWarpFallSpeedZ;
			if (_subrosiaWarpActive && NativeLinkSubstate is 1 or 2 or 5 or 6)
				return unchecked((short)(_inventory.RuntimeState.ReadWramByte(0xd014) |
					_inventory.RuntimeState.ReadWramByte(0xd015) << 8));
		}
		if (state != 1 || _companionJumpControlled || _minecartJumpControlled ||
			_companionRideControlled || _minecartRideControlled || _raftRideControlled) return null;
		if (_world.SideScrolling) return _sideScrollAirborne ? _sideScrollSpeedZ : null;
		return _topDownAirborne ? _topDownAirSpeedZ : null;
	}

	internal void RequestWallSquish(int pushAngle, string source)
	{
		try
		{
			if (!NativeNormalStateForInteraction) return;
			// these owners publish wLinkForceState before Link consumes it.
			if (_enemyGrabRequested || _galePending == 2 || _inventory.RuntimeState.ReadField("wLinkForceState")==8 || _sideScrollSquishPending ||
				_topDownDrownPhase == 1 || ForcedRespawnRequested || _getItemStatePhase == 1)
				return;
			// interactiondc_subid17 does not read wLinkDeathTrigger. A lethal
			// hit after Link's update may therefore leave this request pending.
			// linkState01 checks death before checkLinkForceState: dying wins
			// without consuming the request (AdvancePhysics preserves it too).
			_sideScrollSquishVertical = (pushAngle & 8) == 0;
			_sideScrollSquishPending = true;
		}
		catch (NotSupportedException error)
		{
			throw new NotSupportedException($"INTERAC $dc:$17 at {source}: {error.Message}", error);
		}
	}

	internal bool NativeInAirForInteraction
	{
		get
		{
			// State12 retains wLinkInAir=$81 through both halves of a scroll.
			if (_ledgeJumpState != LedgeJumpState.None) return true;
			if (_world.SideScrolling ||
				_companionJumpControlled || _minecartJumpControlled ||
				_newGameSlowFalling || _roomWarpFallActive)
				throw new NotSupportedException("INTERAC$33 wLinkInAir gate reached an unrepresented airborne control mode.");
			// linkUpdateInAir adopts negative zh only when Link runs. A
			// frozen scripted lift must not change the existing in-air byte.
			return _topDownAirborne;
		}
	}
}
