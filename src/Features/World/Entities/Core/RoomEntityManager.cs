
namespace Oracles;

/// <summary>Owns active and outgoing object slots. The selected game's factory supplies their contents.</summary>
public sealed partial class RoomEntityManager : IDisposable
{
	private readonly NativeAButtonList _aButtons;
	internal string AssetRoot { get; }
	private readonly IRoomEntityFactory _factory;

	internal RoomEntityManager(Node worldRoot, string assetRoot,
		Func<RoomEntityManager, IRoomEntityFactory> createFactory, OracleRandom random,
		OracleSaveData? saveData, OracleRuntimeState runtimeState, InventoryState? inventory,
		TreasureDatabase treasures, ItemDropDatabase? itemDrops = null, Func<long>? animationTick = null)
	{
		OracleGame game = OracleAssetPack.GameFor(assetRoot);
		if (runtimeState.Game != game || saveData is not null && saveData.Game != game ||
			inventory is not null && inventory.AssetRoot != assetRoot || treasures.AssetRoot != assetRoot ||
			itemDrops is not null && itemDrops.AssetRoot != assetRoot)
			throw new ArgumentException("Entity content, save, inventory and runtime state must belong to the same game.");
		_worldRoot = worldRoot;
		AssetRoot = assetRoot;
		_random = random;
		_itemDrops = itemDrops;
		_saveData = saveData;
		_inventory = inventory;
		_treasures = treasures;
		_runtimeState = runtimeState;
		EnemySlots = new(runtimeState);
		PartSlots = new(runtimeState);
		_dynamicItems = new(runtimeState);
		_aButtons = new(runtimeState);
		InteractionSlots = new(() => _enemyFrameCounter, entity => RetireFinishedInteraction(entity));
		_platformRiding = new(runtimeState, NativeRiderPage);
		_bossShutterSignal = new(runtimeState);
		_bossEntryRequest = new(runtimeState);
		_animationTick = animationTick ?? (() => 0);
		_factory = createFactory(this);
		if (_factory.AssetRoot != assetRoot)
			throw new ArgumentException("The entity factory must match the selected game content pack.");
		_random.BindPlacementMemory(_runtimeState);
		if (_saveData is not null) _saveData.Changed += RefreshNpcState;
		_runtimeState.Changed += RefreshNpcState;
	}

	private DiggingEnemyDatabase? _diggingEnemiesSourceCache;
	internal DiggingEnemyDatabase DiggingEnemies => _diggingEnemiesSourceCache ??= new(AssetRoot);
	internal void SpawnDiggingEnemy(int roll, int subId, Vector2 position)
	{
		if (_runtimeState.ReadField("wDiggingUpEnemiesForbidden") != 0) return;
		TryAllocateEnemy(_ => _factory.Create(new DiggingEnemySpawn(roll,subId,position),_roomForActiveEntities));
	}
	private readonly MovingPlatformRidingState _platformRiding;
	private byte NativeRiderPage(IRoomEntity entity)
	{
		int slot = EnemySlots.IndexOf(entity);
		if (slot < 0) slot = InteractionSlots.IndexOf(entity);
		if (slot < 0) slot = PartSlots.IndexOf(entity);
		return slot < 0 ? (byte)0 : checked((byte)(0xd0 + slot));
	}
	private readonly List<INativeBraceletRoomEntity> _grabbableObjects = new(8);
	internal bool ReservedBraceletChildActive => _activeEntities.OfType<IBraceletChildRoomEntity>()
		.Any(child => child.ReservedBraceletChildActive);
	internal NativeBraceletChildMotion? ReservedNativeBraceletMotion => _activeEntities.OfType<IBraceletChildRoomEntity>()
		.SingleOrDefault(child => child.ReservedBraceletChildActive)?.NativeMotion;
	internal BraceletController? Bracelet { get; set; }
	internal void WriteReservedBraceletAngle(int angle)
	{
		// failed getFreeItemSlot returns HL=$dc00. The unchecked Shooter
		// writes ITEM C's angle before its later physical-item update.
		var child = _activeEntities.OfType<IBraceletChildRoomEntity>().SingleOrDefault(child => child.ReservedBraceletChildActive);
		if (child is not null) child.WriteReservedBraceletAngle(angle);
		else if (Bracelet?.LiftedObject is { } tile) tile.WriteNativeAngle(angle);
		// with no live ITEM C, the byte has no consumer. itemCreateChildWithID
		// copies Link's direction/angle before a later child can move.
	}
	// Managed, currently rejected NPC presentations do not own a native
	// interaction slot and must not keep an object graphics header leased.
	private IEnumerable<IRoomEntity> NativeGraphicsOwners() => _activeEntities.Concat(_outgoingEntities)
		.Where(entity => entity.NativePool != NativeObjectPool.Interaction || InteractionSlots.IndexOf(entity) >= 0);

	internal void RefreshRoomObjectGraphicsOwners()
	{
		foreach (byte _ in RunRoomObjectGraphicsRefresh()) { }
	}

	internal IEnumerable<byte> RunRoomObjectGraphicsRefresh()
	{
		// cutscene00's final native refresh scans every live object's declared
		// identity, including controllers that never initialize graphics.
		ObjectGraphics.RefreshRoomOwners(NativeGraphicsOwners(), scanDeclared: true);
		// refreshObjectGfx_body marks live identities before installing
		// extra headers. The newly loaded chain stays pinned until a later refresh.
		ObjectGraphics.RefreshNativeUsage();
		foreach (byte header in ObjectGraphics.RunPendingExtraGraphics()) yield return header;
		_runtimeState.SetField("wLoadedTreeGfxIndex", 0);
	}

	/// <summary>Ends the player-visible lifetime of signals before the room object walk.</summary>
	internal void ClearSignalsAfterPlayer()
	{
		_grabbableObjects.Clear();
		_runtimeState.SetField("wcc67", 0); // specialObjects.s clears the throw gate after Link.
		foreach (var entity in _activeEntities.OfType<IAfterPlayerUpdateRoomEntity>())
			entity.AfterPlayerUpdate();
	}
	private void PublishGrabbableObject(INativeBraceletRoomEntity entity)
	{
		if (_grabbableObjects.Count < 8) _grabbableObjects.Add(entity);
	}
	internal void UpdateHeldObjectPosition(Player player)
	{
		// updateGrabbedObjectPosition runs even while updateItems is frozen
		// by wScrollMode $08. Held ITEM$03 keeps enabled=$03 in the old set.
		// ITEM$16 also copies the current Link animation here, after the parent visit.
		Bracelet?.UpdateHeldPosition(player);
		foreach (var entity in _activeEntities.Concat(_outgoingEntities).OfType<IHeldObjectPositionRoomEntity>())
			entity.UpdateHeldPosition(player);
	}
	internal PegasusDustRoomEntity? ReservedPegasusDust => _activeEntities.Concat(_outgoingEntities)
		.OfType<PegasusDustRoomEntity>().SingleOrDefault(dust => !dust.Finished);
	internal void RequestPegasusDust(PegasusSeedState pegasus, bool signal)
	{
		var dust = _activeEntities.OfType<PegasusDustRoomEntity>().FirstOrDefault(d => !d.Finished);
		if (dust is null) { dust = new PegasusDustRoomEntity(pegasus); AddEntity(dust); }
		if (signal) dust.Signal();
	}
	internal void RequestSound(int sound) => OnSoundRequested(sound);
	internal Action<NpcCharacter> InitializePirateCaptain { get; set; } = null!;
	internal Action UpdatePirateCaptain { get; set; } = null!;
	internal PushBlockController? ReservedPushBlock { get; set; }
	internal DungeonKeyDoorController? ReservedKeyDoor { get; set; }
	internal bool RoomPaletteThreadActive =>
		_activeEntities.OfType<DarkRoomHandlerRoomEntity>().Any(handler => handler.State.FadeActive);
	internal bool DoorPaletteFadeActive => PaletteFadeActiveSource() || RoomPaletteThreadActive;
	internal bool TryCreateSynchronizedBlock(byte position,int angle)
	{
		if (InteractionSlots.FindFree() < 0) return false;
		var actor = (ReservedPushBlock ?? throw new InvalidOperationException("INTERAC $bd has no reserved $14 owner."))
			.CreateSynchronizedController();
		actor.Name = $"SynchronizedPushBlock_{position:x2}";
		AddEntity(new SynchronizedPushBlockRoomEntity(actor,position,angle,() => _inventory?.BraceletLevel ?? 0));
		return true;
	}
	internal EnemySlotPool EnemySlots { get; }
	private readonly DynamicItemSlotPool _dynamicItems;
	internal bool DynamicItemSlotAvailable => _dynamicItems.FindFree() >= 0;
	internal int FreeDynamicItemSlots => _dynamicItems.FreeCount;
	internal int DynamicItemSlotOf(IRoomEntity entity) => _dynamicItems.SlotOf(entity);
	internal int DynamicItemPageOfPresentation(Node2D presentation)
	{
		for (int page = 0xd7; page <= 0xdb; page++)
			if (_dynamicItems.InspectSlot(page) is { Owner: IRoomEntity owner } &&
				ReferenceEquals(owner.PresentationNode, presentation)) return page;
		throw new InvalidOperationException("The spawned item has no physical dynamic page.");
	}
	internal (object Owner, int Id)? InspectDynamicItemSlot(int page) => _dynamicItems.InspectSlot(page);
	internal bool NativeDynamicItemEnabledKnown(int page, object owner) => _dynamicItems.NativeEnabledKnown(page, owner);
	internal T? TryCreateNativeItem<T>(Func<T> create) where T : class, INativeItemRoomEntity =>
		DynamicItemSlotAvailable ? (T)AddEntity(create()) : null;
	internal bool TryAllocateSwitchHookChain(SwitchHookItem owner)
	{
		int page = _dynamicItems.TryAllocate(owner,0x0b,()=>SwitchHook?.Item==owner && owner.ChainAllocated);
		if (page < 0) return false;
		// switchHook.s @noCollisionWithTile writes enabled=$01 after
		// getFreeItemSlot returns; the chain retains it until deletion.
		_dynamicItems.BindNativeEnabled(page,owner)(0xff,1);
		return true;
	}

	private static int DynamicItemId(IRoomEntity entity) => entity switch
	{
		INativeItemRoomEntity item => item.NativeItemId,
		EmberSeedRoomEntity { IsFlamePart:true } => -1,
		ISeedProjectileRoomEntity seed => seed.SeedItem,
		SwordBeamRoomEntity => 0x27,
		RickyTornadoRoomEntity => 0x2a,
		SomariaBlockRoomEntity => 0x18,
		BoomerangRoomEntity => 0x06,
		BombchuRoomEntity => 0x0d,
		_ when entity.PresentationNode is BombEffect => 0x03,
		_ => -1
	};
	private static bool ItemSetupPending(IRoomEntity entity) => entity is INativeItemRoomEntity item
		? item.NativeInitializationPending : entity.PresentationNode switch
	{
		ICompanionWeaponRoomEntity weapon => weapon.InitializationPending,
		BombEffect bomb => bomb.SetupPending,
		SwordBeamEffect beam => !beam.Initialized,
		RickyTornadoRoomEntity tornado => !tornado.CollisionEnabled && !tornado.Finished,
		EmberSeedEffect seed => seed.State == EmberState.Initializing,
		SomariaBlock block => block.State == 0,
		BoomerangItem boomerang => boomerang.State == 0,
		_ => false
	};
	private readonly HashSet<IRoomEntity> _updatedEntitiesThisFrame = new();
	private readonly HashSet<IRoomEntity> _specialObjectsUpdatedBeforePlayer = new();
	private bool _specialObjectPassVisited, _nativeEntityWalkActive;
	internal bool ReconstructingDebugObjects { get; private set; }
	private TimeWarpLandingDatabase? _companionSolidPositions;

	internal BombchuTarget? BombchuTargetAt(int slot, bool requireVisible = false)
	{
		IRoomEntity? entity = EnemySlots.Resolve(slot);
		if (entity is null) return null;
		// scan checks visibility before reading the ID/health/radii. Invisible
		// ENEMY$59 producers never require a target projection for capture.
		// Retained relatedObj2 reads still follow the current slot occupant.
		if (requireVisible && entity.PresentationNode?.Visible != true) return null;
		return entity is IBombchuTargetRoomEntity target ? target.BombchuTarget :
			throw new NotSupportedException($"bombchuCheckForEnemyTarget: ENEMY slot $d{slot:x1}:80 in room " +
				$"${_roomForActiveEntities.Group:x1}:${_roomForActiveEntities.Id:x2} ({entity.GetType().Name}) has no native ID/health/radius owner.");
	}

	internal bool MaplePresent() => _activeEntities.Any(
		entity => entity is MapleEncounterRoomEntity { Finished: false });

	// getFreeEnemySlot[_uncounted] scans the live pool. In particular, a
	// later slot freed during this pass cannot satisfy an earlier request.
	internal IRoomEntity? TryAllocateEnemy(Func<int, IRoomEntity> create, byte? nativeEnabled = null)
	{
		int slot = EnemySlots.FindFree();
		if (slot < 0) return null;
		IRoomEntity entity = create(slot);
		EnemySlots.Bind(entity, slot);
		if (nativeEnabled is byte enabled) EnemySlots.PublishNativeEnabled(slot, enabled);
		return AddEntity(entity);
	}
	internal bool TryCreateEnemy(RoomEntitySpawn spawn) => TryCreateEnemyEntity(spawn) is not null;

	internal void MergeTwinrova(TwinrovaCharacter parent)
	{
		// twinrova_state10@substate7 deliberately starts above its own page.
		// Unlike getFreeEnemySlot it neither scans lower slots nor increments
		// wNumEnemies. The parent's slot remains occupied during this scan.
		if (parent.Slot == 15)
			throw new NotSupportedException("twinrova_state10@substate7: parent $df80 scans outside the native enemy pool at $e080.");
		int slot = EnemySlots.FindFree(parent.Slot + 1);
		if (slot < 0) return;
		byte count = (byte)RoomEnemyCount;
		var merged = new MergedTwinrovaRoomEntity(new(parent.World, parent.Position, parent.ZFixed));
		EnemySlots.Bind(merged, slot); AddEntity(merged);
		RuntimeState.SetField("wLoadedTreeGfxIndex", 1);
		parent.DeleteNative(); SetNativeRoomEnemyCount(count);
	}

	private IRoomEntity? TryCreateEnemyEntity(RoomEntitySpawn spawn)
	{
		if (spawn is ArmosSpawnerSpawn)
		{
			// Moonlit's nested objectDataOp7 has flags $00, not an
			// ecom_spawnEnemy child. Allocate its real checked index
			// before testing free capacity, just like parseGivenObjectData.
			int index=NextKillableEnemyIndex(0);
			if (WasKilledDuringPlacement(index)) return null;
			return TryAllocateEnemy(_ => _factory.Create(spawn,_roomForActiveEntities), (byte)(1 | (index << 4)));
		}
		return TryAllocateEnemy(_ => _factory.Create(spawn, _roomForActiveEntities),
			spawn switch
			{
				GelSpawn gel => gel.NativeEnabled,
				MoldormChildSpawn moldorm => moldorm.NativeEnabled,
				BariChildSpawn bari => bari.NativeEnabled, // actual parent's full enabled byte
				FireballShooterChildSpawn or ShadowHagBugSpawn => 1, // ecom_spawnUncountedEnemyWithSubid01
				FlyingTileSpawn or GiantGhiniChildSpawn => 1, // ecom_spawnEnemyWithSubid01
				ArmosSpawn => 1, // armos_spawnArmosAtPosition -> ecom_spawnEnemyWithSubid01
				EnemySlotSpawn allocated => allocated.NativeAllocationEnabled,
				_ => null
			});
	}
	public event Action<int, OracleRoomData>? RoomEntitiesLoaded;
	internal event Action<int, OracleRoomData>? RoomInitializing;
	internal event Action<int, OracleRoomData>? RoomInitialized;
	internal event Action<int, int>? NativeMusicSelectionRequested;
	internal void RequestNativeMusicSelection(int roomMusic, int activeMusic) =>
		NativeMusicSelectionRequested?.Invoke(roomMusic, activeMusic);
	public event Action<TimePortal>? TimePortalEntered;
	internal event Action<int, string>? DungeonEntranceTriggered;
	internal event Action? DeathRespawnPointRequested;
	internal void RecordDeathRespawnPoint() => (DeathRespawnPointRequested ??
		throw new InvalidOperationException("finalDungeonEnergy.s:$b5:$00 requires the authoritative death-respawn owner."))();
	internal event Action<Warp>? RoomWarpRequested;
	internal event Action<GroundTreasurePickup, Player>? GroundTreasureCollected;
	internal event Action<
		GroundTreasurePickup,
		TreasureObjectRecord,
		Player>? GroundTreasureDialogueRequested;
	internal event Action<GashaSpotInteraction, Player>? GashaInteractionRequested;
	internal event Action<GashaSpotInteraction, Player>? GashaNutCaught;
	internal event Action<ObjectFellInHoleKind>? ObjectFellInHole;
	internal event Action<DungeonEssence, Player>? DungeonEssenceTriggered;
	internal event Action? WallRetractionTriggered;
	internal Action<int>? TwinrovaCutscene { get; set; }
	internal Action<bool, int,int>? TwinrovaFade { get; set; }
	internal Action<int>? TwinrovaArena { get; set; }
	internal Action<TwinrovaCharacter>? TwinrovaMerged { get; set; }
	internal Action? RoomOfRitesCollapse {get;set;}
	internal IRoomEntity? TryCreateExclamation(Vector2 position,int duration) =>
		TryCreateInteractionEntity(new ExclamationMarkSpawn(position,Duration:duration));
	internal void OnWallRetractionTriggered() => WallRetractionTriggered?.Invoke();
	internal event Action<int, string, Vector2>? RoomEntityDialogueRequested;
	internal event Action<int, string, Player>? MapleDialogueRequested;
	internal event Action<MapleItemRecord, Player>? MapleItemCollected;
	internal event Action<int, string, Vector2>? SeedTreeMessageRequested;
	internal event Action<int, string, Vector2>? OwlStatueMessageRequested;
	public event Action<int>? SoundRequested;
	internal event Action<int>? NativeSoundRequested;
	internal event Action<int>? NativeActiveMusicWritten;
	internal Func<int> NativeActiveMusicSource { get; set; } = () =>
		throw new InvalidOperationException("wActiveMusic has no sound owner.");
	internal Func<int> NativeRoomMusicSource { get; set; } = () =>
		throw new InvalidOperationException("wActiveMusic2 has no sound owner.");
	internal void OnNativeSoundRequested(int sound) => NativeSoundRequested?.Invoke(sound);
	internal void SetNativeActiveMusic(int music) => NativeActiveMusicWritten?.Invoke(music);
	internal event Action<int, byte>? NativeChannelVolumeWritten;
	internal event Action<int, byte>? NativeSoundAllocationAliasWritten;
	internal Func<int, byte> NativeSoundAllocationAliasSource { get; set; } = address =>
		throw new InvalidOperationException($"Allocation failure alias ${address:x4} has no authoritative sound owner.");
	internal void WriteSoundAllocationAlias(int address, byte value)
	{
		if (NativeSoundAllocationAliasWritten is null)
			throw new InvalidOperationException($"Allocation failure alias ${address:x4} has no authoritative sound owner.");
		NativeSoundAllocationAliasWritten(address, value);
	}
	public event Action<int, int>? RoomMusicRequested;
	public event Action? RoomTileChanged;
	public event Action? EnemyDefeated;
	public event Action<Vector2>? ScreenShakeChanged;
	internal event Action<int, int>? ScreenWaveRequested;
	internal void RequestScreenWave(int amplitude, int phase) => ScreenWaveRequested?.Invoke(amplitude, phase);
	private readonly Node _worldRoot;
	private readonly OracleRandom _random;
	private readonly ItemDropDatabase? _itemDrops;
	private readonly OracleSaveData? _saveData;
	private readonly InventoryState? _inventory;
	private readonly TreasureDatabase _treasures;
	private readonly OracleRuntimeState _runtimeState;
	private readonly Func<long> _animationTick;
	private readonly RecentEnemyDefeats _recentEnemyDefeats = new();
	private byte _activeTriggers;
	private readonly List<IRoomEntity> _activeEntities = new();
	private readonly List<IRoomEntity> _outgoingEntities = new();
	private readonly List<RoomEntitySpawn> _pendingSpawns = new();
	internal PartSlotPool PartSlots { get; }
	// enemyCreateDeathPuff leaves wNumEnemies unreleased if PART allocation
	// fails. No live entity then owns that count; room loading clears it.
	private int _unreleasedEnemyCounts;
	private int _enemyCountOffset;
	internal InteractionSlotPool InteractionSlots { get; }
	private readonly Dictionary<NpcCharacter, INpcTalkLifecycle>
		_npcTalkLifecycles = new(ReferenceEqualityComparer.Instance);
	private Warp? _pendingRoomWarp;
	private OracleRoomData _roomForActiveEntities = null!;
	private bool _screenTransitionActive;
	private readonly HashSet<IRoomEntity> _scrollInitialized = new();
	private Vector2 _incomingTransitionDrawOffset;
	private double _enemyFrameAccumulator;
	private double _screenTransitionFrameAccumulator;
	private int _enemyFrameCounter
	{
		get => _runtimeState.FrameCounter;
		set => _runtimeState.FrameCounter = checked((byte)value);
	}
	private int _screenShakeCounter;
	private int _horizontalScreenShakeCounter;
	private int _screenShakeMagnitude;
	private bool _linkCollisionsAndMenuDisabled
	{
		get => _runtimeState.ReadField("wDisableLinkCollisionsAndMenu")!=0;
		set => _runtimeState.SetField("wDisableLinkCollisionsAndMenu",value?(byte)1:(byte)0);
	}
	private bool _smogLinkAndMenuLocked;
	private readonly BossShutterSignal _bossShutterSignal;
	private readonly BossEntryRequest _bossEntryRequest;
	internal byte BossEntrySignal => _bossShutterSignal.Value;
	private bool _disposed;
	private Color[,]? _preShockBackgroundPalettes;
	private IReadOnlyDictionary<int, Color[]>? _activeObjectPaletteOverride;

	internal void UpdateElectricShockPresentation(int counter)
	{
		if (counter == 0x2d)
			_preShockBackgroundPalettes = _roomForActiveEntities.BackgroundPalettes.Capture();
		if (counter != 0 && (counter & 7) != 0) return;
		if (_preShockBackgroundPalettes is null) return;
		if ((counter & 8) == 0)
		{
			_roomForActiveEntities.BackgroundPalettes.Restore(_preShockBackgroundPalettes);
			_activeObjectPaletteOverride = null;
		}
		else
		{
			_roomForActiveEntities.BackgroundPalettes.Restore(ElectricShockPalette.For(AssetRoot).Background);
			_activeObjectPaletteOverride = ElectricShockPalette.For(AssetRoot).Objects;
			BeginScreenShake(8);
		}
		foreach (IRoomEntity entity in _activeEntities) ApplyObjectPaletteOverride(entity);
		if (counter == 0) _preShockBackgroundPalettes = null;
	}

	private void ApplyObjectPaletteOverride(IRoomEntity entity)
	{
		if (entity.PresentationNode is EnemyCharacter enemy)
			enemy.Animation.SetPaletteOverride(_activeObjectPaletteOverride);
		else if (entity.PresentationNode is ZoraFireProjectile fire)
			fire.SetPaletteOverride(_activeObjectPaletteOverride);
		else if (entity.PresentationNode is RamrockPart part)
			part.Animation.SetPaletteOverride(_activeObjectPaletteOverride);
		else if (entity is IRitesPaletteActor actor)
			actor.ApplyNativePalette(_activeObjectPaletteOverride);
		else if (entity is CompanionCreditsRoomEntity companion)
			companion.ApplyNativePalette(_activeObjectPaletteOverride);
		else if(entity is LinkedLeadInActorRoomEntity or TwinrovaKidnapRoomEntity or RoomOfRitesZeldaActor&&entity.Node is NpcCharacter npc&&_activeObjectPaletteOverride is not null)
			npc.SetScriptPaletteOverrides(_activeObjectPaletteOverride);
	}

	internal IReadOnlyDictionary<int,Color[]>? NativeObjectPalettes=>_activeObjectPaletteOverride;
	internal void LoadNativeObjectPaletteSlots(int first,Color[,] colors)
	{
		int count=colors.GetLength(0);if(first<0||first+count>8||colors.GetLength(1)!=4)throw new ArgumentOutOfRangeException(nameof(first));
		var updated=_activeObjectPaletteOverride is null?new Dictionary<int,Color[]>():new Dictionary<int,Color[]>(_activeObjectPaletteOverride);
		for(int index=0;index<count;index++){var row=new Color[4];for(int shade=0;shade<4;shade++)row[shade]=colors[index,shade];updated[first+index]=row;}
		SetNativeObjectPalette(updated);
	}
	internal void SetNativeObjectPalette(IReadOnlyDictionary<int, Color[]>? palette)
	{
		_activeObjectPaletteOverride = palette;
		foreach (var entity in _activeEntities) ApplyObjectPaletteOverride(entity);
	}

	internal Func<bool> GameButtonJustPressedSource { get; set; } =
		ReadGameButtonJustPressed;
	internal Func<bool> GroundTreasureCollectionAllowed { get; set; } =
		static () => true;
	internal Func<Vector2, Vector2> WorldToScreen { get; set; } =
		static position => position;
	internal Func<int?> TextChoiceSource { get; set; } = static () => null;
	internal Func<bool> TextActiveSource { get; set; } =
		static () => false;
	// interactionRunScript accepts wTextIsActive bit$80 even though object
	// dispatch still freezes initialized interactions for a retained textbox.
	internal Func<bool> TextAllowsScriptSource { get; set; } = static () => false;
	internal Func<bool> PaletteFadeActiveSource { get; set; } =
		static () => false;
	internal Func<bool> NonInteractionObjectsDisabledSource { get; set; } =
		static () => false;
	internal Func<bool> CameraUpdatesDisabledSource { get; set; } = static () => false;
	internal Action PartPhaseUpdate { get; set; } = static () => { };
	internal Action InteractionPhaseUpdate { get; set; } = static () => { };
	private byte NativeObjectMask => _runtimeState.ReadField("wDisabledObjects");
	// wDisabledObjects=$1e uses the same initialization/always-update
	// dispatch branches as text, without making dialogue active.
	internal Func<bool> InitializedObjectsDisabledSource { get; set; } =
		static () => false;
	internal Func<int> PlayingInstrumentSource { get; set; } =
		static () => 0;

	internal void RegisterNativeLinkFollower(int slot)
	{
		if (InteractionSlots.Resolve(slot) is not INativeLinkFollower)
			throw new InvalidOperationException("The native following-Link slot requires a physical follower owner.");
		_runtimeState.SetField("wFollowingLinkObjectType", 0x40);
		_runtimeState.SetField("wFollowingLinkObject", (byte)(0xd0 + slot));
	}

	internal void UnregisterNativeLinkFollower(int slot)
	{
		if (_runtimeState.ReadField("wFollowingLinkObjectType") != 0x40 ||
			_runtimeState.ReadField("wFollowingLinkObject") != 0xd0 + slot) return;
		_runtimeState.SetField("wFollowingLinkObjectType", 0);
		_runtimeState.SetField("wFollowingLinkObject", 0);
	}

	internal void UpdateNativeFollowingLinkObject(Player player)
	{
		// Native checkUpdateFollowingLinkObject uses the published physical owner,
		// not the active room list (which excludes retained outgoing actors).
		int page = _runtimeState.ReadField("wFollowingLinkObject");
		if (page is < 0xd0 or > 0xdf || _runtimeState.ReadField("wFollowingLinkObjectType") != 0x40) return;
		if (InteractionSlots.Resolve(page & 15) is INativeLinkFollower follower)
			follower.UpdateFollowingLink(player);
	}

	internal void SynchronizeCompanionRiderAfterObjects(Player player)
	{
		// updateAllObjects calls func_410d again after interactions. Barriers
		// change the companion here, after its earlier special-object pass.
		if (_screenTransitionActive || _runtimeState.ReadField("wLinkObjectIndex") != 0xd1) return;
		ReconcileSpecialObjectOwner();
		if (_specialObjectOwner is ICompanionBarrierTarget { BarrierMounted: true } companion)
		{
			companion.SynchronizeRiderAfterObjects(player);
			if (companion.CompanionId is SpecialObjectId.Ricky or SpecialObjectId.Dimitri or SpecialObjectId.Moosh)
			{
				// func_410d@companion overwrites the interaction's page after the slot walk.
				_runtimeState.SetField("wDisableWarpTiles", 1);
				player.SynchronizeAnimalContact();
				CompanionRuntimeState.CopyRiderPalette(_runtimeState, player.DamagePaletteActive);
			}
		}
	}

	public bool ScreenTransitionActive => _screenTransitionActive;
	internal bool RoomTransitionOwnsPalette => ScreenTransitionActive || (_runtimeState.ReadField("wScrollMode") & 2) != 0;
	internal void PublishCompanionGraphics()
	{
		if(_runtimeState.ReadWramByte(0xd101) is >= SpecialObjectId.Ricky and <= SpecialObjectId.Moosh &&
			(_runtimeState.ReadWramByte(0xd11a)&0x80)!=0)
			CompanionNativeAnimationDatabase.For(AssetRoot).PublishGraphics(_runtimeState);
	}
	internal SwitchHookController? SwitchHook { get; set; }
	internal SomariaController? Somaria { get; set; }
	internal BiggoronSwordController? Biggoron { get; set; }
	internal RodOfSeasonsController? RodOfSeasons { get; set; }
	internal ShovelController? Shovel { get; set; }
	private BoomerangParent? BoomerangParentSourceCache;
	internal BoomerangParent BoomerangParent => BoomerangParentSourceCache ??= new(AssetRoot, _runtimeState);
	private ItemThrowParent? BombchuParentSourceCache;
	internal ItemThrowParent BombchuParent => BombchuParentSourceCache ??= new(AssetRoot, _runtimeState, TreasureId.Bombchus);
	internal bool RaftSpecialObjectPresent => _activeEntities.OfType<RaftRoomEntity>().Any(raft => !raft.Finished && raft.UsesSpecialObjectSlot);
	internal DungeonToggleController? FloorToggle { get; set; }
	private readonly HashSet<IRoomEntity> _postObjectLinkContacts = [];
	private readonly Dictionary<IRoomEntity, Func<bool>> _postObjectMeleeHits = [];
	private Func<IRoomEntity, Func<bool>?>? _postObjectMeleeHitFactory;
	private readonly List<(Rect2 Bounds, int Z, int Radius, int Damage)> _postObjectThrownHits = [];
	internal void ResolvePostObjectCollisions(Player player)
	{
		// wDisabledObjects category bits stop object updates. The native
		// collisionEffects.s walk still reads their live collision bytes;
		// menu/death/Link collision gates remain in the contact dispatch.
		if (!_screenTransitionActive && !TextActiveSource() && !LegacyRoomEntityFreezeActive())
		{
			ResolvePlayerProjectileCollisions(player, companionsOnly: true);
			// companionCreateWeaponItem reserves $d6, ahead of the dynamic items.
			var mouth = _activeEntities.OfType<DimitriMouthRoomEntity>().FirstOrDefault(item => item.CollisionEnabled);
			using (var reserved = new RoomEntitySnapshot<IReservedBraceletCollisionRoomEntity>(_activeEntities))
				foreach (var source in reserved.Entities)
					if (source.TryGetReservedBraceletCollision(out var collision))
						ApplyThrownObjectHit(collision.Bounds, collision.Z, collision.Radius, collision.Damage);
			using var ordered = new RoomEntitySnapshot(_activeEntities, EnemySlots, PartSlots, InteractionSlots);
			foreach (var entity in ordered.Entities)
			{
				if (_postObjectMeleeHits.TryGetValue(entity, out var melee) && melee()) continue;
				// ITEM_SHOVEL retains its dynamic item child for four
				// updates. Native targets read it after their AI, before
				// dynamic items, just like the other reserved weapon slots.
				if (Shovel is { ChildActive: true } shovel)
				{
					Rect2 bounds = shovel.ChildHitbox;
					if (entity is INativeShovelCollisionRoomEntity { HasShovelCollisionIdentity: true } nativeShovel)
					{
						if (nativeShovel.ApplyNativeShovelCollision(bounds, shovel.ChildPosition)) continue;
					}
					else if (entity is IPostObjectItemCollisionRoomEntity && entity is IShovelHittableRoomEntity shovelTarget &&
						shovelTarget.ApplyShovelHit(bounds, shovel.ChildPosition)) continue;
				}
				if (entity is ISwitchHookHittableRoomEntity target && SwitchHook?.Item is { CollisionEnabled: true } hook &&
					target.ApplySwitchHookHit(hook, SwitchHook.Player.Position)) continue;
				if (mouth != null && entity is IDimitriMouthTarget mouthTarget && mouth.TryCollide(mouthTarget, _pendingSpawns)) continue;
				if (entity is IMinecartCollisionRoomEntity or IPostObjectItemCollisionRoomEntity or ISeedCollisionTarget or ISomariaBlockCollisionRoomEntity or IBoomerangCollisionRoomEntity or IBombCollisionRoomEntity or IThrownObjectCollisionRoomEntity && ResolveNativeItemCollision(entity, player)) continue;
				if (_postObjectLinkContacts.Contains(entity) &&
					!_linkCollisionsAndMenuDisabled && entity is ILinkContactEntity contact)
				{
					if (LinkContactDispatchEnabled(player, entity, HasNativeCombatSlot(entity)))
					{
						contact.HandleLinkContact(player);
						if (contact is IPostObjectLinkContactRoomEntity effects)
							effects.CollectContactSpawns(_pendingSpawns);
					}
				}
			}
		}
		_postObjectLinkContacts.Clear();
		_postObjectMeleeHits.Clear();
		_postObjectThrownHits.Clear();
		_postObjectMeleeHitFactory = null;
		ProcessSpawns();
	}
	private bool ResolveNativeItemCollision(IRoomEntity entity, Player player)
	{
		// reused native slots precede older scene nodes in higher slots.
		// Existing non-item projectile adapters retain their relative order.
		using var items = new RoomEntitySnapshot(_activeEntities, _dynamicItems);
		foreach (var item in items.Entities)
		{
			if (item is MinecartCollisionRoomEntity { CollisionEnabled: true } cartCollision &&
				entity is IMinecartCollisionRoomEntity cartTarget &&
				cartTarget.ApplyMinecartCollision(cartCollision, _pendingSpawns)) return true;
			if (item is IBombExplosionRoomEntity { CollisionEnabled: true } explosion && entity is IBombCollisionRoomEntity bombTarget &&
				(bombTarget.HasBombCollisionIdentity || item is BombchuRoomEntity) &&
				bombTarget.ApplyBombCollision(explosion, _pendingSpawns)) return true;
			if (item is BoomerangRoomEntity { Item.CollisionEnabled: true } boomerang && entity is IBoomerangCollisionRoomEntity boomerangTarget)
			{
				var boomerangResponse = boomerangTarget.ApplyBoomerangCollision(boomerang.Item, _pendingSpawns);
				if (boomerangResponse.Contact)
				{
					if (entity is IAttachableCollectibleRoomEntity drop)
					{
						int carrierSlot = _dynamicItems.SlotOf(item);
						drop.AttachToItem(() => ReadDropCarrier(carrierSlot), carrierSlot);
					}
					if (boomerangResponse.Returns) boomerang.Item.QueueCollision();
					if (boomerangResponse.Clink is { } point) TryCreateItemCollisionClink(point, 0);
					return true;
				}
			}
			if (item is SomariaBlockRoomEntity { Block.CollisionEnabled: true } somaria &&
				entity is ISomariaBlockCollisionRoomEntity blockTarget &&
				blockTarget.ApplySomariaBlockCollision(somaria.Block, _pendingSpawns)) return true;
			if (entity is IPostObjectItemCollisionRoomEntity nativeItem)
			{
				if (item is IPlayerProjectileRoomEntity { CollisionEnabled: true } companionAttack &&
					item is RickyPunchAttackRoomEntity or RickyTornadoRoomEntity or MooshStompAttackRoomEntity &&
					CompanionProjectileOverlapsHeight(entity, (IObjectCollisionHeightRoomEntity)companionAttack) &&
					nativeItem.ApplyItemCollision(RoomEntityItemCollision.SwordBeam, companionAttack.CollisionBounds,
						ProjectileKnockbackOrigin(companionAttack, player), companionAttack.Damage, _pendingSpawns))
				{ companionAttack.OnEnemyCollision(_pendingSpawns); return true; }
				if (item is SwordBeamRoomEntity { CollisionEnabled: true } beam &&
					nativeItem.ApplyItemCollision(RoomEntityItemCollision.SwordBeam, beam.CollisionBounds,
						beam.CollisionBounds.GetCenter(), beam.Damage, _pendingSpawns))
				{ beam.QueueNativeCollision(); return true; }
				if (item is IBombExplosionRoomEntity { CollisionEnabled: true } bomb &&
					ObjectCollisionZOverlaps(entity is IObjectCollisionHeightRoomEntity partHeight ? partHeight.CollisionZ : 0,
						bomb.CollisionZ, bomb.CollisionZRadius) &&
					nativeItem.ApplyItemCollision(RoomEntityItemCollision.Bomb, bomb.CollisionBounds,
						bomb.CollisionBounds.GetCenter(), bomb.Damage, _pendingSpawns)) return true;
			}
			if (item is not ISeedProjectileRoomEntity seed || entity is not ISeedCollisionTarget target) continue;
			if (!seed.CollisionEnabled || entity is IObjectCollisionHeightRoomEntity height &&
				!ObjectCollisionZOverlaps(height.CollisionZ, seed.CollisionZ, 7)) continue;
			SeedCollisionResponse response = target.ApplySeedCollision(seed.CollisionBounds,
				seed.CollisionBounds.GetCenter(), seed.Record, seed.CollisionType, _pendingSpawns);
			if (!response.Contact) continue;
			if (response.Effect != SeedHitResult.None) seed.QueueNativeCollision(response);
			// enemyCheckCollisions tail-jumps to the first overlapping item's
			// handler, including effect00. No later item or Link check for
			// this enemy; the outer enemy loop still visits later slots.
			return true;
		}
		foreach (var thrown in _postObjectThrownHits)
		{
			if (entity is IThrownObjectCollisionRoomEntity { HasThrownObjectCollisionIdentity: true } native)
			{
				if (native.ApplyThrownObjectCollision(new(thrown.Bounds, thrown.Z, thrown.Radius, thrown.Damage), _pendingSpawns)) return true;
			}
			else if (entity is IPostObjectItemCollisionRoomEntity thrownTarget &&
				ObjectCollisionZOverlaps(entity is IObjectCollisionHeightRoomEntity h ? h.CollisionZ : 0, thrown.Z, thrown.Radius) &&
				thrownTarget.ApplyItemCollision(RoomEntityItemCollision.ThrownObject, thrown.Bounds,
					thrown.Bounds.GetCenter(), thrown.Damage, _pendingSpawns)) return true;
		}
		return false;
	}
	private ItemDropCarrier? ReadDropCarrier(int slot)
	{
		object? owner = _dynamicItems.OwnerAt(slot);
		if (owner is null) return null;
		if (owner is SwitchHookItem hook) return new(0x0b, hook.ChainPosition, hook.ChainZHigh);
		if (owner is not IRoomEntity entity)
			throw new InvalidOperationException($"PART_ITEM_DROP relatedObj1 ITEM${slot:x2} has no position owner.");
		int z = entity.PresentationNode switch
		{
			BoomerangItem boomerang => boomerang.ZHigh,
			BombEffect bomb => bomb.CollisionZ,
			SomariaBlock block => block.ZHigh,
			SwordBeamEffect => 0,
			_ when entity is ISeedProjectileRoomEntity seed => seed.CollisionZ,
			_ => throw new InvalidOperationException($"PART_ITEM_DROP relatedObj1 ITEM${slot:x2} has no Z owner.")
		};
		return new(DynamicItemId(entity), entity.Node.Position, z);
	}
	// dependency references shared with the manager-owned entity factory.
	internal ItemDropDatabase ItemDrops => _itemDrops ?? throw new NotSupportedException($"{AssetRoot}: item-drop content is not bound.");
	internal OracleRandom Random => _random;
	internal OracleSaveData? SaveData => _saveData;
	internal InventoryState? Inventory => _inventory;
	internal TreasureDatabase Treasures => _treasures;
	private FamilyActorFactory? _familyActors;
	internal FamilyActorFactory FamilyActors => _familyActors ??= new(this);
	internal Func<long> AnimationTick => _animationTick;
	internal MovingPlatformRidingState PlatformRiding => _platformRiding;

	// read live providers at the point of use, never at actor construction.
	internal int ReadPlayingInstrument() => PlayingInstrumentSource();
	internal bool CanCollectGroundTreasure() => GroundTreasureCollectionAllowed();
	internal bool IsTextActive() => TextActiveSource();
	// updateInteractions samples its ordinary-object gates once, before the
	// slot walk. Event-owned native lanes dispatched afterwards use this same
	// admission result even if a later interaction releases a shared mask.
	internal bool InitializedInteractionUpdatesAllowed { get; private set; } = true;
	internal bool InitializedPartUpdatesAllowed { get; private set; } = true;
	internal bool IsScriptTextActive() => TextActiveSource() && !TextAllowsScriptSource();
	internal int ReadDisplayedHealth() => _runtimeState.ReadField("wDisplayedHearts");
	internal Vector2 ToScreen(Vector2 position) => WorldToScreen(position);
	internal byte ActiveRoomDefeatBitset => _recentEnemyDefeats.ActiveRoomBitset;
	internal bool ScreenIsShaking => _screenShakeCounter != 0 || _horizontalScreenShakeCounter != 0;
	internal bool CanAllocateEnemies(int count) => EnemySlots.ReservedCount <= 16 - count;
	internal bool IsOutgoingEntity(IRoomEntity entity) => _outgoingEntities.Contains(entity);

	internal bool ActiveRoomHasFlag(OracleSaveData? saveData, byte flag) =>
		saveData?.HasRoomFlag(_roomForActiveEntities.Group,_roomForActiveEntities.Id,flag) == true;
	internal OracleRoomData ActiveRoom => _roomForActiveEntities;
	internal PushBlockController RequiredReservedPushBlock => ReservedPushBlock ??
		throw new InvalidOperationException("INTERAC $bd requires reserved $14.");

	internal void SetVerticalScreenShake(int updates) => _screenShakeCounter = updates;
	internal void SetScreenShakeMagnitude(int magnitude) => _screenShakeMagnitude = magnitude;
	internal void ClearScreenShakeCounters() => SetScreenShake(0, 0, _screenShakeMagnitude);
	internal void BeginBossEntrySignal() => _bossShutterSignal.BeginBossEntry();
	internal void InitializeBossRoom() => InitializeBossRoomWithResult();
	internal void InitializeBossRoomWithExtraGraphics(byte enemyId)
	{
		// enemyBoss_initializeRoom publishes this before the room-entry
		// signal; the common foreground refresh loads the chained headers.
		_runtimeState.SetField("wEnemyIDToLoadExtraGfx", enemyId);
		InitializeBossRoom();
	}
	// Smog consumes commonBossCode's returned A: normal-mode1 or the scrolling angle.
	internal int InitializeBossRoomWithResult()
	{
		OnSoundRequested(SoundId.SndCtrlStopMusic);
		EnableLinkCollisionsAndMenu();
		SetNativeActiveMusic(0xff);
		BeginBossEntrySignal();
		return _bossEntryRequest.Publish();
	}
	internal void UpdateBossShutterSignal(bool opened)
	{
		if (opened) _bossShutterSignal.Opened();
		else _bossShutterSignal.Closed();
	}
	internal void MergeSmogClouds(int phase) => TryMergeSmogClouds(phase);
	internal void WriteNativeChannelVolume(int channel, byte value) =>
		(NativeChannelVolumeWritten ?? throw new InvalidOperationException(
			"Native channel-volume writes require the sound driver owner."))(channel, value);

	public OracleRuntimeState RuntimeState => _runtimeState;
	private ObjectGraphicsLoadState? _objectGraphics;
	internal ObjectGraphicsLoadState ObjectGraphics => _objectGraphics ??= new(_runtimeState);
	internal int ActiveTriggers => _activeTriggers;
	internal int FrameCounter => _enemyFrameCounter;
	// statueEyeball.s:$04 intentionally increments the global byte while
	// choosing its final pose. Later slots and phases observe those writes.
	internal int IncrementNativeFrameCounter() => _enemyFrameCounter = (_enemyFrameCounter + 1) & 0xff;
	internal int RandomCalls => _random.Calls;
	internal int ScreenShakeCounter => _screenShakeCounter;
	internal int HorizontalScreenShakeCounter =>
		_horizontalScreenShakeCounter;
	internal bool LinkCollisionsAndMenuDisabled =>
		_linkCollisionsAndMenuDisabled || FloorToggle?.Frozen == true;
	internal bool IsDisposed => _disposed;
	internal bool PlayerRidingObject
	{
		get
		{
			if (_platformRiding.HasRiderOrInstrument) return true;
			foreach (IRoomEntity entity in _activeEntities)
			{
				if (entity is IPlayerRideableRoomEntity { LinkRiding: true } &&
					entity is not (MovingSideScrollPlatformRoomEntity or CircularSideScrollPlatformRoomEntity or DisappearingPlatformRoomEntity or ThwompRoomEntity))
					return true;
			}
			return false;
		}
	}
	internal IPlayerScreenTransitionRoomEntity? PlayerScreenTransitionOwner
	{
		get
		{
			IPlayerScreenTransitionRoomEntity? owner = null;
			foreach (IRoomEntity entity in _activeEntities)
			{
				if (entity is not IPlayerScreenTransitionRoomEntity
					{
						ControlsPlayerScreenTransition: true
					} candidate)
				{
					continue;
				}
				if (owner is not null)
				{
					throw new InvalidOperationException(
						"Multiple room entities own Link's screen-transition position.");
				}
				owner = candidate;
			}
			return owner;
		}
	}
	internal bool HasActiveSeed(int item, SeedLaunchKind launch) =>
		_activeEntities.OfType<EmberSeedRoomEntity>().Any(seed =>
			!seed.Finished && seed.SeedItem == item && seed.LaunchKind == launch);
	internal bool HasActiveShooterSeed =>
		_activeEntities.OfType<EmberSeedRoomEntity>().Any(seed =>
			!seed.Finished && seed.LaunchKind is SeedLaunchKind.Shooter or SeedLaunchKind.Slingshot);
	internal int ActiveBombCount
	{
		get
		{
			int count = 0;
			foreach (IRoomEntity entity in _activeEntities)
			{
				if (entity is BombRoomEntity { Finished: false })
					count++;
			}
			return count;
		}
	}
	internal byte NextRandomValue() => _random.Next().Value;
	internal event Action? GaleMenuRequested;

	internal bool PushBlockPermittedByColoredCube(byte tile)
	{
		foreach (IRoomEntity entity in _activeEntities)
		{
			if (entity is IColoredCubePuzzleStateSource source)
				return source.ColoredCubePuzzleState.PermitsPushBlock(tile);
		}
		return true;
	}

	internal RoomEntityManagerState CaptureDebugState()
	{
		ValidateDebugTransientInteractions();
		_factory.ValidateDebugNativeInteractions(_runtimeState);
		if (!CanCaptureDebugState)
			throw new NotSupportedException($"Debug capture cannot reconstruct SPECIALOBJECT ${_runtimeState.ReadWramByte(0xd101):x2} state ${_runtimeState.SpecialObjectSlotState:x2} and its source controller.");
		return new(_activeTriggers, _enemyFrameAccumulator, _enemyFrameCounter, _recentEnemyDefeats.CaptureState());
	}

	internal void RestoreDebugStateBeforeRoomParse(
		RoomEntityManagerState state)
	{
		ReconstructingDebugObjects = true;
		_recentEnemyDefeats.RestoreState(state.RecentEnemyDefeats);
	}

	internal void RestoreDebugStateAfterRoomParse(RoomEntityManagerState state)
	{
		if (!double.IsFinite(state.FrameAccumulator) ||
			state.FrameAccumulator is < 0.0 or >= 1.0 ||
			state.FrameCounter is < 0 or > 0xff)
		{
			throw new ArgumentOutOfRangeException(nameof(state));
		}

		_activeTriggers = state.ActiveTriggers;
		_enemyFrameAccumulator = state.FrameAccumulator;
		_enemyFrameCounter = state.FrameCounter;
		ReconstructingDebugObjects = false;
	}

	public bool PlayerSwordDisabled
		=> HasPlayerRestriction(static restriction => restriction.DisablesSword);
	internal bool PlayerUpdatesFrozen
		=> (NativeObjectMask&0x81) != 0 || _smogLinkAndMenuLocked || HasPlayerRestriction(static restriction => restriction.FreezesPlayerUpdates);
	public bool PlayerItemUsageDisabled
		=> (NativeObjectMask&0x90) != 0 || HasPlayerRestriction(static restriction => restriction.DisablesItems);
	public bool PlayerMovementDisabled
	{
		get
		{
			if (HasPlayerRestriction(
					static restriction => restriction.DisablesMovement))
				return true;
			return HasPlayerRestriction(static restriction => restriction.DisablesSword &&
				restriction.AlternatesMovementWithSwordRestriction) && (_enemyFrameCounter & 1) != 0;
		}
	}
	public bool PlayerMenusDisabled
	{
		get
		{
			if (_runtimeState.ReadField("wMenuDisabled") != 0 || _smogLinkAndMenuLocked || _linkCollisionsAndMenuDisabled || SwitchHook?.ExchangeActive == true)
				return true;
			return HasPlayerRestriction(
				static restriction => restriction.DisablesMenus);
		}
	}
	public bool PlayerRingTransformationsDisabled
		=> HasPlayerRestriction(
			static restriction => restriction.DisablesRingTransformations);
	public bool ScreenTransitionsDisabled
		=> HasPlayerRestriction(
			static restriction => restriction.DisablesScreenTransitions);
	// INTERAC$33 writes wMenuDisabled, which checkTileWarps also reads.
	// The separate wDisableLinkCollisionsAndMenu byte is not that gate.
	internal bool WarpTilesDisabled => MenuDisablesWarpTiles || NativeWarpTilesDisabled;
	internal bool MenuDisablesWarpTiles => _runtimeState.ReadField("wMenuDisabled") != 0 || _smogLinkAndMenuLocked ||
		HasPlayerRestriction(static restriction => restriction.MenuDisablesWarpTiles);
	// func_60e9 reads wDisableWarpTiles before the entered-position marker;
	// checkTileWarps reads wMenuDisabled only after that marker is updated.
	internal bool NativeWarpTilesDisabled =>
		_runtimeState.ReadField("wDisableWarpTiles") != 0 ||
		HasPlayerRestriction(static restriction => restriction.DisablesWarpTiles);
	internal bool PlayerContactDisabled => SwitchHook?.ExchangeActive == true ||
		HasPlayerRestriction(static restriction => restriction.DisablesPlayerContact);
	internal bool PlayerPassesNpcs => HasPlayerRestriction(static restriction => restriction.PassesNpcs);
	internal Vector2? MountedCompanionPosition => _activeEntities
		.FirstOrDefault(entity => entity is IRoomInitializedCompanion && entity is IPlayerRideableRoomEntity { LinkRiding: true })?.Node.Position;
	internal Vector2? MountedRaftPosition => _activeEntities.OfType<RaftRoomEntity>()
		.FirstOrDefault(raft => raft.LinkRiding)?.PrecisePosition;

	public void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;

		if (_saveData is not null)
			_saveData.Changed -= RefreshNpcState;
		_runtimeState.Changed -= RefreshNpcState;
		Clear();
	}

	internal IEnumerable<bool> PrepareResources() => _factory.PrepareResources();

	/// <summary>Returns a snapshot of matching active nodes. The manager retains ownership.</summary>
	public List<T> Entities<T>() where T : Node2D => SelectNodes<T>(_activeEntities);
	internal IEnumerable<T> EntityAdapters<T>() where T : IRoomEntity =>
		_activeEntities.OfType<T>();
	/// <summary>Returns matching nodes retained from the source room during a scroll.</summary>
	public List<T> OutgoingEntities<T>() where T : Node2D => SelectNodes<T>(_outgoingEntities);

	public void LoadRoom(int group, OracleRoomData room)
	{
		LoadRoom(group, room, EnemyPlacementContext.Unrestricted);
	}
	internal void LoadNativeCutsceneRoomObjects(int group, OracleRoomData room)
	{
		Clear();
		_roomForActiveEntities = room;
		AddRoomEntities(group, room, EnemyPlacementContext.Unrestricted, notifyEntry: false);
	}

	internal void LoadRoom(
		int group,
		OracleRoomData room,
		EnemyPlacementContext placementContext,
		bool retainReservedInteractions = false)
	{
		// cutscene05 marks ordinary interactions $02, preserving enabled $03 slots across room-pack reloads.
		var retained = retainReservedInteractions ? InteractionSlots.OccupiedSlots().Where(slot => slot.Index != 0 &&
			slot.Entity is not IRoomEntityLifetime { Finished: true } &&
			(_runtimeState.ReadWramByte(((0xd0 + slot.Index) << 8) | 0x40) & 3) == 3).ToArray() : [];
		foreach (var slot in retained) { _activeEntities.Remove(slot.Entity); _outgoingEntities.Remove(slot.Entity); }
		Clear();
		_roomForActiveEntities = room;
		foreach (var slot in retained)
		{
			InteractionSlots.RestoreOwner(slot.Entity, slot.Index);
			AdoptRetainedEntity(slot.Entity);
		}
		ObjectGraphics.RefreshRoomOwners(NativeGraphicsOwners());
		AddRoomEntities(group, room, placementContext);
	}

	private void AdoptRetainedEntity(IRoomEntity entity)
	{
		_activeEntities.Add(entity);
		// retained slots bypass AddEntity. Their terrain effects must still
		// sample the new wRoomLayout when drawing resumes.
		if (entity.PresentationNode is TransitionOffsetNode2D drawable and ITerrainShadowSource)
			drawable.SetTerrainShadowRoom(_roomForActiveEntities);
		if (entity is IScrollPersistentRoomEntity persistent)
			persistent.EnterRoom(_roomForActiveEntities);
	}

	/// <summary>Moves a reserved interaction into the destination list without allocating another native slot.</summary>
	internal void TransferRetainedNpc(NpcCharacter npc, Vector2 roomOffset)
	{
		if (!_screenTransitionActive)
			throw new InvalidOperationException("Retained NPC transfer requires an active room scroll.");
		var entity = _outgoingEntities.Single(candidate => ReferenceEquals(candidate.PresentationNode, npc));
		_ = InteractionSlots.RequireIndex(entity);
		Vector2 screenOffset = npc.TransitionDrawOffset - roomOffset;
		_outgoingEntities.Remove(entity);
		AdoptRetainedEntity(entity);
		npc.RelocateRetainedRoom(_roomForActiveEntities, roomOffset);
		entity.SetTransitionDrawOffset(screenOffset);
		// an existing reserved owner must not be initialized again as a placed destination actor.
		_scrollInitialized.Add(entity);
	}

	internal void RebindCutsceneBackground(OracleRoomData room)
	{
		_roomForActiveEntities=room;
		foreach(var entity in _activeEntities)
			if(entity.PresentationNode is TransitionOffsetNode2D drawable and ITerrainShadowSource)
				drawable.SetTerrainShadowRoom(room);
	}

	/// <summary>Retains outgoing objects while the incoming set initializes under scroll restrictions.</summary>
	public void BeginScreenTransition(int group, OracleRoomData room, Vector2 incomingOffset, Player? player = null)
	{
		BeginScreenTransition(
			group, room, incomingOffset, EnemyPlacementContext.Unrestricted, player);
	}

	internal void BeginScreenTransition(
		int group,
		OracleRoomData room,
		Vector2 incomingOffset,
		Vector2I scrollDirection,
		int entryPackedPosition,
		Player player)
	{
		BeginScreenTransition(
			group, room, incomingOffset,
			EnemyPlacementContext.Scrolling(
				scrollDirection, entryPackedPosition), player);
	}

	internal void BeginScreenTransition(
		int group,
		OracleRoomData room,
		Vector2 incomingOffset,
		EnemyPlacementContext placementContext,
		Player? player)
	{
		ReservedKeyDoor?.BeginScreenTransition();
		ReservedPushBlock?.BeginScreenTransition();
		// updateSeedTreeRefillData runs after getNextActiveRoom only when the
		// outgoing tileset is outdoors. Warp/direct loads bypass this path.
		_factory.UpdateSeedTreeRefillState(group, room.Id);
		ClearEntities(_outgoingEntities);
		EnemySlots.BeginScroll();
		_outgoingEntities.AddRange(_activeEntities);
		_activeEntities.Clear();
		_grabbableObjects.Clear();
		_postObjectMeleeHits.Clear();
		_postObjectThrownHits.Clear();
		_postObjectMeleeHitFactory = null;
		// setObjectsEnabledTo2 preserves outgoing allocations until deletion
		// or clearObjectsWithEnabled2 at scroll completion. Incoming objects
		// allocate from these same pools, including any holes already freed.
		NativeObjectEnabledState.MarkRoomObjectsForDeletion(_runtimeState);
		_screenTransitionActive = true;
		_incomingTransitionDrawOffset = incomingOffset;
		_screenTransitionFrameAccumulator = 0.0;
		_roomForActiveEntities = room;
		// initializeRoom refreshes graphics before parsing incoming objects.
		// unused extra boss headers stay resident but lose their leases.
		ObjectGraphics.RefreshRoomOwners(NativeGraphicsOwners(), scanDeclared: true);
		ObjectGraphics.RefreshNativeUsage();
		_scrollInitialized.Clear();
		AddRoomEntities(group, room, placementContext);
		SetScreenTransitionOffsets(Vector2.Zero, incomingOffset);
	}

	/// <summary>Offsets presentation only. Collision and stored coordinates remain room-relative.</summary>
	public void SetScreenTransitionOffsets(Vector2 outgoingOffset, Vector2 incomingOffset)
	{
		if (!_screenTransitionActive)
			return;
		_incomingTransitionDrawOffset = incomingOffset;
		ReservedPushBlock?.SetScreenTransitionOffset(outgoingOffset);
		foreach (IRoomEntity entity in _outgoingEntities)
			entity.SetTransitionDrawOffset(outgoingOffset);
		foreach (IRoomEntity entity in _activeEntities)
			entity.SetTransitionDrawOffset(incomingOffset);
	}

	internal void ApplyNativeScrollDrawBoundary()
	{
		if (!_screenTransitionActive) return;
		foreach (var entity in _outgoingEntities)
		{
			if (PersistsAcrossScroll(entity) || entity.NativeDrawNode is not { Visible: true } node) continue;
			int address;
			// The special-object draw queue runs after ordinary objects but
			// uses the very same native scroll clipping routine.
			if (ReferenceEquals(entity, _specialObjectOwner)) address = 0xd100;
			else if (NativeDrawOrder(entity) is int order)
				address = ((0xd0 + (order & 0x0f)) << 8) | ((order >> 4) switch
				{
					0 => 0x00, 1 => 0x80, 2 => 0xc0, 3 => 0x40,
					_ => throw new InvalidOperationException("Unknown native draw pool.")
				});
			else continue;
			int enabled = _runtimeState.ReadWramByte(address);
			if (NativeObjectEnabledState.IsRetained(enabled)) continue;
			var screen = WorldToScreen(new Vector2(OracleObjectPosition.HighByte(node.Position.X),
				OracleObjectPosition.HighByte(node.Position.Y)) + node.TransitionDrawOffset);
			if (OracleObjectMath.IsInsideScrollDrawBoundary(screen)) continue;
			node.ClearNativeScrollVisibility();
			if ((enabled & 3) == 2) _runtimeState.SetWramByte(address + 0x1a, 0);
		}
	}

	/// <summary>Retires the outgoing set and releases the incoming scroll offset.</summary>
	public void FinishScreenTransition()
	{
		if (!_screenTransitionActive)
			return;
		ReservedKeyDoor?.FinishScreenTransition();
		ReservedPushBlock?.FinishScreenTransition();
		for (int index = _outgoingEntities.Count - 1; index >= 0; index--)
		{
			IRoomEntity entity = _outgoingEntities[index];
			// enabled=$03 bypasses setObjectsEnabledTo2 and survives
			// clearItemsWithEnabled2. Its raw cloud coordinates also survive.
			if (!PersistsAcrossScroll(entity))
			{
				continue;
			}
			_outgoingEntities.RemoveAt(index);
			AdoptRetainedEntity(entity);
		}
		ClearEntities(_outgoingEntities);
		Bracelet?.FinishScreenTransition();
		// cutscene00 always marks live identities after clearObjectsWithEnabled2.
		RefreshRoomObjectGraphicsOwners();
		CompanionRuntimeState.ClearMarkedForRoomDeletion(_runtimeState);
		foreach (IRoomEntity entity in _activeEntities)
			entity.SetTransitionDrawOffset(Vector2.Zero);
		_screenTransitionActive = false;
		_scrollInitialized.Clear();
		_incomingTransitionDrawOffset = Vector2.Zero;
		EnemySlots.ClearOutgoingReservations();
		_screenTransitionFrameAccumulator = 0.0;
	}

	internal IRoomEntity? ReservedCompanionAttack => _activeEntities.Concat(_outgoingEntities)
		.SingleOrDefault(entity => entity is RickyPunchAttackRoomEntity or MooshStompAttackRoomEntity &&
			entity is not IRoomEntityLifetime { Finished: true });
	internal void UpdateSpecialObjectsBeforePlayer(Player player)
	{
		// Native ITEM, enemy and interaction handlers can read w1Link (D0)
		// before func_410d copies the ridden object's coordinates. Godot's
		// presentation synchronizes the rider earlier; retain the D0 pose.
		player.BeginNativeLinkPoseObservation();
		_runtimeState.SetField("wBraceletGrabbingNothing", 0);
		_runtimeState.SetField("wForceLinkPushAnimation", 0);
		_runtimeState.SetField("wLinkTurningDisabled", (byte)(_runtimeState.ReadField("wLinkTurningDisabled") & 0x7f));
		ReconcileSpecialObjectOwner();
		_specialObjectsUpdatedBeforePlayer.Clear();
		_specialObjectPassVisited = true;
		bool frozen = _screenTransitionActive || TextActiveSource() || InitializedObjectsDisabledSource() ||
			PaletteFadeActiveSource() || LegacyRoomEntityFreezeActive() ||
			player.ElectricShockActive ||
			HasPlayerRestriction(static restriction => restriction.DisablesCompanion);
		var frame = new RoomEntityFrame(player, _enemyFrameCounter, GameButtonJustPressedSource(), null);
		if (_specialObjectOwner is { } entity)
		{
			// updateSpecialObjects dispatches w1Companion before w1Link.
			_specialObjectsUpdatedBeforePlayer.Add(entity);
			// companionRetIfInactive's live mask/scroll gate belongs here,
			// before the species handler. The later entity pass cannot undo
			// an update already consumed in this earlier special-object pass.
			bool companionDisabled = entity is IRoomInitializedCompanion &&
				((NativeObjectMask&0xa0)!=0 || (_runtimeState.ReadField("wScrollMode")&0x0e)!=0) &&
				entity is not IRoomInitializedCompanion { RoomInitialization.Pending: true };
			if (entity is MapleEncounterRoomEntity or RaftRoomEntity or MinecartRoomEntity)
			{
				// these source handlers own their distinct admission gates.
				// Raft states0/2/3 run even during text, fades and scrolling.
				if (!_screenTransitionActive || entity is RaftRoomEntity or MinecartRoomEntity)
					((IFixedRoomEntity)entity).UpdateFrame(frame, _pendingSpawns);
			}
			else if (!companionDisabled && (!frozen || entity is MapleCreditsRoomEntity or CompanionCreditsRoomEntity ||
				entity is IRoomInitializedCompanion { RoomInitialization.Pending: true }))
				AdvanceNativeSpecialObject(entity, frame);
			ReconcileSpecialObjectOwner();
			if (ReferenceEquals(entity, _specialObjectOwner)) ApplyNativeDrawOrder(entity);
		}
		_runtimeState.SetField("wLinkClimbingVine", 0);
		// specialObjects.s clears this Ages-only mounting signal before Link.
		if (_runtimeState.Game == OracleGame.Ages)
			CompanionRuntimeState.SetMountingLock(_runtimeState, 0);
	}

	private void AdvanceNativeSpecialObject(IRoomEntity entity, RoomEntityFrame frame)
	{
		((IFixedRoomEntity)entity).UpdateFrame(frame, _pendingSpawns);
		// every animal's source entry runs this tail after its state handler,
		// including a pending state0 visit. Scripted presenters retain their
		// tail before an in-call presentation transfer.
		if (entity is not ScriptedCompanionRoomEntity && ReferenceEquals(entity, _specialObjectOwner) &&
			CompanionRuntimeState.AnyActive(_runtimeState) && _runtimeState.ReadWramByte(0xd101) is >= SpecialObjectId.Ricky and <= SpecialObjectId.Moosh)
			CompanionNativeTerrain.Update(_runtimeState, _roomForActiveEntities);
	}

	/// <summary>Walks native pools in slot order. Companion and rider synchronization have separate phases.</summary>
	public void UpdateObjects(double delta, Player player)
		=> UpdateObjects(delta, player, timeWarpArrival: false);

	// bank0.updateInteractionsAndDrawAllSprites omits Link, items, enemies,
	// parts, collisions and camera. The cutscene caller owns frame advancement
	// and may invoke this twice in one native update (cutscene17 state2->3).
	internal void UpdateNativeInteractionPass(Player player, int counter, bool lcdDisabled = false)
	{
		bool disabled = TextActiveSource() || InitializedObjectsDisabledSource() || (NativeObjectMask & 2) != 0;
		InitializedInteractionUpdatesAllowed = !disabled;
		var frame = new RoomEntityFrame(player, counter, false, null);
		ReservedKeyDoor?.Advance(FixedUpdateClock.UpdateDelta, player, disabled);
		if (ReservedPushBlock is { Active: true } push && (!push.NativeInitialized || !disabled))
			push.Advance(FixedUpdateClock.UpdateDelta, player);
		foreach (IRoomEntity entity in EntitiesForUpdatePhase(2))
		{
			if (entity.NativePool != NativeObjectPool.Interaction || entity is IRoomEntityLifetime { Finished: true } ||
				disabled && !UpdatesDuringDialogue(entity)) continue;
			// With LCD off, interactionInitGraphics installs the requested
			// residency immediately instead of yielding to a VBlank transfer.
			if (lcdDisabled && entity is INativeObjectGraphicsInitialization graphics &&
				graphics.PendingGraphicsHeader is { } header)
				ObjectGraphics.RequireForRoomObject(entity, header);
			if (entity is IFixedRoomEntity fixedEntity) fixedEntity.UpdateFrame(frame, _pendingSpawns);
			RetireFinishedInteraction(entity);
			ProcessSpawns(frame);
			if (entity is IRoomInteractionChildSource children) children.UpdateChildren(frame, _pendingSpawns);
			if (entity is INativeInteractionRoomEntity { EndsInteractionPass: true }) break;
		}
		RemoveFinishedEntities(frame);
	}

	internal IEnumerator<byte> RunTimeWarpSource(Player player, bool interactionsDisabled, bool enemiesDisabled)
	{
		_updatedEntitiesThisFrame.Clear();
		var frame = new RoomEntityFrame(player, _enemyFrameCounter, false, null);
		// Portal $81 and direct Harp $6d both permit interactions, while
		// enemies and parts are restricted to native state-zero / always-update
		// visits. The caller also samples the active palette admission gate.
		InitializedInteractionUpdatesAllowed = !interactionsDisabled;
		InitializedPartUpdatesAllowed = false;
		for (int phase = 0; phase < 3; phase++)
		foreach (IRoomEntity entity in EntitiesForUpdatePhase(phase))
		{
			if (phase == 0 && entity.PresentationNode is EnemyCharacter statusEnemy)
				statusEnemy.SetStatusPaletteSuppressed(enemiesDisabled);
			if (_updatedEntitiesThisFrame.Contains(entity) ||
				entity is IRoomEntityLifetime { Finished: true } ||
				entity is ISeedProjectileRoomEntity ||
				phase == 0 && enemiesDisabled && !UpdatesDuringDialogue(entity) ||
				phase == 1 && !UpdatesDuringDialogue(entity) ||
				phase == 2 && interactionsDisabled && !UpdatesDuringDialogue(entity))
				continue;
			// Cutscene1b's source walk dispatches the same native state-zero
			// graphics requests. Resume this exact slot after its VBlank.
			if (entity is INativeObjectGraphicsInitialization { GraphicsOnlyOnRoomArrival: false } graphics &&
				graphics.PendingGraphicsHeader is { } header && ObjectGraphics.RequireForRoomObject(entity, header))
				yield return header;
			if (entity is IFixedRoomEntity fixedEntity)
			{
				frame = frame with { Counter = _enemyFrameCounter };
				SynchronizeEnemyFrameCounter(entity, frame.Counter);
				fixedEntity.UpdateFrame(frame, _pendingSpawns);
				if (phase == 0 && entity.PresentationNode is EnemyCharacter enemy)
					enemy.PublishNativeStatusPalette();
				_updatedEntitiesThisFrame.Add(entity);
			}
			if (phase == 2) RetireFinishedInteraction(entity);
			ProcessSpawns(frame);
			if (phase == 2 && entity is INativeInteractionRoomEntity { EndsInteractionPass: true }) break;
		}
		RemoveFinishedEntities(frame);
	}

	internal void UpdateObjects(double delta, Player player, bool timeWarpArrival, bool enemiesDisabled = false)
	{
		using var pass = RunObjectPass(delta, player, timeWarpArrival, enemiesDisabled);
		if (pass.MoveNext())
			throw new InvalidOperationException("A synchronous object pass cannot wait for an object graphics transfer.");
	}

	internal IEnumerator<byte> RunObjectPass(double delta, Player player, bool timeWarpArrival = false,
		bool enemiesDisabled = false, bool loadArrivalGraphics = false, bool interactionsOnly = false)
	{
		InitializedInteractionUpdatesAllowed = false;
		InitializedPartUpdatesAllowed = false;
		_postObjectLinkContacts.Clear();
		// the original engine freezes both enabled $02 outgoing objects and
		// enabled $01 destination objects until scrolling has completed,
		// except interactions carrying the explicit always-update bit.
		if (_screenTransitionActive)
		{
			foreach (byte header in UpdateAlwaysEntitiesDuringScreenTransition(delta, player))
				yield return header;
			yield break;
		}

		bool textActive = TextActiveSource() || InitializedObjectsDisabledSource();
		bool roomEntityFreezeActive = RoomEntityFreezeActive();
		using (var snapshot = new RoomEntitySnapshot(_activeEntities))
		foreach (IRoomEntity entity in snapshot.Entities)
		{
			if (interactionsOnly && entity.NativePool != NativeObjectPool.Interaction ||
				textActive && !UpdatesDuringDialogue(entity) ||
				roomEntityFreezeActive && !UpdatesDuringRoomEntityFreeze(entity))
				continue;
			if (entity is IVariableRoomEntity variableEntity)
				variableEntity.Update(delta, player);
		}

		bool anyButtonJustPressed = GameButtonJustPressedSource();
		_enemyFrameAccumulator += delta * FixedUpdateClock.UpdatesPerSecond;
		while (_enemyFrameAccumulator >= 1.0)
		{
			_nativeEntityWalkActive = true;
			_updatedEntitiesThisFrame.Clear();
			roomEntityFreezeActive = RoomEntityFreezeActive();
			// updateSpecialObjects copies the instrument byte after Link has
			// consumed the previous update's rider. Interactions claim anew.
			_platformRiding.BeginUpdate(PlayingInstrumentSource());
			_enemyFrameAccumulator -= 1.0;
			var frame = new RoomEntityFrame(
				player, _enemyFrameCounter, anyButtonJustPressed, null,
				LinkObjectPose: _specialObjectPassVisited ? player.PreRiderCopyLinkPose : null);
			if (interactionsOnly) ProcessSpawns(frame, interactionsOnly: true);
			else
			{
				using (var snapshot = new RoomEntitySnapshot(_activeEntities))
				foreach (IRoomEntity entity in snapshot.Entities)
				{
					if ((!textActive || UpdatesDuringDialogue(entity)) &&
						entity is not MinecartRoomEntity { Riding: true } &&
						entity is not RaftRoomEntity { LinkRiding: true } &&
						!(player.ElectricShockActive && entity is IPlayerRideableRoomEntity) &&
						(!roomEntityFreezeActive ||
						 UpdatesDuringRoomEntityFreeze(entity)) &&
						!timeWarpArrival && (!_specialObjectsUpdatedBeforePlayer.Contains(entity) ||
							entity is RaftRoomEntity or IPlayerRideableRoomEntity { LinkRiding: true }) &&
						entity is IPlayerForcedMovement forcedMovement)
					{
						forcedMovement.UpdatePlayerForcedMovement(player);
					}
				}
				if (!textActive && !roomEntityFreezeActive)
				{
					ResolvePlayerProjectileCollisions(player);
					ResolveBossBombCatches();
					ResolveBombExplosionCollisions();
				}

				// updateInteractions/updateParts still run newly allocated state
				// 0 objects while wTextIsActive is set. UpdateThisFrame spawns
				// model that creation update and therefore remain unconditional.
				ProcessSpawns(frame, interactionsOnly);

				// legacy seed receivers still resolve before terrain movement.
				// Native ISeedCollisionTarget owners use the post-object scan;
				// itemUpdateDamageToApply consumes their pending item status on
				// the following update, before seedItemState1's terrain check.
				if (!textActive && !roomEntityFreezeActive)
					ResolveSeedCollisions(preMovement: true);
				ProcessSpawns(frame, interactionsOnly);

				// updateItems clears wScentSeedActive, updates every item slot,
				// and only then begins the enemy pass. Visit the live native slots
				// so reuse does not substitute scene insertion order for $d7-$db.
				// updateItems samples the palette thread separately from text
				// and $90 object masks; state-zero items remain eligible.
				bool itemPassFrozen = textActive || _runtimeState.ReadField("wScrollMode")==8 || (NativeObjectMask&0x90) != 0 ||
					NativeObjectMask == 0 && roomEntityFreezeActive || DoorPaletteFadeActive;
				player.AdvanceNativeSwordCollisionType(itemPassFrozen);
			player.AdvancePunchWeapon(itemPassFrozen);
			player.AdvanceShooterWeapon();
				// companionCreateWeaponItem owns $d6, before dynamic $d7-$db.
				// These children use updateItems' $90/palette/text admission,
				// independently of their companion and INTERACTION $02 gates.
				using (var weapons = new RoomEntitySnapshot<ICompanionWeaponRoomEntity>(_activeEntities))
					foreach (var weapon in weapons.Entities)
						if (!_updatedEntitiesThisFrame.Contains(weapon) &&
							(!itemPassFrozen || weapon.InitializationPending))
						{
							weapon.UpdateFrame(frame, _pendingSpawns);
							_updatedEntitiesThisFrame.Add(weapon);
							ProcessSpawns(frame, interactionsOnly);
						}
				RodOfSeasons?.UpdateItem(itemPassFrozen);
				SwitchHook?.UpdateItem(player, itemPassFrozen);
				Somaria?.UpdateItem(player, itemPassFrozen);
				Biggoron?.UpdateItem();
				foreach (object owner in _dynamicItems.LiveOwners())
				{
					if (owner is not IRoomEntity entity ||
						_updatedEntitiesThisFrame.Contains(entity) ||
						itemPassFrozen && !ItemSetupPending(entity) ||
						entity is not IFixedRoomEntity fixedItem)
					{
						continue;
					}
					// itemLoadAttributesAndGraphics can yield on the live ITEM visit.
					if (entity is INativeObjectGraphicsInitialization graphics &&
						graphics.PendingGraphicsHeader is { } header && ObjectGraphics.RequireForRoomObject(entity, header))
						yield return header;
					fixedItem.UpdateFrame(frame, _pendingSpawns);
					_updatedEntitiesThisFrame.Add(entity);
					if (entity.PresentationNode is EmberSeedEffect { GaleMenuRequested: true })
						GaleMenuRequested?.Invoke();
					ProcessSpawns(frame, interactionsOnly);
				}
				// existing seed flame adapters represent PARTs after conversion;
				// they no longer own an ITEM slot. Do not advance a conversion a
				// second time in the update that produced it.
				using (var flames = new RoomEntitySnapshot<EmberSeedRoomEntity>(_activeEntities))
					foreach (var flame in flames.Entities)
						if (flame.IsFlamePart && !_updatedEntitiesThisFrame.Contains(flame) &&
							!textActive && !roomEntityFreezeActive)
						{
							flame.UpdateFrame(frame, _pendingSpawns);
							_updatedEntitiesThisFrame.Add(flame);
							ProcessSpawns(frame, interactionsOnly);
						}
				// reserved Bracelet ITEM C ($dc) follows the dynamic item slots.
				using (var children = new RoomEntitySnapshot<IBraceletChildRoomEntity>(_activeEntities))
					foreach (var child in children.Entities)
						child.UpdateBraceletChild(player, itemPassFrozen);
				if (!itemPassFrozen)
				{
					// physical ITEM C follows all Link/item-parent writes and
					// dynamic items, including an unchecked Shooter angle write.
					Bracelet?.AdvanceProjectile(player);
				}
				foreach (byte header in RunMagnetBallUpdates(player, itemPassFrozen)) yield return header;
				using (var dusts = new RoomEntitySnapshot<PegasusDustRoomEntity>(_activeEntities))
					foreach (var dust in dusts.Entities)
						// ITEM_DUST changes substate, never state. updateItems treats
						// its zero state as uninitialized on every pass, so text and
						// object/palette masks never suppress this reserved item.
						if (!dust.Finished)
							dust.UpdateFrame(frame, _pendingSpawns);
				if (!textActive && !roomEntityFreezeActive)
					ResolveSeedCollisions(preMovement: false);
				ProcessSpawns(frame, interactionsOnly);
				SwitchHook?.UpdateHelper(itemPassFrozen);
				Vector2? scentTarget = ActiveScentSeedTarget();
				frame = frame with
				{
					ScentSeedTarget = scentTarget,
					// bank0.setEnemyTargetToLinkPosition always publishes Link to
					// hEnemyTargetY/X; hFFB2/3 instead retain the ITEM scent target.
					// Snapshot both before a later PART can move Link.
					LinkTarget = player.EnemyContactPosition,
					EnemyTarget = scentTarget ?? player.EnemyContactPosition,
					SwitchHookState = SwitchHook?.ExchangeState ?? 0
				};
			}

			// updateEnemies precedes updateParts, which precedes interactions.
			// Native enemies visit live slots: a newly allocated later slot
			// runs this update; an earlier slot waits for the next pass.
			for (int phase = interactionsOnly ? 2 : 0; phase < 3; phase++)
			{
				// each native category samples wTextIsActive on entry. A
				// message opened by an enemy freezes initialized parts and
				// interactions later in this same update.
				textActive = TextActiveSource() || InitializedObjectsDisabledSource();
				// updateInteractions samples its disabled mask once. A later
				// worker clearing it doesn't resume initialized actors in the
				// same interaction pass.
				bool interactionsDisabled = phase == 2 && ((NativeObjectMask&0x02) != 0 ||
					_runtimeState.ReadField("wScrollMode") == 0x08 || FloorToggle?.Frozen == true ||
					_activeEntities.Any(entity => entity is IRoomEntityUpdateFreeze
						{ FreezesRoomEntities: true, FreezesInteractions: true }));
				if (phase == 2)
					InitializedInteractionUpdatesAllowed = !textActive && !interactionsDisabled;
				// bank0.updateEnemies admits only state0 under scroll$0e,
				// text, category masks or a palette thread. Sample before the
				// slot walk so an earlier actor cannot resume later slots.
				bool enemyPassDisabled = phase == 0 && (enemiesDisabled || DoorPaletteFadeActive ||
					(_runtimeState.ReadField("wScrollMode") & 0x0e) != 0);
				bool categoryFrozen = LegacyRoomEntityFreezeActive() ||
					phase == 1 && _runtimeState.ReadField("wScrollMode") == 8 ||
					(NativeObjectMask & (phase == 0 ? 0x84 : phase == 1 ? 0x88 : 0x02)) != 0;
				if (phase == 1)
				{
					InitializedPartUpdatesAllowed = !textActive && !categoryFrozen &&
						_runtimeState.ReadField("wScrollMode") != 0x08;
					PartPhaseUpdate();
				}
				if (phase == 2)
					ReservedKeyDoor?.Advance(FixedUpdateClock.UpdateDelta, player,
						InitializedObjectsDisabledSource() || (NativeObjectMask&0x02) != 0 || FloorToggle?.Frozen == true || _activeEntities.Any(entity => entity is IRoomEntityUpdateFreeze
							{ FreezesRoomEntities: true, FreezesInteractions: true }));
				if (phase == 2 && ReservedPushBlock is { Active: true } push &&
					(!push.NativeInitialized || !textActive && !interactionsDisabled))
					push.Advance(FixedUpdateClock.UpdateDelta,player);
				foreach (IRoomEntity entity in EntitiesForUpdatePhase(phase))
				{
					if (phase == 0 && entity.PresentationNode is EnemyCharacter statusEnemy)
						statusEnemy.SetStatusPaletteSuppressed(enemyPassDisabled || textActive || roomEntityFreezeActive);
					if (interactionsOnly && entity.NativePool != NativeObjectPool.Interaction ||
						enemyPassDisabled && !UpdatesDuringDialogue(entity))
						continue;
					if (_updatedEntitiesThisFrame.Contains(entity) ||
						_specialObjectsUpdatedBeforePlayer.Contains(entity))
						continue;
					if (player.ElectricShockActive && entity is IPlayerRideableRoomEntity)
						continue;
					if (DynamicItemId(entity) >= 0 || entity is ISeedProjectileRoomEntity or PegasusDustRoomEntity or
						ICompanionWeaponRoomEntity)
						continue;
					if (entity is IRoomEntityLifetime { Finished: true })
					{
						if (phase == 0) EnemySlots.Release(entity);
						continue;
					}
					if (textActive && !UpdatesDuringDialogue(entity))
						continue;
					// DISABLE_COMPANION freezes the shared special-object slot,
					// independently of the enemy/part/interaction update masks.
					if (entity is IRoomInitializedCompanion &&
						((NativeObjectMask&0xa0) != 0 || HasPlayerRestriction(static restriction => restriction.DisablesCompanion)))
						continue;
					if ((categoryFrozen || interactionsDisabled) &&
						!UpdatesDuringRoomEntityFreeze(entity,interactionsDisabled))
						continue;
					if (entity is IGaleSeedTarget { GaleCaught: true } gale)
					{
						gale.UpdateGale(-(int)WorldToScreen(Vector2.Zero).Y);
						continue;
					}
					if (entity is ISeedBurnTarget
						{
							IsSeedBurning: true,
							FreezesDuringSeedBurn: true
						})
						continue;
				// cold enemy/interaction graphics resume at the same slot after VRAM transfer.
				// Keep the live slot enumerator so earlier objects, Link and input do not repeat.
				if (entity is INativeObjectGraphicsInitialization graphics &&
					(!graphics.GraphicsOnlyOnRoomArrival || loadArrivalGraphics) &&
					graphics.PendingGraphicsHeader is { } header && ObjectGraphics.RequireForRoomObject(entity, header))
					yield return header;
				if (entity is IFixedRoomEntity fixedEntity)
				{
					frame = frame with { Counter = _enemyFrameCounter };
						SynchronizeEnemyFrameCounter(entity, frame.Counter);
						// enemyDie precedes species AI on the next admitted update.
						if (phase == 0 && entity.PresentationNode is EnemyCharacter { SwallowPending: true } swallowed)
							swallowed.Swallow();
						// the species instrument check includes the parent's release update.
						else if (phase == 0 && PlayingInstrumentSource() != 0 && entity is IInstrumentReactiveRoomEntity reactive)
							reactive.UpdateDuringInstrument(frame, _pendingSpawns);
						else fixedEntity.UpdateFrame(frame, _pendingSpawns);
						if (phase == 0 && entity.PresentationNode is EnemyCharacter enemy)
							enemy.PublishNativeStatusPalette();
						_updatedEntitiesThisFrame.Add(entity);
						if (entity is INativeSpecialObjectRoomEntity) ReconcileSpecialObjectOwner();
					}
					if (entity is IRoomEnemyReplacementSource replacementSource &&
						replacementSource.TryTakeReplacement(out var replacement))
						ReplaceEnemy(entity, replacement);
					if (TryReplacePart(entity)) continue;
					if (phase < 2 && _activeEntities.Contains(entity) && entity is IRoomEntityLifetime { Finished: true } completed)
					{
						// enemyDie allocates its PART before enemyDelete. Do
						// this during that slot's dispatch, before later
						// enemies, parts, and room-clear interactions run.
						completed.OnFinished(_pendingSpawns);
						ProcessSpawns(frame, interactionsOnly);
						ApplyEnemyOutcomes(entity);
						_activeEntities.Remove(entity);
						FreeEntity(entity);
					}
					if (phase == 2) RetireFinishedInteraction(entity);
					ProcessSpawns(frame, interactionsOnly);
					if (phase == 0 && entity is IRoomEntityLifetime { Finished: true })
						EnemySlots.Release(entity);
					if (phase == 2 && entity is INativeInteractionRoomEntity { EndsInteractionPass: true }) break;
				}
				if (phase == 2)
				{
					using (var snapshot = new RoomEntitySnapshot(_activeEntities))
					foreach (var entity in snapshot.Entities)
					{
						if (_updatedEntitiesThisFrame.Contains(entity) && entity is IRoomInteractionChildSource children)
							children.UpdateChildren(frame, _pendingSpawns);
					}
					InteractionPhaseUpdate();
				}
			}
			ProcessSpawns(frame, interactionsOnly);
			// bank0.updateAllObjects calls func_410d after interactions.
			// Door respawn checks must observe Link before this rider copy.
			if (!interactionsOnly)
			{
				foreach (MinecartRoomEntity cart in _activeEntities.OfType<MinecartRoomEntity>())
					if (cart.Riding) cart.UpdatePlayerForcedMovement(player);
				foreach (RaftRoomEntity raft in _activeEntities.OfType<RaftRoomEntity>())
					if (raft.LinkRiding) raft.UpdatePlayerForcedMovement(player);
				PublishNativeRiderVisibility(player);
				AdvanceNativeCameraScreenShake();
			}
			_specialObjectsUpdatedBeforePlayer.Clear();
			_specialObjectPassVisited = _nativeEntityWalkActive = false;
			anyButtonJustPressed = false;
		}

		bool bombCollisionActive = _activeEntities.Any(entity => entity is IBombExplosionRoomEntity { CollisionEnabled: true });
		using (var snapshot = new RoomEntitySnapshot(_activeEntities))
		foreach (IRoomEntity entity in snapshot.Entities)
		{
			if (interactionsOnly || timeWarpArrival || textActive || LegacyRoomEntityFreezeActive()) continue;
			bool combatSlot = HasNativeCombatSlot(entity);
			if ((combatSlot || _updatedEntitiesThisFrame.Contains(entity)) && !_linkCollisionsAndMenuDisabled &&
				LinkContactDispatchEnabled(player, entity, combatSlot) && entity is ILinkContactEntity contactEntity)
			{
				// checkEnemyAndPartCollisions runs after func_410d copies the rider.
				// A new hit must stay on the animal until the next object pass.
				bool mountedContact = (player.CompanionRideActive || player.MinecartRideActive) && combatSlot;
				if (mountedContact ||
					entity is IPostObjectMeleeCollisionRoomEntity or ISeedCollisionTarget or IPostObjectLinkContactRoomEntity or ISomariaBlockCollisionRoomEntity or IBoomerangCollisionRoomEntity ||
					bombCollisionActive && entity is IBombCollisionRoomEntity { HasBombCollisionIdentity: true } ||
					Biggoron?.Weapon is not null && entity is ISwordHittableRoomEntity ||
					entity is ISwitchHookHittableRoomEntity && SwitchHook?.Item is { CollisionEnabled: true })
					_postObjectLinkContacts.Add(entity);
				else contactEntity.HandleLinkContact(player);
			}
		}
		RemoveFinishedEntities();
		DispatchPendingRoomWarp();
	}

	private bool HasNativeCombatSlot(IRoomEntity entity) =>
		EnemySlots.IndexOf(entity) >= 0 || PartSlots.IndexOf(entity) >= 0;

	private static bool LinkContactDispatchEnabled(Player player, IRoomEntity entity, bool combatSlot)
	{
		// collisionEffects.s checks native Enemy/Part Z before shield/body
		// contact. Ordinary Feather air is eligible; interaction callers
		// retain their separate ground-contact dispatch boundary.
		if (combatSlot)
			return player.PatchCollisionsEnabled && player.EnemyContactHeightOverlaps(
				entity is IObjectCollisionHeightRoomEntity height ? height.CollisionZ : 0);
		return player.AcceptsRoomEntityContact;
	}

	public bool BlocksLink(Vector2 linkCenter, bool beforeInteractions = false)
	{
		foreach (IRoomEntity entity in _activeEntities)
		{
			if (entity is IRoomBlocker blocker && (!beforeInteractions || blocker.BlocksBeforeInteractions) &&
				blocker.BlocksLink(linkCenter))
				return true;
		}
		return false;
	}

	internal bool TimeWarpPositionOccupied(TimeWarpLandingDatabase database, int packedPosition)
	{
		// objectMarkSolidPosition reserves the whole short-position metatile,
		// independently of an NPC's collision radius or facing.
		foreach (IRoomEntity entity in _activeEntities)
			if (entity.PresentationNode is NpcCharacter { Active: true, TimeWarpSolidMarked: true } npc &&
				database.MarksSolidPosition(npc.BaseRecord) &&
				_roomForActiveEntities.GetPackedPosition(npc.TimeWarpSolidPosition) == packedPosition)
				return true;
		return false;
	}

	internal void UpdatePushableEntities(
		Vector2 linkPosition,
		Vector2I facing,
		Vector2 movementInput)
	{
		using (var snapshot = new RoomEntitySnapshot(_activeEntities))
		foreach (IRoomEntity entity in snapshot.Entities)
		{
			if (entity is IRoomPushableEntity pushable)
				pushable.UpdatePushAttempt(linkPosition, facing, movementInput);
		}
	}

	public NpcCharacter? FindTalkTarget(Player player) =>
		FindNpcInteractionTarget(player)?.Npc;

	internal NpcInteractionTarget? FindNpcInteractionTarget(Player player)
	{
		foreach (var entity in RegisteredAButtonEntities())
			if (entity is ITalkTarget target && target.FindTalkTarget(player) is { } npc)
				return CreateTarget(entity, npc);
		return FindUnregisteredNpcInteractionTarget(player);
	}

	internal bool TrySelectAButtonTarget(Player player, out NpcInteractionTarget? target)
	{
		foreach (var entity in RegisteredAButtonEntities())
		{
			if (entity is ITalkTarget talk && talk.FindTalkTarget(player) is { } npc)
			{
				target = CreateTarget(entity, npc);
				return true;
			}
			if (entity is INativeAButtonRoomEntity interaction && interaction.TryQueueAButton(player))
			{
				target = null;
				return true;
			}
		}
		target = FindUnregisteredNpcInteractionTarget(player);
		return target is not null;
	}

	private IEnumerable<IRoomEntity> RegisteredAButtonEntities()
	{
		foreach (int slot in _aButtons.InteractionSlots())
			if (InteractionSlots.Resolve(slot) is { } entity && _activeEntities.Contains(entity))
				yield return entity;
	}

	internal bool RegisterAButtonInteractionSlot(int slot) => _aButtons.Add(0xd0 + slot);

	private NpcInteractionTarget? FindUnregisteredNpcInteractionTarget(Player player)
	{
		foreach (IRoomEntity entity in _activeEntities)
		{
			if (entity is not ITalkTarget talkTarget ||
				talkTarget.FindTalkTarget(player) is not { } npc)
				continue;
			// native script actors are eligible only through their registered byte.
			if (npc.RegisterButton is not null && npc.ScriptButtonSensitive) continue;
			return CreateTarget(entity, npc);
		}
		return null;
	}

	private NpcInteractionTarget CreateTarget(IRoomEntity entity, NpcCharacter npc)
	{
		_npcTalkLifecycles.TryGetValue(npc, out var lifecycle);
		return new(npc, lifecycle, entity as ITalkTarget);
	}

	internal NpcInteractionTarget ResolveNpcInteractionTarget(
		NpcCharacter npc)
	{
		_npcTalkLifecycles.TryGetValue(
			npc, out INpcTalkLifecycle? lifecycle);
		var owner = _activeEntities.FirstOrDefault(entity => ReferenceEquals(entity.PresentationNode, npc)) as ITalkTarget;
		return new NpcInteractionTarget(npc, lifecycle, owner);
	}

	internal void ProjectNativeNpcPositions()
	{
		foreach (var entity in _activeEntities.Concat(_outgoingEntities))
			if (entity.PresentationNode is NpcCharacter npc) npc.ProjectNativePosition();
	}

	internal bool TryQueueOrdinaryNpcDialogue(NpcCharacter npc, Func<bool> tryShowDialogue)
	{
		foreach (var entity in _activeEntities.OfType<IOrdinaryNpcEntity>())
		{
			if (!ReferenceEquals(entity.Npc, npc)) continue;
			return entity.TryQueueDialogue(tryShowDialogue);
		}
		return false;
	}

	internal bool TryInteract(Player player)
	{
		foreach (IRoomEntity entity in _activeEntities)
		{
			if (entity is IPlayerInteractable interactable &&
				interactable.TryInteract(player))
			{
				return true;
			}
		}
		return false;
	}

	internal bool TryUseBracelet(
		Player player,
		Vector2I releaseDirection) =>
		TryUseBracelet(player, releaseDirection, out _);

	internal bool TryUseBracelet(
		Player player,
		Vector2I releaseDirection,
		out IBraceletPullInteractableRoomEntity? pullInteraction)
	{
		pullInteraction = null;
		if (!player.IsCarryingObject)
		{
			if (ReservedBraceletChildActive) return false;
			foreach (var candidate in _grabbableObjects)
				if (_activeEntities.Contains(candidate))
				{
					if (releaseDirection == Vector2I.Zero && candidate is IBraceletPullInteractableRoomEntity pull && pull.TryBeginBraceletPull(player))
					{ pullInteraction = pull; return true; }
					if (candidate.TryUseBracelet(player, releaseDirection))
					{
						PublishBraceletPartRetention(candidate);
						return true;
					}
				}
		}
		using (var snapshot = new RoomEntitySnapshot(_activeEntities))
		foreach (IRoomEntity entity in snapshot.Entities)
		{
			if (!player.IsCarryingObject && entity is INativeBraceletRoomEntity) continue;
			if (releaseDirection == Vector2I.Zero &&
				entity is IBraceletPullInteractableRoomEntity pull &&
				pull.TryBeginBraceletPull(player))
			{
				pullInteraction = pull;
				return true;
			}
			if (entity is IBraceletInteractableRoomEntity bracelet &&
				bracelet.TryUseBracelet(player, releaseDirection))
			{
				PublishBraceletPartRetention(entity);
				return true;
			}
		}
		return false;
	}

	// checkGrabbableObjects sets the related object's enabled bit 1. The
	// large bomb keeps this retention through its release and bounce.
	private void PublishBraceletPartRetention(IRoomEntity entity)
	{
		if (entity is KingMoblinBombRoomEntity { Node: KingMoblinBomb { Held: true } } &&
			PartSlots.ReadPublishedEnabled(entity) is byte enabled)
			PartSlots.PublishNativeEnabled(entity, (byte)(enabled | 2));
	}

	internal bool ApplyShovelHit(Rect2 hitbox, Vector2 sourcePosition)
	{
		bool hit = false;
		using (var snapshot = new RoomEntitySnapshot(_activeEntities))
		foreach (IRoomEntity entity in snapshot.Entities)
		{
			if (entity is IShovelHittableRoomEntity shovelHittable && entity is not IPostObjectItemCollisionRoomEntity &&
				entity is not INativeShovelCollisionRoomEntity { HasShovelCollisionIdentity: true })
				hit |= shovelHittable.ApplyShovelHit(hitbox, sourcePosition);
		}
		return hit;
	}

	public bool ApplySwordHit(
		Rect2 hitbox,
		Vector2? sourcePosition = null,
		int damage = 2) =>
		ApplySwordHit(
			hitbox,
			sourcePosition,
			damage,
			EnemyKnockbackStrength.Low,
			collectItemDrops: true);

	internal bool ApplySwordHit(
		Rect2 hitbox,
		Vector2? sourcePosition,
		int damage,
		EnemyKnockbackStrength knockbackStrength,
		bool collectItemDrops = false,
		Action<SwordAttackerKnockback>? attackerKnockback = null,
		SwordActionState swordState = SwordActionState.Swing,
		int swordLevel = 1,
		int itemZ = -2,
		Action<SwordContactFlags>? deferredContact = null,
		Func<bool>? meleeActive = null, int? itemCollisionType = null, bool deferAll = false,
		Player? ridingSwordOwner = null)
	{
		bool hit = false;
		Vector2 source = sourcePosition ?? hitbox.GetCenter();
		deferAll |= ridingSwordOwner is not null;
		bool ApplyHit(IRoomEntity entity)
		{
			if (collectItemDrops && entity is ILinkSwordCollectibleRoomEntity collectible &&
				(deferAll || entity is IPostObjectMeleeCollisionRoomEntity))
			{
				if (entity is IPostObjectMeleeCollisionRoomEntity && entity is IObjectCollisionHeightRoomEntity collectibleHeight &&
					!ObjectCollisionZOverlaps(collectibleHeight.CollisionZ, itemZ, 7)) return false;
				return collectible.TryCollectWithSword(hitbox);
			}
			if (entity is not ISwordHittableRoomEntity swordHittable) return false;
			// collisionEffects.s compares Enemy.zh with Item.zh before XY.
			int targetZ = entity is IObjectCollisionHeightRoomEntity height ? height.CollisionZ : 0;
			if (!ObjectCollisionZOverlaps(targetZ, itemZ, radius: 0x07)) return false;
			if (entity is ILinkSwordStateAwareRoomEntity stateAware)
				stateAware.SetLinkSwordState(swordState, swordLevel,itemCollisionType);
			if (itemCollisionType is int collision && entity is IDimitriMouthTarget nativeEnemy &&
				!ObjectCollisionDatabase.For(AssetRoot).EnemyEnabled(nativeEnemy.DimitriCollisionType, collision)) return false;
			bool accepted = itemCollisionType == ItemCollisionType.ExpertPunch && entity is IExpertPunchHittableRoomEntity expertTarget
				? expertTarget.ApplyExpertPunch(hitbox, source, damage, _pendingSpawns)
				: itemCollisionType is int type && entity is not ILinkSwordStateAwareRoomEntity && entity is IMeleeItemCollisionRoomEntity meleeTarget
				? meleeTarget.ApplyMeleeItemCollision(type, hitbox, source, damage, _pendingSpawns)
				: swordHittable.ApplySwordHit(hitbox, source, damage, knockbackStrength, _pendingSpawns);
			if (accepted && attackerKnockback is not null &&
				entity is ISwordAttackerKnockbackRoomEntity recoilSource &&
				recoilSource.TryGetSwordAttackerKnockback(knockbackStrength, out SwordAttackerKnockback response))
				attackerKnockback(response);
			return accepted;
		}
		_postObjectMeleeHitFactory = entity =>
		{
			if ((!deferAll && entity is not IPostObjectMeleeCollisionRoomEntity) ||
				entity is not ISwordHittableRoomEntity && !(collectItemDrops && entity is ILinkSwordCollectibleRoomEntity)) return null;
			return () =>
			{
				if (entity is IRoomEntityLifetime { Finished: true } || meleeActive?.Invoke() == false) return false;
				// updateItemsPost positions the sword after func_410d copies the rider.
				// collisionEffects also aims weapon recoil from that updated Link position.
				if (ridingSwordOwner is not null)
				{
					source = ridingSwordOwner.Position;
					hitbox = ridingSwordOwner.GetSwordHitbox();
					itemZ = ridingSwordOwner.MeleeItemZ;
					ridingSwordOwner = null;
				}
				if (!ApplyHit(entity)) return false;
				if (entity is IPostObjectMeleeCollisionRoomEntity { MeleeReportsContact: true } target)
					deferredContact?.Invoke(target.MeleeContactFlags);
				return true;
			};
		};
		using (var snapshot = new RoomEntitySnapshot(_activeEntities))
		foreach (IRoomEntity entity in snapshot.Entities)
		{
			if (collectItemDrops && !deferAll &&
				entity is ILinkSwordCollectibleRoomEntity collectible && entity is not IPostObjectMeleeCollisionRoomEntity)
			{
				// COLLISIONEFFECT_23 does not write Item.var2a, so collecting
				// a drop must not count as enemy contact for the sword.
				collectible.TryCollectWithSword(hitbox);
			}
			if (_postObjectMeleeHitFactory(entity) is { } deferred) _postObjectMeleeHits[entity] = deferred;
			else hit |= ApplyHit(entity);
			ProcessSpawns();
		}
		RemoveFinishedEntities();
		return hit;
	}

	internal void ApplyThrownObjectHit(
		Rect2 hitbox,
		int itemZ,
		int collisionZRadius,
		int damage)
	{
		_postObjectThrownHits.Add((hitbox, itemZ, collisionZRadius, damage));
		Vector2 source = hitbox.GetCenter();
		using (var snapshot = new RoomEntitySnapshot(_activeEntities))
		foreach (IRoomEntity entity in snapshot.Entities)
		{
			if (entity is IPostObjectItemCollisionRoomEntity) continue;
			if (entity is IThrownObjectCollisionRoomEntity { HasThrownObjectCollisionIdentity: true }) continue;
			if (entity is ISwordHittableRoomEntity or
				IItemCollisionHittableRoomEntity)
			{
				int targetZ =
					entity is IObjectCollisionHeightRoomEntity height
						? height.CollisionZ
						: 0;
				if (!ObjectCollisionZOverlaps(
						targetZ, itemZ, collisionZRadius))
				{
					continue;
				}
				if (entity is IItemCollisionHittableRoomEntity itemHittable)
				{
					itemHittable.ApplyItemCollision(
						RoomEntityItemCollision.ThrownObject,
						hitbox,
						source,
						damage,
						_pendingSpawns);
				}
				else
				{
					((ISwordHittableRoomEntity)entity).ApplySwordHit(
						hitbox,
						source,
						damage,
						EnemyKnockbackStrength.Normal,
						_pendingSpawns);
				}
			}
			ProcessSpawns();
		}
		RemoveFinishedEntities();
	}

	internal static bool ObjectCollisionXYOverlaps(Rect2 target, Rect2 other)
	{
		// checkObjectsCollidedFromVariables uses high bytes and includes
		// the negative summed-radius edge, excluding the positive edge.
		Vector2 targetCenter = target.GetCenter(), otherCenter = other.GetCenter();
		int radiusX = (int)((target.Size.X + other.Size.X) / 2);
		int radiusY = (int)((target.Size.Y + other.Size.Y) / 2);
		return ((Mathf.FloorToInt(otherCenter.X) - Mathf.FloorToInt(targetCenter.X) + radiusX) & 255) < ((radiusX * 2) & 255) &&
			((Mathf.FloorToInt(otherCenter.Y) - Mathf.FloorToInt(targetCenter.Y) + radiusY) & 255) < ((radiusY * 2) & 255);
	}

	internal static bool ObjectCollisionZOverlaps(
		int targetZ,
		int itemZ,
		int radius)
	{
		if (radius is <= 0 or > 0x7f)
			return false;
		// collisionEffects.s performs this in one-byte arithmetic:
		// enemyZ - itemZ + $07 must be below $0e.
		return ((targetZ - itemZ + radius) & 0xff) < radius * 2;
	}

	private void ResolveSeedCollisions(bool preMovement)
	{
		using var items = new RoomEntitySnapshot(_activeEntities);
		foreach (IRoomEntity entity in items.Entities)
		{
			if (entity is not ISeedProjectileRoomEntity
				{ CollisionEnabled: true } seed)
			{
				continue;
			}
			using var targets = new RoomEntitySnapshot(_activeEntities);
			foreach (IRoomEntity target in targets.Entities)
			{
				if (target is ISeedCollisionTarget || target is not ISeedHittableRoomEntity hittable ||
					(seed.SeedItem is ItemId.PegasusSeed or ItemId.GaleSeed || target is ISeedPreMovementCollisionTarget) != preMovement)
				{
					continue;
				}
				if (seed.SeedItem == ItemId.PegasusSeed && target is IObjectCollisionHeightRoomEntity height &&
					!ObjectCollisionZOverlaps(height.CollisionZ, seed.CollisionZ, 7)) continue;
				SeedHitResult result = seed.SeedItem == ItemId.GaleSeed && target is IGaleSeedTarget gale &&
					gale.TryCatchGale(seed.CollisionBounds, seed.CollisionZ, NextRandomValue)
					? SeedHitResult.Activate :
					target is ISeedHeightAwareHittableRoomEntity heightAware
						? heightAware.ApplySeedHitAtHeight(
							seed.CollisionBounds,
							seed.CollisionBounds.GetCenter(),
							seed.CollisionZ,
							seed.SeedItem,
							_pendingSpawns)
						: hittable.ApplySeedHit(
							seed.CollisionBounds,
							seed.CollisionBounds.GetCenter(),
							seed.SeedItem,
							_pendingSpawns);
				if (result == SeedHitResult.None)
				{
					continue;
				}
				ISeedBounceTarget? bounceTarget =
					target as ISeedBounceTarget;
				if (preMovement &&
					result == SeedHitResult.Bounce &&
					bounceTarget is null)
				{
					throw new InvalidOperationException(
						$"{target.GetType().Name} returned {result} from " +
						"the pre-movement seed-collision pass without " +
						$"implementing {nameof(ISeedBounceTarget)}.");
				}
				seed.OnCollision(
					result,
					result == SeedHitResult.Ignite ? hittable as ISeedBurnTarget : null,
					bounceTarget,
					_pendingSpawns, preMovement);
				break;
			}
		}
	}

	internal Vector2? ActiveScentSeedTarget()
	{
		Vector2? result = null;
		foreach (IRoomEntity entity in _activeEntities)
		{
			if (entity is ISeedProjectileRoomEntity
				{ ScentTarget: { } target })
			{
				// the original item loop leaves hFFB2/hFFB3 containing the
				// last active scent item's coordinates.
				result = target;
			}
		}
		return result;
	}

	// collisionEffects.s:@handleCollision reads w1Link for WEAPON_ITEM_INDEX
	// ($d6), not the reserved item's collision centre or active rider D1.
	private static Vector2 ProjectileKnockbackOrigin(IPlayerProjectileRoomEntity projectile, Player player) =>
		projectile is RickyPunchAttackRoomEntity or MooshStompAttackRoomEntity
			? player.Position : projectile.CollisionBounds.GetCenter();

	private static bool CompanionProjectileOverlapsHeight(IRoomEntity target, IObjectCollisionHeightRoomEntity projectile) =>
		ObjectCollisionZOverlaps(target is IObjectCollisionHeightRoomEntity height ? height.CollisionZ : 0,
			projectile.CollisionZ, 7);

	private void ResolvePlayerProjectileCollisions(Player player, bool companionsOnly = false)
	{
		using var items = new RoomEntitySnapshot(_activeEntities);
		foreach (IRoomEntity entity in items.Entities)
		{
			if (entity is DimitriMouthRoomEntity) continue;
			bool companion = entity is RickyPunchAttackRoomEntity or RickyTornadoRoomEntity or MooshStompAttackRoomEntity;
			if (companion != companionsOnly) continue;
			if (entity is not IPlayerProjectileRoomEntity
				{ CollisionEnabled: true } projectile)
			{
				continue;
			}
			using var targets = new RoomEntitySnapshot(_activeEntities);
			foreach (IRoomEntity target in targets.Entities)
			{
				if (target is IPostObjectItemCollisionRoomEntity) continue;
				if (companion && !CompanionProjectileOverlapsHeight(target, (IObjectCollisionHeightRoomEntity)projectile)) continue;
				if (target is not ISwordHittableRoomEntity &&
					target is not IItemCollisionHittableRoomEntity)
					continue;
				bool accepted =
					target is IItemCollisionHittableRoomEntity itemHittable
						? itemHittable.ApplyItemCollision(
							RoomEntityItemCollision.SwordBeam,
							projectile.CollisionBounds,
							ProjectileKnockbackOrigin(projectile, player),
							projectile.Damage,
							_pendingSpawns)
						: ((ISwordHittableRoomEntity)target).ApplySwordHit(
							projectile.CollisionBounds,
							ProjectileKnockbackOrigin(projectile, player),
							projectile.Damage,
							EnemyKnockbackStrength.Normal,
							_pendingSpawns);
				if (!accepted)
				{
					continue;
				}
				projectile.OnEnemyCollision(_pendingSpawns);
				if (projectile is not (RickyPunchAttackRoomEntity or RickyTornadoRoomEntity or MooshStompAttackRoomEntity)) break;
			}
		}
	}

	private void ResolveBombExplosionCollisions()
	{
		using var items = new RoomEntitySnapshot(_activeEntities);
		foreach (IRoomEntity entity in items.Entities)
		{
			if (entity is BombchuRoomEntity) continue; // source item/target order owns this post-object scan.
			if (entity is not IBombExplosionRoomEntity
				{ CollisionEnabled: true } bomb)
			{
				continue;
			}
			using var targets = new RoomEntitySnapshot(_activeEntities);
			foreach (IRoomEntity target in targets.Entities)
			{
				if (target is IPostObjectItemCollisionRoomEntity or IBombCollisionRoomEntity { HasBombCollisionIdentity: true }) continue;
				if (ReferenceEquals(entity, target) ||
					(target is not ISwordHittableRoomEntity &&
					 target is not IItemCollisionHittableRoomEntity))
				{
					continue;
				}
				int targetZ =
					target is IObjectCollisionHeightRoomEntity height
						? height.CollisionZ
						: 0;
				if (!ObjectCollisionZOverlaps(
						targetZ,
						bomb.CollisionZ,
						bomb.CollisionZRadius))
				{
					continue;
				}
				if (target is IItemCollisionHittableRoomEntity itemHittable)
				{
					itemHittable.ApplyItemCollision(
						RoomEntityItemCollision.Bomb,
						bomb.CollisionBounds,
						bomb.CollisionBounds.GetCenter(),
						bomb.Damage,
						_pendingSpawns);
				}
				else
				{
					((ISwordHittableRoomEntity)target).ApplySwordHit(
						bomb.CollisionBounds,
						bomb.CollisionBounds.GetCenter(),
						bomb.Damage,
						EnemyKnockbackStrength.High,
						_pendingSpawns);
				}
				ProcessSpawns();
			}
		}
	}

	private void ResolveBossBombCatches()
	{
		using var targets = new RoomEntitySnapshot(_activeEntities);
		foreach (IRoomEntity target in targets.Entities)
		{
			if (target is not IBombCatchRoomEntity catcher)
				continue;
			using var items = new RoomEntitySnapshot(_activeEntities);
			foreach (IRoomEntity entity in items.Entities)
			{
				if (entity is BombRoomEntity
					{
						Finished: false
					} bomb &&
					catcher.TryCatchBomb(bomb.Bomb))
				{
					return;
				}
			}
		}
	}

	internal void ResolveMapleBombPulling(MapleEncounter maple)
	{
		foreach (IRoomEntity entity in _activeEntities.OrderBy(DynamicItemSlotOf))
		{
			if (entity is not BombRoomEntity
				{
					Finished: false,
					Bomb: { CanMaplePull: true }
				} bomb ||
				!maple.OverlapsBomb(bomb.Bomb))
			{
				continue;
			}
			maple.BeginBombPull();
			if (bomb.Bomb.PullTowardMaple(maple.Position))
				maple.BeginBombStun();
			return;
		}
	}

	internal bool TrySpawnSwordBeam(Vector2 linkPosition, int direction)
	{
		if (!DynamicItemSlotAvailable) return false;
		foreach (IRoomEntity entity in _activeEntities)
		{
			if (entity is SwordBeamRoomEntity { Finished: false })
				return false;
		}
		_pendingSpawns.Add(new SwordBeamSpawn(linkPosition, direction));
		ProcessSpawns();
		return true;
	}

	internal bool TryPickupBomb(
		Player player,
		out BombEffect? bomb)
	{
		foreach (IRoomEntity entity in _activeEntities)
		{
			if (entity is BombRoomEntity
				{
					Finished: false
				} bombEntity &&
				bombEntity.Bomb.OverlapsForPickup(player))
			{
				bomb = bombEntity.Bomb;
				return true;
			}
		}
		bomb = null;
		return false;
	}

	private DebugObjectCatalog? _debugCatalog;
	internal DebugObjectCatalog DebugCatalog => _debugCatalog ??= new(AssetRoot);

	internal bool TrySpawnDebugEnemy(int id, int subId, Vector2 position, out string error)
	{
		if (!CanSpawnDebugObject(position, out error)) return false;
		var entry = DebugCatalog.Enemies.FirstOrDefault(e => e.Id == id && e.SubId == subId);
		if (entry?.Supported == true) return TrySpawnEnemy(id, subId, position, "Debug spawn", out error);
		error = $"Enemy ${id:x2}:${subId:x2} has no standalone spawn handler. {entry?.Source ?? "No imported native ID/subid."}";
		return false;
	}

	internal bool TrySpawnEnemy(int id, int subId, Vector2 position, string source, out string error, byte? nativeEnabled = null)
	{
		// native interactions can allocate while scrolling; the debug entry
		// adds its separate transition gate before this common pool operation.
		if (!CanSpawnRoomObject(position,out error)) return false;
		int slot = EnemySlots.FindFree();
		if (slot < 0)
		{
			error = $"Enemy ${id:x2}:${subId:x2}: all $10 enemy slots are occupied.";
			return false;
		}
		IRoomEntity? entity = _factory.CreateStandaloneEnemy(id,subId,_roomForActiveEntities,position,source,out error);
		if (entity is null) return false;
		EnemySlots.Bind(entity,slot);
		if (nativeEnabled is byte enabled) EnemySlots.PublishNativeEnabled(slot, enabled);
		AddEntity(entity);
		return true;
	}

	internal bool TrySpawnDebugItemDrop(int subId, Vector2 position, out string error)
	{
		if (!CanSpawnDebugObject(position, out error))
			return false;
		if (!ItemDrops.IsRuntimeSupported(subId))
		{
			error = $"PART_ITEM_DROP ${subId:x2} has no supported runtime handler.";
			return false;
		}
		if (TryCreatePart(new ItemDropSpawn(subId, position))) return true;
		error = $"PART_ITEM_DROP ${subId:x2}: all $10 PART slots are occupied.";
		return false;
	}

	private bool CanSpawnDebugObject(Vector2 position, out string error)
	{
		if (_screenTransitionActive)
		{
			error = "Wait for an active room with no transition.";
			return false;
		}
		return CanSpawnRoomObject(position, out error);
	}

	private bool CanSpawnRoomObject(Vector2 position, out string error)
	{
		error = string.Empty;
		if (_disposed || _roomForActiveEntities is null)
			error = "Wait for an active room with no transition.";
		else if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) ||
			position.X != MathF.Truncate(position.X) || position.Y != MathF.Truncate(position.Y) ||
			position.X < 0 || position.Y < 0 ||
			position.X >= _roomForActiveEntities.Width || position.Y >= _roomForActiveEntities.Height)
			error = "Spawn coordinates must be whole pixels inside the playable room.";
		return error.Length == 0;
	}

	internal Node2D Spawn(RoomEntitySpawn spawn)
	{
		PrepareSpecialObjectSpawn(spawn);
		return AddEntity(_factory.Create(spawn, _roomForActiveEntities)).Node;
	}

	internal T Spawn<T>(RoomEntitySpawn spawn) where T : Node2D
	{
		return (T)Spawn(spawn);
	}

	internal Node2D? TryCreateInteraction(RoomEntitySpawn spawn) => TryCreateInteractionEntity(spawn)?.PresentationNode;

	internal IRoomEntity? TryCreateInteractionEntity(RoomEntitySpawn spawn)
	{
		// checked objectCreateInteraction: reject before constructing a node.
		// The live $d2-$df walk owns initialization in physical slot order.
		if (!InteractionSlotAvailable) return null;
		return AddEntity(_factory.Create(spawn, _roomForActiveEntities));
	}

	internal void ReplaceEventOwnedNpc(NpcCharacter actor, IRoomEntity replacement) =>
		ReplacePlacedNpcDispatch<EventOwnedNpcRoomEntity>(actor, replacement);

	internal void ReplacePlacedNpcDispatch<TOriginal>(NpcCharacter actor, IRoomEntity replacement)
		where TOriginal : IRoomEntity
	{
		IRoomEntity original = _activeEntities.Single(entity => ReferenceEquals(entity.PresentationNode, actor));
		if (original is not TOriginal || original is INativeInteractionRoomEntity ||
			!ReferenceEquals(replacement.PresentationNode, actor))
			throw new InvalidOperationException($"NPC ${actor.Record.Id:x2}:${actor.Record.SubId:x2}: cannot transfer {original.GetType().Name} dispatch.");
		int index = _activeEntities.IndexOf(original);
		int slot = InteractionSlots.RequireIndex(original);
		if (original is INativeInteractionSlotBinding originalBinding)
			originalBinding.ReleaseNativeInteractionSlot();
		InteractionSlots.Release(original);
		// the placed event adapter reserves the page but has no native
		// byte owner. A native replacement binds that page on transfer.
		if (replacement is INativeInteractionSlotBinding) InteractionSlots.Bind(replacement, slot);
		else InteractionSlots.RestoreOwner(replacement, slot);
		_activeEntities[index] = replacement;
		UnregisterNpcTalkLifecycle(original);
		RegisterNpcTalkLifecycle(replacement);
		BindNpcInput(replacement, actor);
		BindNativePresentation(replacement);
		ApplyNativeDrawOrder(replacement);
	}

	internal void ClearDynamicInteractions()
	{
		// bank0.s:clearDynamicInteractions preserves reserved $d0/$d1,
		// enemies and PARTs. Native cutscenes supply the replacement stream.
		foreach (var entity in _activeEntities.Where(entity =>
			(InteractionSlots.IndexOf(entity) is var slot && slot >= 0) && slot >= 2).ToArray())
		{
			_activeEntities.Remove(entity);
			FreeEntity(entity);
		}
	}

	internal void RetireEntity(IRoomEntity entity)
	{
		if (!_activeEntities.Remove(entity)) return;
		FreeEntity(entity);
	}

	internal IRoomEntity ReplaceInteraction(IRoomEntity original, RoomEntitySpawn spawn)
	{
		int slot = InteractionSlots.RequireIndex(original);
		RetireEntity(original);
		IRoomEntity replacement = _factory.Create(spawn, _roomForActiveEntities);
		InteractionSlots.Bind(replacement, slot);
		AddEntity(replacement);
		return replacement;
	}

	// scripting.s:scriptCmd_spawnItem ($de). The child owns collection and display.
	internal GroundTreasurePickup? TrySpawnScriptTreasure(int id, int subId, Player link, string source, int textboxFlags = 0)
	{
		if (!InteractionSlotAvailable) return null;
		var treasure = Treasures.GetObject(id, subId);
		var request = GroundTreasureGrantRequest.FromNativeObject(_roomForActiveEntities, 0,
			Mathf.FloorToInt(link.Position.Y), Mathf.FloorToInt(link.Position.X), treasure, source) with
		{
			TextboxFlags = textboxFlags
		};
		return Spawn<GroundTreasurePickup>(new GroundTreasureGrantSpawn(request, link.ObjectZHigh));
	}

	internal GroundTreasurePickup SpawnGroundTreasure(
		GroundTreasureGrantRequest request, int zHigh = 0) =>
		Spawn<GroundTreasurePickup>(new GroundTreasureGrantSpawn(request, unchecked((byte)zHigh)));

	internal bool TryCreateGroundTreasure(GroundTreasureGrantRequest request)
	{
		if (!InteractionSlotAvailable) return false;
		// native treasure grants read the active room at collection, including
		// a state-zero controller retained across a scrolling room activation.
		AddEntity(_factory.Create(new GroundTreasureGrantSpawn(request with
		{
			Group = _roomForActiveEntities.Group, Room = _roomForActiveEntities.Id
		}),_roomForActiveEntities));
		return true;
	}

	internal GroundTreasurePickup GrantGroundTreasure(
		GroundTreasureGrantRequest request,
		Player player)
	{
		if (request.SpawnMode != TreasureSpawnMode.Instant)
		{
			throw new InvalidOperationException(
				$"Immediate ground-treasure grant from {request.Source} " +
				$"uses spawn mode ${request.SpawnMode:x2} instead of $00.");
		}
		GroundTreasurePickup treasure =
			Spawn<GroundTreasurePickup>(new GroundTreasureGrantSpawn(request));
		ActivateGroundTreasure(treasure, player, immediate: true);
		return treasure;
	}

	internal void SpawnBreakableDrop(int dropType, Vector2 position, bool dugUp)
	{
		int? subId = ItemDrops.DecideBreakableDrop(dropType, _random, _inventory, _saveData);
		// decideItemDropForBrokenTile consumes RNG before getFreePartSlot.
		if (subId.HasValue && PartSlotAvailable)
			Spawn<ItemDropEffect>(new ItemDropSpawn(subId.Value, position,
				BreakableTileBreak.NativeDropAngle(RuntimeState), DugUp: dugUp, AllocatedByGetFreePartSlot: true));
	}

	internal void SpawnBreakableDrop(int dropType, Vector2 position) =>
		SpawnBreakableDrop(dropType, position, dugUp: false);

	internal void SpawnItemHazardEffect(
		Vector2 position,
		HazardType hazard,
		ObjectFellInHoleKind? objectKind = null)
	{
		if (hazard is HazardType.Water or
			HazardType.Lava)
		{
			TryCreateSplash(position, hazard);
		}
		else if (hazard == HazardType.Hole)
		{
			if (InteractionSlotAvailable)
				Spawn<FallingDownHoleEffect>(new FallingDownHoleSpawn(position, ObjectKind: objectKind));
		}
	}

	internal void ClearPhysicalPlayerItems()
	{
		NativeShooterWeapon.Clear(_runtimeState);
		// bank0.s:clearAllItemsAndPutLinkOnGround clears the physical Item
		// slots without collision, explosion, loot, or ordinary finish effects.
		Shovel?.ClearChild();
		Bracelet?.ClearPhysicalChild();
		Somaria?.Cancel();
		Biggoron?.Cancel();
		RodOfSeasons?.Cancel();
		BoomerangParentSourceCache?.Clear();
		BombchuParentSourceCache?.Clear();
		using (var snapshot = new RoomEntitySnapshot(_activeEntities))
		foreach (IRoomEntity entity in snapshot.Entities)
		{
			if (entity is SomariaBlockRoomEntity somaria)
			{
				somaria.ClearPhysicalItem();
				continue;
			}
			// an attached burning-enemy flame represents PART$12; clearing
			// Items must not strand its burn target. Free flames remain Items.
			if (entity is EmberSeedRoomEntity { IsFlamePart: true }) continue;
			if (entity is not (INativeItemRoomEntity or IPlayerProjectileRoomEntity or ISeedProjectileRoomEntity or BombRoomEntity or BoomerangRoomEntity or BombchuRoomEntity or PegasusDustRoomEntity))
				continue;
			_activeEntities.Remove(entity);
			FreeEntity(entity);
		}
	}

	internal void MarkPreviousSomariaBlock()
	{
		if (_dynamicItems.FindItem(0x18) is SomariaBlockRoomEntity previous)
			previous.Block.Flags |= 0x20;
	}

	internal BoomerangItem? TryCreateBoomerang(Vector2 position, int angle, int zHigh, int subId, int parentSlot, Action<Vector2>? breakTile)
	{
		// itemCreateChildWithID/getFreeItemSlotWithObjectCap: the existing
		// ITEM$06 still counts while hidden in its four-update catch state.
		if (_dynamicItems.FindItem(TreasureId.Boomerang) is not null || !DynamicItemSlotAvailable) return null;
		return Spawn<BoomerangItem>(new BoomerangSpawn(position, angle, zHigh, subId, parentSlot, breakTile));
	}

	internal bool TryCreateBombchu(Player player)
	{
		if (_dynamicItems.FindItem(0x0d) is not null || !DynamicItemSlotAvailable) return false;
		Spawn<BombchuItem>(new BombchuSpawn(player, _roomForActiveEntities.Group, player.PrecisePosition, player.ItemCreationZFixed));
		return true;
	}

	internal bool TryCreateSplash(Vector2 position, HazardType hazard,int subId=0)
	{
		// linkCreateSplash/objectCreateInteractionWithSubid00 check the
		// shared physical pool before creating $03/$04. State0 owns the cue.
		if (!InteractionSlotAvailable) return false;
		Spawn<SplashEffect>(new EnemySplashSpawn(position, hazard,SubId:subId));
		return true;
	}

	internal void CreateBombchuHazard(int kind, Vector2 point, int z)
	{
		if (!InteractionSlotAvailable) return;
		SpawnItemHazardEffect(point + Vector2.Down * z,
			kind switch { 1 => HazardType.Water, 2 => HazardType.Hole, 4 => HazardType.Lava,
				_ => throw new NotSupportedException($"ITEM$0d hazard ${kind:x2} is not represented.") }, ObjectFellInHoleKind.Bombchu);
	}

	internal void RequestSomariaPush(int direction)
	{
		// findItemWithID is independent of tile position and state; a stale
		// $da tile with no ITEM$18 consumes the push attempt without a spawn.
		if (_dynamicItems.FindItem(0x18) is SomariaBlockRoomEntity block)
			block.Block.RequestPush(direction);
	}

	internal bool TryCreateSomariaBlock(Player player, int group, Vector2 position, int z)
	{
		if (!DynamicItemSlotAvailable) return false;
		AddEntity(new SomariaBlockRoomEntity(_roomForActiveEntities,group,player,position,z,_animationTick,
			OnSoundRequested,
			(point,height)=>
			{
				if (InteractionSlotAvailable)
					Spawn<StationaryDebrisEffect>(new PuzzlePuffSpawn(point,SoundId.SndPoof,ZHigh:height));
			},
			(kind,point,height)=>
			{
				if (!InteractionSlotAvailable) return;
				SpawnItemHazardEffect(point+Vector2.Down*height,
				kind switch { 1=>HazardType.Water, 2=>HazardType.Hole, 4=>HazardType.Lava,
					_=>throw new NotSupportedException($"ITEM$18 hazard ${kind:x2} is not represented.") },
					ObjectFellInHoleKind.CaneOfSomariaBlock);
			}));
		return true;
	}

	/// <summary>Bank0 clearScreenVariablesAndWramBank1: retire all live
	/// objects and clear Link until a subsequent room initialization.</summary>
	internal void ClearFullscreenCutsceneObjects(RoomSession rooms, Player player)
	{
		if (!ReferenceEquals(rooms.RuntimeState, _runtimeState))
			throw new ArgumentException("Fullscreen cutscene requires the current room session.", nameof(rooms));
		ClearNativeObjectBank(player);
		rooms.ClearScreenVariables();
	}

	internal void ClearNativeObjectBank(Player player)
	{
		player.ClearNativeItemParents();
		Clear();
		player.ClearLinkObjectForCutscene();
		for (int address = 0xd000; address <= OracleRuntimeState.WramEnd; address++)
			_runtimeState.SetWramByte(address, 0);
	}

	/// <summary>clearWramBank1 followed by w1Link.enabled=$03, retaining the cleared state until Link's next visit.</summary>
	internal void ReallocateNativeLinkAfterObjectBankClear(Player player, Vector2 position)
	{
		ClearNativeObjectBank(player);
		player.WarpTo(position, recordSafe:false, preserveNativeAnimation:true);
		player.Face(Vector2I.Up);
		player.ClearNativeLinkRegistersForRoomLoad();
		_runtimeState.SetWramByte(0xd000, 3);
	}

	public void Clear()
	{
		NativePunchWeapon.Clear(_runtimeState);
		NativeShooterWeapon.Clear(_runtimeState);
		Shovel?.ClearChild();
		Bracelet?.ClearPhysicalChild();
		_platformRiding.BeginUpdate(0);
		ReservedKeyDoor?.Cancel();
		ReservedPushBlock?.Cancel();
		_grabbableObjects.Clear();
		_postObjectMeleeHits.Clear();
		_postObjectMeleeHitFactory = null;
		_postObjectLinkContacts.Clear();
		_postObjectThrownHits.Clear();
		SwitchHook?.Cancel();
		Somaria?.Cancel();
		Biggoron?.Cancel();
		RodOfSeasons?.Cancel();
		BoomerangParentSourceCache?.Clear();
		BombchuParentSourceCache?.Clear();
		_specialObjectsUpdatedBeforePlayer.Clear();
		_specialObjectPassVisited = _nativeEntityWalkActive = false;
		_preShockBackgroundPalettes = null;
		_activeObjectPaletteOverride = null;
		ClearEntities(_outgoingEntities);
		ClearEntities(_activeEntities);
		_dynamicItems.Clear();
		EnemySlots.Clear();
		// clearEnemies clears inactive bytes too. PART$23 writes through
		// this ENEMY.counter2 alias even when no enemy owns the page.
		for (int slot = 0; slot < 16; slot++) _runtimeState.SetWramByte(0xd087 + slot * 0x100, 0);
		PartSlots.Clear();
		InteractionSlots.Clear();
		_unreleasedEnemyCounts = 0;
		_enemyCountOffset = 0;
		_pendingSpawns.Clear();
		_pendingRoomWarp = null;
		_screenTransitionActive = false;
		_scrollInitialized.Clear();
		_incomingTransitionDrawOffset = Vector2.Zero;
		_enemyFrameAccumulator = 0.0;
		_screenTransitionFrameAccumulator = 0.0;
		_screenShakeCounter = 0;
		_horizontalScreenShakeCounter = 0;
		_screenShakeMagnitude = 0;
		_linkCollisionsAndMenuDisabled = false;
		_smogLinkAndMenuLocked = false;
		_bossShutterSignal.Clear();
		ScreenShakeChanged?.Invoke(Vector2.Zero);
	}

	internal void ClearRecentEnemyDefeats() => _recentEnemyDefeats.Clear();

	private void AddRoomEntities(
		int group,
		OracleRoomData room,
		EnemyPlacementContext placementContext,
		bool notifyEntry = true)
	{
		using var diagnostics = OracleRoomLoadDiagnostics.Begin("objects", group, room.Id);
		// loadTilesetAndRoomLayout's tile handlers allocate before initializeRoom.
		foreach (var entity in _factory.CreateRoomLoadEntities(group, room, placementContext))
			AddEntity(entity);
		// bank0.initializeRoom can return before room code, remembered actors,
		// the placed stream and static objects. Allocation failure still returns.
		if (_factory.TryCreateRoomInitializationOverride(group, room, out var replacement))
		{
			if (replacement is not null) AddEntity(replacement);
			if (notifyEntry) RoomInitialized?.Invoke(group, room);
			return;
		}
		_runtimeState.SetField("wDiggingUpEnemiesForbidden", 0);
		RestoreDebugNativeItems();
		RoomInitializing?.Invoke(group, room);
		foreach (IRoomEntity entity in _factory.CreateRoomInitializationEntities(group, room))
			AddEntity(entity);
		InitializeRememberedCompanion(group, room);
		InitializeMaple(group, room);
		foreach (var entity in _factory.CreatePrePlacementEntities(group, room))
			AddEntity(entity);
		_bossShutterSignal.Clear();
		_smogLinkAndMenuLocked = false;
		// loadTilesetAndRoomLayout runs the common tile substitutions before
		// parseObjectData. Layout shutters $78-$7f can exist only in that
		// layout and therefore must be opened before placed entities are read.
		DungeonShutterEntry.Apply(room, placementContext, _factory.OpenShutterTile, _factory.GetDungeonIndex(room), _animationTick());
		// wActiveTriggers is room-local scratch state cleared by room loading.
		_activeTriggers = 0;
		_platformRiding.BeginUpdate(0);
		_runtimeState.SetField("wLever1PullDistance", 0);
		_runtimeState.SetField("wLever2PullDistance", 0);
		if (NativeObjectStreamDatabase.For(AssetRoot).RootAllowed(_runtimeState))
			ParseRoomObjects(group, room, placementContext, diagnostics);
		// initializeRoom parses the persistent static buffer even when Ages'
		// ordinary root is disabled. Content construction follows that phase.
		if (!ReconstructingDebugObjects)
		foreach (var source in StaticObjectState.InRoom(_runtimeState, room.Id))
		{
			bool available = source.Type switch
			{
				3 => InteractionSlotAvailable, 4 => EnemySlotAvailable, 5 => PartSlotAvailable,
				_ => throw new NotSupportedException($"{source.Source}: unsupported static type${source.Type:x2}.")
			};
			if (!available) continue;
			AddEntity(_factory.CreateStaticObject(source, room));
		}
		foreach (IRoomEntity entity in _factory.CreateStaticRoomEntities(group, room))
		{
			if (entity.NativePool == NativeObjectPool.Interaction && !InteractionSlotAvailable)
			{
				FreeEntity(entity);
				continue;
			}
			AddEntity(entity);
		}
		diagnostics?.Mark("construction");
		foreach (var entity in _activeEntities)
		{
			InitializeCompanionRoomEntity(entity);
		}
		// initializeRoom returns to checkPlayRoomMusic before object state zero.
		// Native cutscene callers retain their explicit music handoff.
		if (notifyEntry) RoomInitialized?.Invoke(group, room);
		RefreshNpcState(_activeEntities);
		diagnostics?.Mark("npc-state");
		if (notifyEntry) RoomEntitiesLoaded?.Invoke(group, room);
		diagnostics?.Mark("events");
	}

	private void ParseRoomObjects(int group, OracleRoomData room,
		EnemyPlacementContext placementContext, OracleRoomLoadDiagnostics? diagnostics)
	{
		// parseObjectData clears wNumEnemies even when outgoing slots are
		// retained during a scroll. Its $cfc0 clear preserves later scratch.
		_unreleasedEnemyCounts = 0;
		_enemyCountOffset = 0;
		// parseObjectData loads wEnemyPlacement.killedEnemiesBitset from the
		// last-eight-room list before rebuilding w4RandomBuffer.
		EnemyPlacementReservations.BeginRoomParse(_runtimeState);
		_recentEnemyDefeats.BeginRoom(room.Id);
		_runtimeState.SetWramByte(EnemyPlacementMemory.KilledEnemies,ActiveRoomDefeatBitset);
		// parseObjectData clears wEnemyPlacement, then rebuilds w4RandomBuffer.
		// This consumes 256 values from the game-wide RNG on every room parse.
		_random.BeginRoomParse();
		diagnostics?.Mark("native-setup");
		using (var streamDiagnostics = OracleRoomLoadDiagnostics.Begin("object-stream", group, room.Id))
		{
			foreach (IRoomEntity entity in _factory.CreateRoomEntities(
				group, room, placementContext))
			{
				streamDiagnostics?.Mark(entity.GetType().Name);
				// direct placements share the pool with retained outgoing objects.
				if (NeedsInteractionSlot(entity) && !InteractionSlotAvailable)
				{
					FreeEntity(entity);
					continue;
				}
				AddEntity(entity);
				streamDiagnostics?.Mark("attach");
			}
		}
	}

	private void RefreshNpcState()
	{
		RefreshNpcState(_outgoingEntities);
		RefreshNpcState(_activeEntities);
	}

	private int CountRoomEnemies()
	{
		int contributions = CountRoomEnemyContributions();
		int count = contributions+_enemyCountOffset;
		// common decNumEnemies returns at zero. Rebase after a guarded
		// decrement (or byte overflow) so a later new owner increments from
		// the resulting byte rather than cancelling an obsolete contribution.
		byte current = count < 0 ? (byte)0 : unchecked((byte)count);
		_enemyCountOffset = current-contributions;
		return current;
	}

	private int CountRoomEnemyContributions()
	{
		int count = _unreleasedEnemyCounts;
		foreach (IRoomEntity entity in _activeEntities)
		{
			if (entity is IRoomEnemyCounterEntity { CountsAsEnemy: true })
				count++;
		}
		return count;
	}

	internal void ClearRoomEnemyCount()
	{
		// INTERAC$13 state3 writes zero, including any contribution added
		// during its delay. Retain those owners: a later native increment or
		// decrement still uses its native byte/zero-guard rule after a clear.
		SetNativeRoomEnemyCount(0);
	}
	internal void SetNativeRoomEnemyCount(byte count) => _enemyCountOffset=count-CountRoomEnemyContributions();

	internal void RetainPlacementCount(int flags)
	{
		// plain enemyDelete and op$06's failed placement leave wNumEnemies intact.
		if ((flags & 0x02) == 0) _unreleasedEnemyCounts++;
	}

	internal bool BossShuttersClosed()
	{
		foreach (IRoomEntity entity in _activeEntities)
		{
			if (entity is IBossShutterState { BossIntroReady: false })
				return false;
		}
		return true;
	}

	internal void BeginScreenShake(int updates)
	{
		if (updates <= 0)
			throw new ArgumentOutOfRangeException(nameof(updates));
		_screenShakeCounter = updates;
		_horizontalScreenShakeCounter = updates;
	}

	internal void BeginVerticalScreenShake(int updates)
	{
		if (updates <= 0)
			throw new ArgumentOutOfRangeException(nameof(updates));
		_screenShakeCounter = updates;
	}

	internal void BeginHorizontalScreenShake(int updates)
	{
		if (updates <= 0)
			throw new ArgumentOutOfRangeException(nameof(updates));
		_horizontalScreenShakeCounter = updates;
	}

	// commonBossCode.s enemyBoss_beginMiniboss and the intro handlers
	// own these two raw bytes. This is not the boss-death collision gate.
	internal void LockNativeMinibossIntro()
	{
		_runtimeState.SetField("wDisabledObjects",1);
		_runtimeState.SetField("wMenuDisabled",1);
	}

	internal void ReleaseNativeMinibossIntro()
	{
		_runtimeState.SetField("wDisabledObjects",0);
		_runtimeState.SetField("wMenuDisabled",0);
	}

	internal void DisableLinkCollisionsAndMenu() =>
		_linkCollisionsAndMenuDisabled = true;

	internal void EnableLinkCollisionsAndMenu() =>
		_linkCollisionsAndMenuDisabled = false;

	// INTERAC$33 owns wDisabledObjects=$01 plus wMenuDisabled. Do not route
	// this through the broad room freeze or wDisableLinkCollisionsAndMenu.
	internal void LockSmogLinkAndMenu() => _smogLinkAndMenuLocked = true;
	internal void ReleaseSmogLinkAndMenu() => _smogLinkAndMenuLocked = false;

	internal void SetScreenShake(int y, int x, int magnitude)
	{
		if ((uint)y > 255 || (uint)x > 255 || (uint)magnitude > 2)
			throw new ArgumentOutOfRangeException(nameof(magnitude));
		_screenShakeCounter = y;
		_horizontalScreenShakeCounter = x;
		_screenShakeMagnitude = magnitude;
		if (y == 0 && x == 0) ScreenShakeChanged?.Invoke(Vector2.Zero);
	}

	// bank0.updateCamera gates position, scroll registers and shake together.
	internal bool NativeCameraUpdatesAllowed => !CameraUpdatesDisabledSource() &&
		(_runtimeState.ReadField("wScrollMode") & 5) != 0;

	internal void AdvanceNativeCameraScreenShake()
	{
		if (NativeCameraUpdatesAllowed) UpdateScreenShake();
	}

	internal void UpdateScreenShake()
	{
		if (_screenShakeCounter == 0 &&
			_horizontalScreenShakeCounter == 0)
		{
			ScreenShakeChanged?.Invoke(Vector2.Zero);
			return;
		}
		// bank1.updateScreenShake: one shared RNG draw per active axis, Y first.
		int[] amounts = _screenShakeMagnitude switch
		{
			0 => [-2, -1, 1, 2],
			1 => [-1, -1, 1, 1],
			2 => [-3, -3, 3, 3],
			_ => throw new InvalidOperationException("Invalid wScreenShakeMagnitude.")
		};
		int y = 0;
		int x = 0;
		if (_screenShakeCounter != 0)
		{
			y = amounts[_random.Next().Value & 3];
			_screenShakeCounter--;
		}
		if (_horizontalScreenShakeCounter != 0)
		{
			x = amounts[_random.Next().Value & 3];
			_horizontalScreenShakeCounter--;
		}
		Vector2 offset = new(x, y);
		ScreenShakeChanged?.Invoke(offset);
	}

	internal int RoomEnemyCount => CountRoomEnemies();

	internal bool TriggerIsActive(int bit)
	{
		if (bit is < 0 or > 7)
			throw new ArgumentOutOfRangeException(nameof(bit));
		return (_activeTriggers & (1 << bit)) != 0;
	}

	internal void WriteActiveTriggers(byte value) => _activeTriggers = value;

	internal void SetTrigger(int bit, bool active)
	{
		if (bit is < 0 or > 7)
			throw new ArgumentOutOfRangeException(nameof(bit));
		int mask = 1 << bit;
		_activeTriggers = active
			? (byte)(_activeTriggers | mask)
			: (byte)(_activeTriggers & ~mask);
	}

	internal void OnGashaInteractionRequested(
		GashaSpotInteraction interaction,
		Player player) => GashaInteractionRequested?.Invoke(interaction, player);

	internal void OnGashaNutCaught(
		GashaSpotInteraction interaction,
		Player player) => GashaNutCaught?.Invoke(interaction, player);

	private void RefreshNpcState(IEnumerable<IRoomEntity> entities) => _factory.RefreshState(entities);

	internal void InitializeCompanionRoomEntity(IRoomEntity entity)
	{
		if(entity is not IRoomInitializedCompanion companion || companion.RoomInitialization is not null ||
			entity is IPlayerRideableRoomEntity{LinkRiding:true} || _runtimeState.SpecialObjectSlotState != AnimalCompanionState.Initializing)return;
		companion.RoomInitialization=CreateCompanionRoomInitialization();
		entity.Node.Visible=false;
	}
	private CompanionRoomInitialization CreateCompanionRoomInitialization()=>new(()=>_roomForActiveEntities,_saveData??throw new InvalidOperationException("Animal companion initialization requires live save state."),_runtimeState,
			position=>TimeWarpPositionOccupied(_companionSolidPositions??=new(),_roomForActiveEntities.GetPackedPosition(position)));
	internal IRoomEntity AddEntity(IRoomEntity entity)
	{
		if (entity is INativeSpecialObjectRoomEntity native) BindSpecialObject(native);
		if (entity.PresentationNode is EnemyCharacter enemy)
		{
			enemy.TryCreateKnockbackDust = TryCreateKnockbackDust;
			enemy.BindMovementMemory(_runtimeState);
			enemy.BindNativePartAllocation(TryCreateQueuedPart, PartSlots.CanAllocate);
			enemy.BindNativeEnemyAllocation(TryCreateEnemy);
		}
		int dynamicId=DynamicItemId(entity);
		int? restoredItemSlot = (entity as INativeItemRoomEntity)?.NativeReconstructionSlot;
		if (restoredItemSlot is not null && !ReconstructingDebugObjects)
			throw new InvalidOperationException($"ITEM${dynamicId:x2}: saved-slot binding requires debug reconstruction.");
		// setObjectsEnabledTo2 retains outgoing ITEM allocations until
		// clearItemsWithEnabled2. Held enabled=$03 children keep that slot
		// when transferred back to the active set at scroll completion.
		int dynamicSlot = dynamicId < 0 ? -1 : _dynamicItems.TryAllocate(entity,dynamicId,
			()=> (_activeEntities.Contains(entity) || _outgoingEntities.Contains(entity)) &&
				entity is not IRoomEntityLifetime {Finished:true} && DynamicItemId(entity)>=0, restoredItemSlot,
			()=>DynamicItemId(entity));
		if (dynamicId >= 0 && dynamicSlot < 0)
		{
			FreeEntity(entity);
			throw new NotSupportedException($"ITEM${dynamicId:x2}: caller requested creation with all dynamic slots $d7-$db occupied; use a checked allocation path.");
		}
		if (entity is INativeItemRoomEntity nativeItem)
			nativeItem.BindNativeItemSlot(dynamicSlot);
		if (entity is BombRoomEntity bomb)
			bomb.Bomb.BindNativeEnabled(_dynamicItems.BindNativeEnabled(dynamicSlot, entity));
		// Native seeds from Satchel, Shooter and Slingshot share
		// itemCreateChildWithID: getFreeItemSlot returns enabled zero,
		// the child creator increments it to one before state zero.
		if (entity is EmberSeedRoomEntity { IsFlamePart: false })
			_dynamicItems.BindNativeEnabled(dynamicSlot, entity)(0xff, 1);
		if (entity is SomariaBlockRoomEntity somaria)
			somaria.Block.BindNativeEnabled(_dynamicItems.BindNativeEnabled(dynamicSlot, entity),
				() => _runtimeState.ReadWramByte(dynamicSlot << 8));
		if (entity is INativeBraceletRoomEntity grabbable)
			grabbable.BindGrabbablePublisher(PublishGrabbableObject);
		if (entity.NativePool == NativeObjectPool.Interaction && (entity is NpcCharacterRoomEntityAdapter or NpcTalkRoomEntity || entity is INativeInteractionRoomEntity and ITalkTarget) &&
			entity.PresentationNode is NpcCharacter npcActor)
			BindNpcInput(entity, npcActor);
		if (NeedsInteractionSlot(entity))
		{
			int slot;
			if (entity is INativeInteractionRoomEntity { NativeReconstructionSlot: { } restoredSlot })
			{
				if (!ReconstructingDebugObjects || restoredSlot is < 2 or > 15 ||
					InteractionSlots.Resolve(restoredSlot) is not null)
					throw new InvalidOperationException($"Native INTERACTION slot${restoredSlot:x2}: invalid debug presentation binding.");
				slot = restoredSlot;
			}
			else slot = InteractionSlots.FindFree();
			if (slot < 0) throw new InvalidOperationException($"{entity.GetType().Name}: native dynamic INTERACTION pool is full ($d2-$df).");
			InteractionSlots.Bind(entity, slot);
			if (!ReconstructingDebugObjects && entity.PresentationNode is NpcCharacter { ScriptButtonSensitive: true } actor)
				actor.RegisterScriptButton(replace: true);
		}
		if (entity.NativePool == NativeObjectPool.Part && PartSlots.IndexOf(entity) < 0)
		{
			int slot = PartSlots.FindFree();
			if (slot < 0)
			{
				entity.PresentationNode?.Free();
				throw new InvalidOperationException($"getFreePartSlot: {entity.GetType().Name} bypassed checked allocation with all $10 native PART slots occupied ($d0c0-$dfc0).");
			}
			PartSlots.Bind(entity, slot);
		}
		if (_activeObjectPaletteOverride is not null) ApplyObjectPaletteOverride(entity);
		// children created by enemy handlers also occupy the shared pool.
		// Placed entities and itemDrop_spawnEnemy already registered their slot.
		if (entity.NativePool == NativeObjectPool.Enemy &&
			EnemySlots.IndexOf(entity) < 0)
		{
			int slot = EnemySlots.FindFree();
			if (slot >= 0) EnemySlots.Bind(entity, slot);
			if (EnemySlots.IndexOf(entity) < 0)
			{
				FreeEntity(entity);
				throw new InvalidOperationException($"getFreeEnemySlot: {entity.GetType().Name} bypassed checked allocation with all $10 ENEMY slots occupied ($d080-$df80); native in-place replacements require objectReplaceWithID ownership.");
			}
		}
		RegisterNpcTalkLifecycle(entity);
		BindNativePresentation(entity);
		_activeEntities.Add(entity);
		if (entity is IRoomInitializedCompanion) InitializeCompanionRoomEntity(entity);
		// bank0.s:_getObjectPositionOnScreen_duringScreenTransition applies
		// the incoming projection on every draw, including newly created slots.
		// State-0 children can be shown while scrolling is still in setup or
		// suspended for graphics, before the next offset publication.
		if (_screenTransitionActive)
			entity.SetTransitionDrawOffset(_incomingTransitionDrawOffset);
		// the source collision pass scans objects created during the earlier
		// enemy/part passes too. Retain the weapon request for these targets.
		if (_postObjectMeleeHitFactory?.Invoke(entity) is { } melee)
			_postObjectMeleeHits[entity] = melee;
		if (entity.PresentationNode is not { } presentationNode) return entity;
		_worldRoot.AddChild(presentationNode);
		ApplyNativeDrawOrder(entity);
		if (entity is IFixedRoomEntity)
		{
			// entering the tree can enable an overridden _PhysicsProcess
			// callback. Fixed room entities are advanced only by this manager
			// and must never race that owner.
			presentationNode.SetPhysicsProcess(false);
		}
		return entity;
	}

	private void UnregisterNpcTalkLifecycle(IRoomEntity entity)
	{
		if (entity is INpcTalkLifecycle lifecycle &&
			_npcTalkLifecycles.TryGetValue(
				lifecycle.TalkNpc, out INpcTalkLifecycle? registered) &&
			ReferenceEquals(registered, lifecycle))
		{
			_npcTalkLifecycles.Remove(lifecycle.TalkNpc);
		}
	}

	private void RegisterNpcTalkLifecycle(IRoomEntity entity)
	{
		if (entity is INpcTalkLifecycle lifecycle &&
			!_npcTalkLifecycles.TryAdd(lifecycle.TalkNpc, lifecycle))
		{
			throw new InvalidOperationException(
				$"{entity.GetType().Name} registered duplicate talk " +
				$"lifecycle ownership for NPC ${lifecycle.TalkNpc.Record.Id:x2}:" +
				$"${lifecycle.TalkNpc.Record.SubId:x2}.");
		}
	}

	// A multipart native object's presentation can outlive its first slot.
	// Rebind the existing node, without freeing/reparenting it.
	internal void RebindTransferredPresentation(IRoomEntity entity)
	{
		if (!_activeEntities.Contains(entity) || entity.PresentationNode?.GetParent() != _worldRoot)
			throw new InvalidOperationException("Transferred presentation must have an active native owner.");
		BindNativePresentation(entity);
		ApplyNativeDrawOrder(entity);
	}

	internal void BindReservedItemPresentation(TransitionOffsetNode2D drawable, int physicalIndex)
	{
		drawable.SetWorldToScreen(position => WorldToScreen(position), () => _screenTransitionActive);
		drawable.BindTerrainShadow(_roomForActiveEntities, () => _enemyFrameCounter,
			() => physicalIndex, () => _screenTransitionActive, RuntimeState);
	}

	private void BindNativePresentation(IRoomEntity entity)
	{
		if (entity.NativeDrawNode is { } drawable)
		{
			drawable.SetWorldToScreen(position => WorldToScreen(position),
				() => _screenTransitionActive && !PersistsAcrossScroll(entity));
			drawable.BindTerrainShadow(_roomForActiveEntities, () => _enemyFrameCounter,
				() => UsesSpecialObjectSlot(entity) ? CompanionRuntimeState.CompanionObjectIndex : NativeDrawOrder(entity) ?? 0,
				() => _screenTransitionActive, RuntimeState);
		}
	}

	private int? NativeDrawOrder(IRoomEntity entity)
	{
		// bank0.s: queueDrawEverything. Use the actual allocator's slot so
		// deletion/replacement/reuse and retained scrolling objects agree.
		int itemSlot = _dynamicItems.SlotOf(entity);
		if (itemSlot >= 0) return itemSlot - 0xd0;
		if (entity is MagnetBall) return 0x0d;
		if (entity is PegasusDustRoomEntity) return 0x0f; // reserved ITEM $df
		int enemySlot = EnemySlots.IndexOf(entity);
		if (enemySlot >= 0) return 0x10 + enemySlot;
		int partSlot = PartSlots.IndexOf(entity);
		if (partSlot >= 0) return 0x20 + partSlot;
		int interactionSlot = InteractionSlots.IndexOf(entity);
		if (interactionSlot >= 0) return 0x30 + interactionSlot;
		return null;
	}

	private void ApplyNativeDrawOrder(IRoomEntity entity)
	{
		if (entity.PresentationNode is null) return;
		// drawAllSpritesUnconditionally queues ordinary objects, then Link, then
		// the companion. Paint D1 first so every earlier OAM entry wins a tie.
		if (UsesSpecialObjectSlot(entity))
		{
			if (entity.PresentationNode.GetIndex() != 0)
				_worldRoot.MoveChild(entity.PresentationNode, 0);
			return;
		}
		if (NativeDrawOrder(entity) is not int order) return;
		// Godot paints equal-Z siblings last-to-front; Game Boy OAM gives
		// earlier slots precedence. This changes presentation, never dispatch.
		IRoomEntity? preceding = _activeEntities.Concat(_outgoingEntities)
			.Where(other => other != entity && other.PresentationNode?.GetParent() == _worldRoot &&
				NativeDrawOrder(other) is int otherOrder && otherOrder < order)
			.OrderByDescending(other => NativeDrawOrder(other)).FirstOrDefault();
		if (preceding is not null)
		{
			int index = preceding.PresentationNode!.GetIndex();
			if (entity.PresentationNode.GetIndex() < index) index--;
			_worldRoot.MoveChild(entity.PresentationNode, index);
		}
		else
			_worldRoot.MoveChild(entity.PresentationNode, _worldRoot.GetChildCount() - 1);
	}

	private bool NeedsInteractionSlot(IRoomEntity entity) =>
		entity.NativePool == NativeObjectPool.Interaction && InteractionSlots.IndexOf(entity) < 0 &&
		(entity is INativeInteractionRoomEntity or NpcCharacterRoomEntityAdapter { ReservesInitializationSlot: true } ||
			entity.PresentationNode is not NpcCharacter { Active: false });

	private void BindNpcInput(IRoomEntity entity, NpcCharacter npc)
	{
		if (entity is NpcCharacterRoomEntityAdapter or NpcTalkRoomEntity)
			npc.NativeActivationChanged = active => SetNpcInteractionActive(entity, active);
		npc.RegisterButton = add =>
		{
			int slot = InteractionSlots.IndexOf(entity);
			if (slot < 0) return false;
			if (add) return RegisterAButtonInteractionSlot(slot);
			_aButtons.Remove(0xd0 + slot);
			return true;
		};
	}

	private void SetNpcInteractionActive(IRoomEntity entity, bool active)
	{
		if (!active && entity is (INativeInteractionRoomEntity { NativeInitializationPending: true } or
			NpcCharacterRoomEntityAdapter { ReservesInitializationSlot: true })) return;
		// event actors retain their managed node for script references after
		// interactionDelete. Their native allocation must still be reusable.
		if (!active)
		{
			// A lightweight binding follows the existing ordinary NPC slot
			// release, without opting into native handler admission.
			if (InteractionSlots.IndexOf(entity) >= 0 &&
				entity is INativeInteractionSlotBinding binding &&
				(entity is not INativeInteractionRoomEntity || binding.ReleaseBindingOnNpcDeactivation))
				binding.ReleaseNativeInteractionSlot();
			int released = InteractionSlots.Release(entity);
			if (released >= 0) _aButtons.Remove(0xd0 + released);
			return;
		}
		if ((InteractionSlots.IndexOf(entity) >= 0)) return;
		int slot = InteractionSlots.FindFree();
		if (slot < 0) throw new InvalidOperationException($"{entity.GetType().Name}: native INTERACTION pool full while reactivating actor.");
		if (entity is NpcRoomEntity conversation) conversation.RestartConversation();
		InteractionSlots.Bind(entity, slot);
		if (entity.PresentationNode is NpcCharacter { ScriptButtonSensitive: true } npc)
			npc.RegisterScriptButton(replace: true);
		if (entity.PresentationNode?.GetParent() == _worldRoot) ApplyNativeDrawOrder(entity);
	}

	private void ProcessSpawns(RoomEntityFrame? frame = null, bool interactionsOnly = false)
	{
		while (_pendingSpawns.Count > 0)
		{
			RoomEntitySpawn spawn = _pendingSpawns[0];
			_pendingSpawns.RemoveAt(0);
			if (spawn is AllocatedPartUpdateSpawn birth)
			{
				if (frame is null) throw new InvalidOperationException($"{birth.Entity.GetType().Name}: allocated PART birth requires an active object update.");
				// native state-zero graphics load belongs to the physical PART walk,
				// not the parent spawning it before that walk.
				if (interactionsOnly || birth.Entity is INativeObjectGraphicsInitialization) continue;
				if (birth.Entity is IFixedRoomEntity fixedPart)
					fixedPart.UpdateFrame(frame.Value, _pendingSpawns);
				_updatedEntitiesThisFrame.Add(birth.Entity);
				continue;
			}
			// Bari's two ordered counted allocations retain the parent's slot
			// until after both attempts; failure drops that child, without retry.
			if (spawn is BariChildSpawn && !EnemySlotAvailable) continue;
			if (spawn is KillEnemyPuffSpawn && !InteractionSlotAvailable) continue;
			if (spawn is TingleBalloonExplosionSpawn balloon && !InteractionSlotAvailable)
			{
				// tingleBalloon.s @beenHit continues with HL=$e040. Echo
				// writes reach the live sound arrays before balloon deletion.
				WriteSoundAllocationAlias(0xc040, 0x56);
				WriteSoundAllocationAlias(0xc043, 1);
				WriteSoundAllocationAlias(0xc04b, unchecked((byte)Mathf.FloorToInt(balloon.Position.Y)));
				WriteSoundAllocationAlias(0xc04d, unchecked((byte)Mathf.FloorToInt(balloon.Position.X)));
				WriteSoundAllocationAlias(0xc04f, unchecked((byte)balloon.ZOffset));
				continue;
			}
			if (spawn is MooshHoverExclamationSpawn && !InteractionSlotAvailable)
			{
				// mooshState8Substate1 decrements failed L=$40 to $3f,
				// subtracts $20, then writes counter1 through H:$46.
				WriteSoundAllocationAlias(0xc03f, unchecked((byte)(NativeSoundAllocationAliasSource(0xc03f) - 0x20)));
				WriteSoundAllocationAlias(0xc046, 0x3c);
				continue;
			}
			if (spawn is SeaFairySparkleSpawn fairySparkle && !InteractionSlotAvailable)
			{
				// objectCreateInteraction failure leaves HL=$e040. The queen
				// still writes the flash counter or ray angle through that alias.
				if (fairySparkle.Role == "flash") WriteSoundAllocationAlias(0xc046, (byte)fairySparkle.Value);
				if (fairySparkle.Role == "ray") WriteSoundAllocationAlias(0xc049, (byte)fairySparkle.Value);
				continue;
			}
			// river Zora consumes animParameter before ecom_spawnProjectile;
			// a full PART pool drops this request without retrying it.
			if (spawn is ZoraFireSpawn or SeaPowderSpawn && PartSlots.FindFree() < 0) continue;
			if (spawn is RespawnableBushSpawn && PartSlots.FindFree() < 0) continue;
			if (spawn is SpikedBallSpawn ball && PartSlots.FindFree() < 0)
			{
				// ecom_spawnProjectile checks failure for the head. The
				// three chain allocations do not: HL=$e0c0 aliases main
				// stack RAM, and the last CP$04 still returns Z to state0.
				if (ball.Part.SubId != 0)
				{
					var head = PartSlots.OccupiedSlots().FirstOrDefault(slot => ReferenceEquals(slot.Entity.PresentationNode, ball.Part.Head));
					_runtimeState.SetWramByte(0xc0c0, 0x2a);
					_runtimeState.SetWramByte(0xc0c1, (byte)ball.Part.SubId);
					_runtimeState.SetWramByte(0xc0d6, 0xc0);
					_runtimeState.SetWramByte(0xc0d7, (byte)(head.Entity is null ? 0xe0 : 0xd0 + head.Index));
				}
				ball.Part.Free();
				continue;
			}
			if (spawn is TingleKoolooSparkleSpawn tingleSparkle && !InteractionSlotAvailable)
			{
				// objectCreateSparkle returns HL=$e040 on failure. Tingle
				// still writes Interaction.angle ($49), aliasing WRAM $c049.
				WriteSoundAllocationAlias(0xc049, (byte)tingleSparkle.SourceAngle);
				continue;
			}
			if (spawn is RickyTornadoSpawn && !DynamicItemSlotAvailable) continue;
			if (spawn is RickyPunchAttackSpawn or MooshStompAttackSpawn or DimitriMouthSpawn &&
				_activeEntities.Any(entity => entity is ICompanionWeaponRoomEntity { Finished: false })) continue;
			// swordBeam.s @collision always deletes ITEM$27 after attempting
			// INTERAC_CLINK$81, including when objectCreateInteraction fails.
			if (spawn is SwordBeamClinkSpawn && !InteractionSlotAvailable) continue;
			if (spawn is MinecartShutterOpenSpawn && !InteractionSlotAvailable) continue;
			if (spawn is EnemyDeathPuffSpawn puff && PartSlots.FindFree() < 0)
			{
				if (puff.DecrementsRoomCount) _unreleasedEnemyCounts++;
				continue; // no retry, kill sound, or item drop on allocation failure.
			}
			IRoomEntity? entity = TryCreateQueuedEntity(spawn);
			if (entity is null) continue;
			// let graphics-owning PART births reach their physical dispatch slot.
			if (spawn.UpdateThisFrame && (!interactionsOnly || entity.NativePool == NativeObjectPool.Interaction) &&
				entity is not ItemDropRoomEntity && EntityPhase(entity) != 0 &&
				!(entity.NativePool == NativeObjectPool.Part && entity is INativeObjectGraphicsInitialization) &&
				frame.HasValue && entity is IFixedRoomEntity fixedEntity)
			{
				SynchronizeEnemyFrameCounter(entity, frame.Value.Counter);
				fixedEntity.UpdateFrame(frame.Value, _pendingSpawns);
				_updatedEntitiesThisFrame.Add(entity);
			}
		}
	}

	private IRoomEntity? TryCreateQueuedEntity(RoomEntitySpawn spawn)
	{
		// during transition preparation the live child is already enrolled;
		// the preload walk owns its presentation rather than a fixed dispatch.
		if (spawn is AllocatedPartUpdateSpawn birth) return birth.Entity;
		if (spawn is PuzzlePuffSpawn puff) return TryCreatePuzzlePuffSpawn(puff);
		if (spawn is PickaxeDirtChipSpawn or TokayEntranceEyeSpawn or VolcanoHandlerSpawn or ShootingGalleryTargetDebrisSpawn or
			FallingDownHoleSpawn or EnemySplashSpawn or ExclamationMarkSpawn or EnemyClinkSpawn)
			return TryCreateInteractionEntity(spawn);
		// ecom_spawnEnemyWithSubid01 and object opcode7 retain the parent
		// allocation during the attempt. A failed checked request creates no
		// node and never becomes a logical interaction-phase enemy.
		if (spawn is GelSpawn or MoldormChildSpawn or FlyingTileSpawn or ArmosSpawnerSpawn or ArmosSpawn or
			BariChildSpawn or GiantGhiniChildSpawn or ShadowHagBugSpawn or FireballShooterChildSpawn or
			GhiniSpawn or EnemySlotSpawn)
			return TryCreateEnemyEntity(spawn);
		if (spawn is HeadThwompBombDropSpawn bomb)
		{
			if (!PartSlots.CanAllocate(2)) return null;
			var drop = TryCreatePartEntity(new ItemDropSpawn(ItemDropDatabase.Bombs, bomb.Position.Floor()))!;
			TryCreatePartEntity(new HeadThwompBombDropperSpawn(PartSlots.RequireIndex(drop), bomb.Position.Floor()));
			return null;
		}
		// ecom_spawnProjectile / createFlamePart: getFreePartSlot failure
		// creates nothing. Check at commit too: post-object collisions can
		// queue several burn requests while only one physical slot is free.
		var entity = spawn is DungeonSwitchSpawn or OctorokRockSpawn or MoblinBoomerangSpawn or PartSlotSpawn or BurningEnemySpawn or
			EnemyArrowSpawn or StalfosBoneSpawn or CuccoAttackerSpawn or KeeseFireSpawn or MoonlitGrottoOrbSpawn or
			SubterrorDirtSpawn or LightableTorchSpawn or ShootingGalleryBallSpawn or ItemDropSpawn or MapleDroppedItemSpawn or
			HeadThwompProjectileSpawn or HeadThwompBoulderSpawn or BossShadowSpawn or BossDeathExplosionSpawn or PumpkinHeadProjectileSpawn
			? TryCreatePartEntity(spawn)
			: AddEntity(_factory.Create(spawn, _roomForActiveEntities));
		if (entity is null) return null;
		if (spawn is OctorokRockSpawn) OnSoundRequested(SoundId.SndThrow);
		if (spawn is MoblinBoomerangSpawn boomerang) boomerang.Owner.BeginWaitingForBoomerang();
		return entity;
	}

	private IEnumerable<IRoomEntity> EntitiesForUpdatePhase(int phase, bool scrolling = false)
	{
		// Controllers without physical pages have no native cursor. Preserve
		// composite enemy setup ahead of incoming pages and the ordinary
		// interaction snapshot taken before updateInteractions.
		if (scrolling && phase == 0)
			foreach (var entity in ScrollAuxiliaries(phase)) yield return entity;
		var logicalOwners = !scrolling && phase == 2
			? _activeEntities.Where(entity => EntityPhase(entity) == phase &&
				InteractionSlots.IndexOf(entity) < 0 && !UsesSpecialObjectSlot(entity)).ToArray()
			: null;

		// Both modes walk the same live pages, including outgoing occupants.
		// A later slot can run immediately. A reused lower slot waits a frame.
		// The ordinary enemy pass also visits finished owners to release slots.
		bool includeFinished = phase == 0 && !scrolling;
		for (int slot = 0; slot < ObjectSlotPool.Capacity; slot++)
		{
			var entity = NativeSlotAt(phase, slot);
			if (entity is not null && (includeFinished || entity is not IRoomEntityLifetime { Finished: true }))
				yield return entity;
		}

		if (scrolling)
		{
			if (phase != 0)
				foreach (var entity in ScrollAuxiliaries(phase)) yield return entity;
		}
		else if (phase == 0)
		{
			foreach (var entity in _activeEntities.Where(entity => EntityPhase(entity) == 0 &&
				EnemySlots.IndexOf(entity) < 0).ToArray())
				yield return entity;
		}
		else if (logicalOwners is not null)
			foreach (var entity in logicalOwners) yield return entity;
	}

	private IEnumerable<IRoomEntity> ScrollAuxiliaries(int phase)
	{
		// These lists can change during dispatch. A deletion which shifts a
		// child behind the current index defers it to the next update.
		for (int index = 0; index < _outgoingEntities.Count + _activeEntities.Count; index++)
		{
			var entity = index < _outgoingEntities.Count
				? _outgoingEntities[index] : _activeEntities[index - _outgoingEntities.Count];
			if (entity is IRoomEntityLifetime { Finished: true } || UsesSpecialObjectSlot(entity)) continue;
			if (EnemySlots.IndexOf(entity) < 0 && PartSlots.IndexOf(entity) < 0 &&
				InteractionSlots.IndexOf(entity) < 0 && EntityPhase(entity) == phase)
				yield return entity;
		}
	}

	private IRoomEntity? NativeSlotAt(int phase, int slot) => phase switch
	{
		0 => EnemySlots.At(slot),
		1 => PartSlots.At(slot),
		2 => InteractionSlots.At(slot),
		_ => throw new ArgumentOutOfRangeException(nameof(phase))
	};

	private int EntityPhase(IRoomEntity entity) =>
		RoomEntitySnapshot.NativePhase(entity, EnemySlots, PartSlots, InteractionSlots);

	internal IReadOnlyList<BlueEnergyBeadRoomEntity> CreateEnergySwirl(Vector2 center, byte duration = 0xff,bool outgoing=false)
	{
		var beads = new List<BlueEnergyBeadRoomEntity>();
		for (int index = BlueEnergyBeadDatabase.For(AssetRoot).Count - 1; index >= 0 && PartSlots.FindFree() >= 0; index--)
			beads.Add((BlueEnergyBeadRoomEntity)AddEntity(_factory.Create(new BlueEnergyBeadSpawn(index, center, duration,outgoing), _roomForActiveEntities)));
		OnSoundRequested(SoundId.SndEnergyThing);
		return beads;
	}

	internal void CreateEssenceChildren(DungeonEssence essence)
	{
		// the pedestal takes the first free dynamic slot. The live walk
		// determines whether it initializes this pass or next; it survives
		// ROOMFLAG_ITEM. Reserved $d1 has
		// already run, so the new glow first dispatches next update.
		if (InteractionSlots.FindFree() >= 0)
		{
			var pedestal = essence.CreatePedestal();
			AddEntity(pedestal);
		}
		if (essence.Collected)
		{
			// keep only the logical collection record; source state0 deletes
			// the dynamic parent after allocating the persistent pedestal.
			InteractionSlots.Release(essence);
			return;
		}
		// essence.s clears reserved $d1 even if its previous object belongs
		// to the outgoing room; it is one global slot, not one per room.
		var glow = essence.CreateGlow(ClearInteractionPage(1), InteractionSlots.RequireIndex(essence));
		InteractionSlots.Bind(glow, 1);
		AddEntity(glow);
	}

	internal NativeInteractionState ClearInteractionPage(int slot)
	{
		if (InteractionSlots.At(slot) is { } previous)
		{
			_activeEntities.Remove(previous);
			_outgoingEntities.Remove(previous);
			FreeEntity(previous);
		}
		InteractionSlots.WriteCounter2(slot, 0);
		var state = new NativeInteractionState(RuntimeState, slot);
		state.Clear();
		return state;
	}

	private bool TryReplacePart(IRoomEntity original)
	{
		if (original is not IRoomPartReplacementSource source ||
			!source.TryTakePartReplacement(out var spawn)) return false;
		// objectReplaceWithID retains only the original enabled low bits.
		byte? retainedEnabled = PartSlots.ReadPublishedEnabled(original);
		int slot = PartSlots.Release(original);
		if (slot < 0)
			throw new InvalidOperationException($"{original.GetType().Name}: objectReplaceWithID has no native PART slot.");
		ApplyEnemyOutcomes(original);
		int index = _activeEntities.IndexOf(original);
		var replacement = _factory.Create(spawn, _roomForActiveEntities);
		_activeEntities.RemoveAt(index);
		FreeEntity(original);
		PartSlots.Bind(replacement, slot);
		if (retainedEnabled is byte enabled) PartSlots.PublishNativeEnabled(replacement, (byte)(enabled & 3));
		AddEntity(replacement);
		_activeEntities.Remove(replacement);
		_activeEntities.Insert(index, replacement);
		return true;
	}

	internal void KillMoldormRelatedParts(MoldormCharacter head)
	{
		// clean US moldorm.s leaves L in $c0..$ff after its conveyor lookup.
		// ecom_killObjectH therefore writes PART health/collision at each tail's
		// object-page index. It does not kill the corresponding ENEMY tail.
		foreach (int slot in new[] { head.Tail1Slot, head.Tail2Slot })
		{
			if (slot < 0) continue;
			var part = PartSlots.Resolve(slot);
			if (part is null or IRoomEntityLifetime { Finished: true }) continue;
			if (part is INativePartHealthRoomEntity health)
			{
				health.ClearHealthAndCollision();
				continue;
			}
			throw new NotSupportedException($"Clean-US ENEMY_MOLDORM $4f death writes health/collision to PART slot ${slot:x2} " +
				$"({part.GetType().Name}); this part's raw health write is not represented. " +
				"object_code/common/enemies/moldorm.s:@dead -> ecom_killObjectH.");
		}
	}

	internal LeverChildAllocation TryCreateLeverConnection(LeverRoomEntity parent, Func<LeverConnectionRoomEntity> create)
	{
		int slot = InteractionSlots.FindFree();
		if (slot < 0) return LeverChildAllocation.Full;
		int parentSlot = InteractionSlot(parent);
		var child = create();
		AddEntity(child);
		if (slot >= parentSlot) return LeverChildAllocation.LaterSlot;
		// keep logical ownership while matching lever.s's native role swap.
		InteractionSlots.Swap(parent,child);
		return LeverChildAllocation.EarlierSlot;
	}

	internal bool InteractionSlotAvailable => InteractionSlots.FindFree() >= 0;
	internal bool TryCreateMovingPlatform(Vector2 position, int subId)
	{
		if (!InteractionSlotAvailable) return false;
		AddEntity(_factory.Create(new MovingPlatformSpawn(position, subId), _roomForActiveEntities));
		return true;
	}
	internal bool TryCreateMinecartDoorOpener(int position,int tile)
	{
		if (!InteractionSlotAvailable) return false;
		AddEntity(_factory.Create(new MinecartShutterOpenSpawn(position,tile),_roomForActiveEntities));
		return true;
	}
	internal bool PartSlotAvailable => PartSlots.FindFree() >= 0;
	private PlacedPartDatabase? _placedFire;
	internal PlacedPartDatabase FireParts => _placedFire ??= new(AssetRoot);
	internal bool TryCreateFallingFire(Vector2 position)
	{
		if (!PartSlotAvailable) return false;
		AddEntity(new FallingFireRoomEntity(this, FireParts, 2, position));
		return true;
	}

	internal int AdvanceFallingFireCycle(int slot)
	{
		if (slot is < 0 or >= 16) throw new ArgumentOutOfRangeException(nameof(slot));
		if (EnemySlots.Resolve(slot) is INativeEnemyCounter2RoomEntity counter)
		{
			counter.Counter2 = (counter.Counter2 + 1) & 3;
			return counter.Counter2;
		}
		if (EnemySlots.IsReserved(slot))
			throw new NotSupportedException($"fallingFire.s: PART$23 slot${slot:x2} writes ENEMY.counter2 ($87); " +
				$"occupied {EnemySlots.Resolve(slot)?.GetType().Name ?? "unowned enemy"} alias is not represented " +
				$"in room${_roomForActiveEntities.Group:x1}:${_roomForActiveEntities.Id:x2}, scrolling={_screenTransitionActive}.");
		int address = 0xd087 + slot * 0x100;
		int cycle = (_runtimeState.ReadWramByte(address) + 1) & 3;
		_runtimeState.SetWramByte(address, (byte)cycle);
		return cycle;
	}
	internal int ReadNativeEnemyHealth(int slot) => EnemySlots.Resolve(slot) switch
	{
		null => 0, // enemyDelete clears the related object's whole native page.
		{ Node: EnemyCharacter enemy } => enemy.Health,
		var entity => throw new NotSupportedException($"vireProjectile.s relatedObj1 ENEMY$d{slot:x1}: {entity.GetType().Name} has no native health owner.")
	};
	internal bool TryCreateVireProjectile(VireProjectileSpawn spawn)
	{
		if (!PartSlotAvailable) return false;
		AddEntity(_factory.Create(spawn, _roomForActiveEntities));
		return true;
	}
	internal bool TryCreateBridgeSpawner(BridgeSpawnerSpawn spawn)
	{
		if (!PartSlotAvailable) return false;
		AddEntity(_factory.Create(spawn,_roomForActiveEntities));
		return true;
	}
	internal bool EnemySlotAvailable => EnemySlots.ReservedCount<16;
	internal int FindNativeInteractionWithId(int id)
	{
		// objectFindSameTypeObjectWithID includes reserved slots and does
		// not check enabled; deletion clears the entire interaction struct.
		for (int slot = 0; slot < 16; slot++)
			if (NativeObjectSlotBytes.ForPool(_runtimeState, NativeObjectPool.Interaction, slot).Read(1) == id) return slot;
		return -1;
	}
	internal T? TryAllocateInteraction<T>(Func<T> create) where T : class, INativeInteractionRoomEntity =>
		InteractionSlotAvailable ? (T)AddEntity(create()) : null;

	internal int InteractionSlot(Node2D actor) =>
		InteractionSlots.OccupiedSlots().Single(slot => ReferenceEquals(slot.Entity.PresentationNode, actor)).Index;

	// enabled=$03 retains the ordinary byte projection and survives scrolling.
	private static bool PersistsAcrossScroll(IRoomEntity entity) =>
		entity is PegasusDustRoomEntity or
			IScrollPersistentRoomEntity { PersistsAcrossScroll: true } or
			IPlayerScreenTransitionRoomEntity { ControlsPlayerScreenTransition: true };

	// cutscene01 ends with initializeRoom. Only cutscene00's next
	// updateAllObjects may run incoming state zero, even in an empty enemy pool.
	internal void DispatchScrollingObjects(Player player)
	{
		// logical-pass fixtures do not drive VBlank presentation.
		foreach (byte _ in RunScrollingObjectPass(player)) { }
	}

	private IEnumerable<byte> RunMagnetBallUpdates(Player player, bool frozen)
	{
		if (_runtimeState.Game != OracleGame.Seasons) yield break;
		// There is only one reserved native ITEM $dd slot.
		if (_activeEntities.OfType<MagnetBall>().FirstOrDefault() is { } ball)
		{
			// ITEM $dd owns the same resident header after its source interaction retires.
			if (ball.PendingGraphicsHeader is byte header && ObjectGraphics.RequireForRoomObject(ball,header))
				yield return header;
			ball.UpdateItem(player, frozen);
		}
	}

	private IEnumerable<byte> RunScrollingObjectPass(Player player)
	{
		// updateItems precedes the interactions which can allocate the reserved ball.
		foreach (byte header in RunMagnetBallUpdates(player, frozen: true)) yield return header;
		var frame = new RoomEntityFrame(player, _enemyFrameCounter, false, null);
		for (int phase = 0; phase < 3; phase++)
		{
			if (phase == 2)
			{
				ReservedKeyDoor?.UpdateDuringScreenTransition();
				ReservedPushBlock?.UpdateDuringScreenTransition(player);
			}
			foreach (var entity in EntitiesForUpdatePhase(phase, scrolling: true))
			{
				if (phase == 0 && entity.PresentationNode is EnemyCharacter statusEnemy)
					statusEnemy.SetStatusPaletteSuppressed(true);
				// A pending state-zero interaction can receive its first native
				// visit while outgoing too. Its graphics request must precede
				// that dispatch, not depend on the incoming preloader.
				bool firstIncoming = !IsOutgoingEntity(entity) && _scrollInitialized.Add(entity);
				// updateParts' restricted pass still admits state-zero and
				// always-update PART slots, including retained outgoing ones.
				bool restrictedPart = entity.NativePool == NativeObjectPool.Part &&
					entity is IUpdatesDuringRoomEntityFreeze { UpdatesDuringRoomEntityFreeze: true };
				// updateInteractions' scroll pass admits enabled bit 7
				// regardless of whether a physical actor is incoming or
				// outgoing. The original slot is the source of eligibility.
				int interactionSlot = entity is INativeInteractionRoomEntity ? InteractionSlots.IndexOf(entity) : -1;
				bool nativeAlways = interactionSlot >= 0 &&
					(_runtimeState.ReadWramByte(((0xd0 + interactionSlot) << 8) | 0x40) & 0x80) != 0;
				bool admitted = firstIncoming || restrictedPart || nativeAlways || entity is IAlwaysUpdateDuringScreenTransitionRoomEntity or
					INativeInteractionRoomEntity { NativeInitializationPending: true };
				if (admitted && entity is INativeObjectGraphicsInitialization graphics &&
					(!graphics.GraphicsOnlyOnRoomArrival || firstIncoming) && graphics.PendingGraphicsHeader is { } header &&
					ObjectGraphics.RequireForRoomObject(entity, header))
					yield return header;
				if (firstIncoming && PrepareIncomingEntityForScreenTransition(entity, player))
				{
					if (phase == 2 && entity is INativeInteractionRoomEntity { EndsInteractionPass: true }) break;
					continue;
				}
				if (entity is IAlwaysUpdateDuringScreenTransitionRoomEntity always)
					always.UpdateDuringScreenTransition(frame);
				else if ((restrictedPart || nativeAlways || entity is INativeInteractionRoomEntity { NativeInitializationPending: true }) &&
					entity is IFixedRoomEntity pending)
					pending.UpdateFrame(frame, _pendingSpawns);
				if (phase == 2) RetireFinishedInteraction(entity);
				ProcessSpawns();
				if (phase == 2 && entity is INativeInteractionRoomEntity { EndsInteractionPass: true }) break;
			}
		}
	}

	// Returns true when the initial visit was consumed by a dedicated handler.
	private bool PrepareIncomingEntityForScreenTransition(IRoomEntity entity, Player? player)
	{
		// these special objects explicitly retain both state-$00 updates;
		// UpdateAlwaysEntitiesDuringScreenTransition finishes their admission.
		if (entity is IRoomInitializedCompanion { RoomInitialization.Pending: true }) return true;
		if (entity is IScreenTransitionPreloadRoomEntity preloader)
		{
			ScreenTransitionPresentation presentation =
				preloader.PrepareForScreenTransition(player, _pendingSpawns);
			if (entity.NativePool == NativeObjectPool.Interaction && entity is IRoomEntityLifetime { Finished: true })
			{
				ValidateScreenTransitionPresentation(entity, presentation);
				RetireFinishedInteraction(entity);
				ProcessScreenTransitionPreloadSpawns();
				return true;
			}
			ProcessScreenTransitionPreloadSpawns();
			if (entity is IRoomEntityLifetime { Finished: true }) EnemySlots.Release(entity);
			ValidateScreenTransitionPresentation(entity, presentation);
			if (entity is IRoomEntityLifetime { Finished: true } lifetime)
			{
				ApplyEnemyOutcomes(entity);
				lifetime.OnFinished(_pendingSpawns);
				_activeEntities.Remove(entity);
				FreeEntity(entity);
				ProcessScreenTransitionPreloadSpawns();
			}
			return true;
		}

		if (entity is not IAlwaysUpdateDuringScreenTransitionRoomEntity && entity.PresentationNode?.Visible != true)
		{
			throw new InvalidOperationException(
				$"Incoming room entity {entity.GetType().Name} " +
				$"('{entity.PresentationNode?.Name}') is hidden after creation and " +
				$"does not implement " +
				$"{nameof(IScreenTransitionPreloadRoomEntity)}. Source " +
				$"state 0 must resolve its transition presentation " +
				$"explicitly so it cannot pop in after scrolling.");
		}
		return false;
	}

	private static void ValidateScreenTransitionPresentation(
		IRoomEntity entity,
		ScreenTransitionPresentation presentation)
	{
		bool expectedVisible = presentation switch
		{
			ScreenTransitionPresentation.Visible => true,
			ScreenTransitionPresentation.Hidden => false,
			_ => throw new ArgumentOutOfRangeException(
				nameof(presentation), presentation,
				"Unknown screen-transition presentation result.")
		};
		if ((entity.PresentationNode?.Visible ?? false) == expectedVisible)
			return;

		throw new InvalidOperationException(
			$"Incoming room entity {entity.GetType().Name} " +
			$"('{entity.PresentationNode?.Name}') reported transition presentation " +
			$"{presentation} but its root visibility is " +
			$"{entity.PresentationNode?.Visible ?? false}.");
	}

	private void ProcessScreenTransitionPreloadSpawns()
	{
		while (_pendingSpawns.Count > 0)
		{
			RoomEntitySpawn spawn = _pendingSpawns[0];
			_pendingSpawns.RemoveAt(0);
			IRoomEntity? entity = TryCreateQueuedEntity(spawn);
			if (entity is null) continue;
			if (spawn.UpdateThisFrame &&
				entity is not IScreenTransitionPreloadRoomEntity)
			{
				throw new InvalidOperationException(
					$"Screen-transition preload spawn {spawn.GetType().Name} " +
					$"created {entity.GetType().Name} with UpdateThisFrame but " +
					$"without {nameof(IScreenTransitionPreloadRoomEntity)}.");
			}
		}
	}

	private static void SynchronizeEnemyFrameCounter(
		IRoomEntity entity,
		int frameCounter)
	{
		if (entity.PresentationNode is EnemyCharacter enemy)
			enemy.SetGlobalFrameCounter(frameCounter);
	}

	private static bool UpdatesDuringDialogue(IRoomEntity entity) =>
		entity is INativeInteractionRoomEntity { NativeInitializationPending: true } ||
		(entity.PresentationNode is EnemyCharacter enemy ? enemy.InitializationPending :
		entity is IUpdatesDuringDialogueRoomEntity
		{
			UpdatesDuringDialogue: true
		});

	internal bool RoomEntityFreezeActive() => (NativeObjectMask&0x8e) != 0 || LegacyRoomEntityFreezeActive();

	private bool LegacyRoomEntityFreezeActive()
	{
		if (FloorToggle?.Frozen == true) return true;
		if (NonInteractionObjectsDisabledSource()) return true;
		foreach (IRoomEntity entity in _activeEntities)
		{
			if (entity is IRoomEntityUpdateFreeze
				{
					FreezesRoomEntities: true
				})
			{
				return true;
			}
		}
		return false;
	}

	internal void ReleaseSmogSentinelCount()
	{
		var sentinels = _activeEntities.OfType<SmogRoomEntity>().Where(entity => entity.IsRoomSentinel).ToArray();
		if (sentinels.Length != 1)
			throw new InvalidOperationException($"INTERAC$33 final decrement found {sentinels.Length} live ENEMY$7c:$05 sentinels; expected one.");
		sentinels[0].ReleaseSentinelCount();
	}

	internal bool TryCreatePuzzlePuff(Vector2 position) => TryCreatePuzzlePuff(position,0);

	internal bool TryCreatePuzzlePuff(Vector2 position, int zHigh)
		=> TryCreatePuzzlePuffSpawn(new PuzzlePuffSpawn(position, SoundId.SndPoof,ZHigh:zHigh)) is not null;

	private IRoomEntity? TryCreatePuzzlePuffSpawn(PuzzlePuffSpawn spawn)
	{
		// objectCreatePuff returns without constructing an interaction when
		// getFreeInteractionSlot fails. scriptCmd_createPuff still advances.
		if (!InteractionSlotAvailable) return null;
		return AddEntity(_factory.Create(spawn, _roomForActiveEntities));
	}

	internal bool TryCreateWallArrow(EnemyArrowSpawn spawn) => TryCreatePart(spawn);

	internal bool TryCreatePart(RoomEntitySpawn spawn) => TryCreatePartEntity(spawn) is not null;
	internal bool TryCreateSpecialObjectPart(IRoomEntity parent, RoomEntitySpawn spawn) =>
		_specialObjectsUpdatedBeforePlayer.Contains(parent) ? TryCreatePart(spawn) : TryCreateQueuedPart(spawn);

	internal bool TryCreateQueuedPart(RoomEntitySpawn spawn)
	{
		var entity = TryCreatePartEntity(spawn);
		if (entity is null) return false;
		// return the real allocation result to the caller, then retain the
		// queued route's birth boundary after the parent has finished. This
		// also keeps Maple's selection RNG before all admitted-child RNG.
		if (spawn.UpdateThisFrame && entity is not ItemDropRoomEntity)
			_pendingSpawns.Add(new AllocatedPartUpdateSpawn(entity));
		return true;
	}

	private IRoomEntity? TryCreatePartEntity(RoomEntitySpawn spawn)
	{
		if (!PartSlotAvailable) return null;
		return AddEntity(_factory.Create(spawn, _roomForActiveEntities));
	}

	internal void TryCreateMinibossPortal()
	{
		if (InteractionSlotAvailable)
			AddEntity(_factory.Create(new MinibossPortalSpawn(),_roomForActiveEntities));
	}

	internal int TryCreateVirePuff(Vector2 position,int zHigh,int subid)
	{
		if (!InteractionSlotAvailable) return -1;
		var entity = AddEntity(_factory.Create(new PuzzlePuffSpawn(position.Floor(),(subid & 0x80)==0?SoundId.SndPoof:SoundId.MusNone,
			ZHigh:zHigh,Flickers:(subid & 1) != 0,AlwaysUpdates:(subid & 2)==0),_roomForActiveEntities));
		return InteractionSlots.RequireIndex(entity);
	}

	internal bool CanAllocateVireBats(int count)
	{
		if (CanAllocateEnemies(count)) return true;
		if (!EnemySlots.IsReserved(15))
			throw new NotSupportedException("vire_stateF: checkBEnemySlotsAvailable scans beyond ENEMY$df to $e080 when too few slots are free and the final slot is empty.");
		return false;
	}

	internal int TryCreateTransformationPuff(Vector2 position)
	{
		if (!InteractionSlotAvailable) return -1;
		IRoomEntity puff = AddEntity(_factory.Create(new PuzzlePuffSpawn(
			position, SoundId.SndPoof, AlwaysUpdates: false), _roomForActiveEntities));
		return InteractionSlots.RequireIndex(puff);
	}

	internal void TryCreateBabyTransformationPoof(Vector2 position, int z)
	{
		if (InteractionSlotAvailable) AddEntity(_factory.Create(new GreenPoofSpawn(position, z), _roomForActiveEntities));
	}

	internal int InteractionAnimationParameter(int slot)
	{
		IRoomEntity? owner = InteractionSlots.Resolve(slot);
		if (owner is null or IRoomEntityLifetime { Finished: true }) return 0;
		return owner.PresentationNode switch
		{
			StationaryDebrisEffect puff => puff.Initialized ? puff.CurrentParameter : 0,
			ShovelDebrisEffect shovel => shovel.Initialized ? shovel.CurrentParameter : 0,
			GreenPoofRoomEntity poof => poof.Parameter,
			ClinkEffect clink => clink.AnimationParameter,
			KillEnemyPuffEffect puff => puff.AnimationParameter,
			FallingDownHoleEffect fall => fall.CurrentParameter,
			InteractionSparkleEffect sparkle => sparkle.AnimationParameter,
			InteractionExplosionEffect explosion => explosion.AnimationParameter,
			DungeonKeyUseEffect key => key.AnimationParameter,
			KnockbackDustRoomEntity dust => dust.AnimationParameter,
			NpcCharacter npc => npc.CurrentAnimationParameter,
			_ => throw new NotSupportedException($"spark_stateA relatedObj2 INTERACTION$d{slot:x1} was reused by " +
				$"{owner.GetType().Name}; its native animParameter is not represented.")
		};
	}

	internal bool TryCreateCandleFlame(CandleRoomEntity parent, EnemyProjectileVisualRecord visual)
	{
		if (!PartSlotAvailable) return false;
		AddEntity(new CandleFlameRoomEntity(new CandleFlame(visual,
			() => parent.ResolveSlot(parent.Slot)?.PresentationNode as CandleCharacter)));
		return true;
	}
	internal int TryCreateCandleExplosion(Vector2 position)
		=> TryCreateInteractionExplosion(position,var03:0);
	internal void ConsumeCandleExplosionSignal(int slot, int radius)
	{
		var entity = InteractionSlots.Resolve(slot);
		if (entity?.PresentationNode is not InteractionExplosionEffect explosion)
			throw new NotSupportedException($"candle_stateE relatedObj1 INTERACTION$d{slot:x1} was reused by " +
				$"{entity?.GetType().Name ?? "deleted interaction"}; clearing its native animParameter is not represented.");
		explosion.ConsumeParameter();
		// native H remains the related INTERACTION page. Enemy radii at
		// offsets $a6/$a7 alias the ENEMY on that same page; this is a ROM
		// quirk, including when a different live enemy occupies that slot.
		IRoomEntity? aliased = EnemySlots.Resolve(slot);
		if (aliased?.PresentationNode is EnemyCharacter enemy) enemy.SetNativeCollisionRadii(radius, radius);
		else if (aliased is not null)
			throw new NotSupportedException($"candle_stateE radius write aliases live ENEMY$d{slot:x1}: {aliased.GetType().Name} has no native collision-radius owner.");
		// if the ENEMY page is free, these bytes have no reader before
		// enemyLoadGraphicsAndProperties replaces both radii on state0.
	}

	internal void TryCreateSparkFairy(Vector2 position, int angle)
	{
		// ecom_spawnProjectile checks PART capacity. spark_stateA deletes the
		// enemy regardless of success and never runs enemyDie/kill counters.
		if (PartSlots.FindFree() >= 0)
			AddEntity(_factory.Create(new ItemDropSpawn(ItemDropDatabase.Fairy, position, angle,
				AllocatedByGetFreePartSlot: true), _roomForActiveEntities));
	}

	internal bool TryCreateKnockbackDust(Vector2 position, int z)
	{
		if (!InteractionSlotAvailable) return false;
		AddEntity(new KnockbackDustRoomEntity(AssetRoot, position, z));
		return true;
	}

	internal void BreakCrackedFloor(RoomSession rooms, byte position, byte tile)
	{
		if (rooms.AssetRoot != AssetRoot || !ReferenceEquals(rooms.RuntimeState,_runtimeState))
			throw new ArgumentException("bank0.s:breakCrackedFloor requires the active pack and shared runtime owner.");
		TryWriteQueuedRoomTile(rooms, position,tile);
		// native callers continue after a full tile queue or interaction pool.
		OnSoundRequested(SoundId.SndRumble);
		if (InteractionSlotAvailable)
			AddEntity(_factory.Create(new FallingDownHoleSpawn(new((position & 15) * 16 + 8,(position >> 4) * 16 + 8),Silent:true),
				_roomForActiveEntities));
	}

	internal void TryCreateItemCollisionClink(Vector2 position, int zHigh) =>
		TryCreateInteractionEntity(new EnemyClinkSpawn(position, InitializeOnUpdate: true, zHigh));

	internal bool TryCreateOwlSparkle(OwlStatueSparkleSpawn spawn)
	{
		if (InteractionSlots.FindFree() < 0) return false;
		AddEntity(_factory.Create(spawn, _roomForActiveEntities));
		return true;
	}

	internal bool TryCreateStatueEyeball(Vector2 position)
	{
		if (InteractionSlots.FindFree() < 0) return false;
		AddEntity(_factory.Create(new StatueEyeballSpawn(position), _roomForActiveEntities));
		return true;
	}

	internal bool TryCreateEyePuzzleEye(Vector2 position)
	{
		if (InteractionSlots.FindFree() < 0) return false;
		AddEntity(_factory.Create(new StatueEyeballSpawn(position, Puzzle: true), _roomForActiveEntities));
		return true;
	}

	internal bool TryCreateRockDebris(Vector2 position)
	{
		if (InteractionSlots.FindFree() < 0) return false;
		var entity = _factory.Create(new RockDebrisSpawn(position),_roomForActiveEntities);
		AddEntity(entity);
		return true;
	}

	internal bool TryCreateSeedReflectorChild(RotatableSeedThingRoomEntity parent,Vector2 offset,int z)
	{
		if (PartSlots.FindFree() < 0) return false;
		AddEntity(new SeedReflectorChildRoomEntity(parent,offset,z));
		return true;
	}

	internal bool TryCreateLightableTorchScanner(LightableTorchState state)
	{
		// scriptHelp.makeTorchesLightable allocates INTERAC $c7:$08; the
		// scanner owns the subsequent PART births in native object order.
		if (!InteractionSlotAvailable) return false;
		var room = ActiveRoom;
		AddEntity(new LightableTorchScannerRoomEntity(
			new(room.Group, room.Id, 0, InteractionId.CreateObjectAtEachTileIndex, 0x08, 0x06, 0x10,
				TriggerPredicate.None, true), room, state, LightableTorchDatabase.For(AssetRoot), TryCreateLightableTorch));
		return true;
	}

	internal bool TryCreateLightableTorch(LightableTorchState state,int packedPosition)
	{
		if (PartSlots.FindFree() < 0) return false;
		AddEntity(_factory.Create(new LightableTorchSpawn(state,packedPosition),_roomForActiveEntities));
		return true;
	}

	// rideable INTERACTIONs retain their category under enemy/item-only masks;
	// rideable SPECIALOBJECTs and ITEMs still freeze with their own passes.
	private bool UpdatesDuringRoomEntityFreeze(IRoomEntity entity,bool? interactionsDisabled = null) =>
		entity is INativeInteractionRoomEntity { NativeInitializationPending: true } ||
		entity.PresentationNode is EnemyCharacter { InitializationPending: true } ||
		entity is IUpdatesDuringRoomEntityFreeze { UpdatesDuringRoomEntityFreeze: true } ||
		entity is IRoomEntityUpdateFreeze { FreezesRoomEntities: true } ||
		EntityPhase(entity) == 2 &&
		FloorToggle?.Frozen != true &&
		(entity is not (IPlayerProjectileRoomEntity or ISeedProjectileRoomEntity or BombRoomEntity or IPlayerRideableRoomEntity) ||
			(InteractionSlots.IndexOf(entity) >= 0)) &&
		!(interactionsDisabled ?? ((NativeObjectMask&0x02) != 0 || _activeEntities.Any(candidate =>
			candidate is IRoomEntityUpdateFreeze { FreezesRoomEntities: true, FreezesInteractions: true })));

	private bool HasPlayerRestriction(
		Func<IPlayerRestriction, bool> predicate)
	{
		if (FloorToggle is not null && predicate(FloorToggle)) return true;
		foreach (IRoomEntity entity in _activeEntities)
		{
			if (entity is IPlayerRestriction restriction &&
				predicate(restriction))
			{
				return true;
			}
		}
		return false;
	}

	// interactionDelete clears the physical page on the handler visit.
	// A later allocator must never see a finished owner with live bytes.
	private bool RetireFinishedInteraction(IRoomEntity entity)
	{
		if (entity.NativePool != NativeObjectPool.Interaction ||
			entity is not IRoomEntityLifetime { Finished: true } lifetime ||
			!(_activeEntities.Remove(entity) || _outgoingEntities.Remove(entity))) return false;
		lifetime.OnFinished(_pendingSpawns);
		FreeEntity(entity);
		return true;
	}

	private void RemoveFinishedEntities(RoomEntityFrame? frame = null)
	{
		for (int index = _activeEntities.Count - 1; index >= 0; index--)
		{
			IRoomEntity entity = _activeEntities[index];
			ApplyEnemyOutcomes(entity);
			if (entity is not IRoomEntityLifetime { Finished: true } lifetime)
				continue;
			lifetime.OnFinished(_pendingSpawns);
			_activeEntities.RemoveAt(index);
			FreeEntity(entity);
		}
		ProcessSpawns(frame);
	}

	private void ApplyEnemyOutcomes(IRoomEntity entity)
	{
		if (entity is not IRoomEnemyOutcomeSource source)
			return;

		while (source.TryTakeEnemyOutcome(out RoomEnemyOutcome outcome))
		{
			if (outcome.MarksRecentDefeat &&
				outcome.KillableEnemyIndex > 0)
			{
				_recentEnemyDefeats.MarkKilled(
					outcome.KillableEnemyIndex);
			}
			if (outcome.AdvancesKillCounters)
				EnemyDefeated?.Invoke();
		}
	}

	private IEnumerable<byte> UpdateAlwaysEntitiesDuringScreenTransition(double delta, Player player)
	{
		_screenTransitionFrameAccumulator += delta * FixedUpdateClock.UpdatesPerSecond;
		while (_screenTransitionFrameAccumulator >= 1.0)
		{
			_nativeEntityWalkActive = true;
			_screenTransitionFrameAccumulator -= 1.0;
			var frame = new RoomEntityFrame(player, _enemyFrameCounter, false, null);
			foreach (IRoomEntity entity in _outgoingEntities.Concat(_activeEntities))
				if (entity.PresentationNode is EnemyCharacter statusEnemy)
					statusEnemy.SetStatusPaletteSuppressed(true);
			// companionRetIfInactive admits state $00 during scrolling;
			// ordinary companion movement remains frozen after initialization.
			foreach (var entity in _outgoingEntities.Concat(_activeEntities).ToArray())
				if (entity is IRoomInitializedCompanion { RoomInitialization.Pending: true } or RaftRoomEntity or MinecartRoomEntity &&
					entity is IFixedRoomEntity && ReferenceEquals(entity, _specialObjectOwner) &&
					!_specialObjectsUpdatedBeforePlayer.Contains(entity))
					AdvanceNativeSpecialObject(entity, frame);
			UpdateNativeItemsDuringScroll(frame);
			foreach (byte header in RunScrollingObjectPass(player))
				yield return header;
			RemoveFinishedScreenTransitionEntities(_outgoingEntities);
			RemoveFinishedScreenTransitionEntities(_activeEntities);
			_specialObjectsUpdatedBeforePlayer.Clear();
			_specialObjectPassVisited = _nativeEntityWalkActive = false;
		}
	}

	private void RemoveFinishedScreenTransitionEntities(
		List<IRoomEntity> entities)
	{
		for (int index = entities.Count - 1; index >= 0; index--)
		{
			IRoomEntity entity = entities[index];
			if (entity is not IAlwaysUpdateDuringScreenTransitionRoomEntity && entity is not INativeInteractionRoomEntity && entity is not INativeItemRoomEntity ||
				entity is not IRoomEntityLifetime { Finished: true } lifetime)
			{
				continue;
			}
			lifetime.OnFinished(_pendingSpawns);
			entities.RemoveAt(index);
			FreeEntity(entity);
		}
		if (_pendingSpawns.Count != 0)
		{
			throw new InvalidOperationException(
				"An always-updating screen-transition presentation tried to spawn a room entity.");
		}
	}



	private void ClearEntities(List<IRoomEntity> entities)
	{
		foreach (IRoomEntity entity in entities)
		{
			int slot = EnemySlots.IndexOf(entity);
			ReleaseSpecialObject(entity, preserveRetained: true);
			FreeEntity(entity);
			// clearObjectsWithEnabled2 clears all $40 object bytes. Unlike
			// a handler's enemyDelete path it cannot retain counter1.
			if (slot >= 0)
				EnemySlots.ClearRetainedCounter(slot);
		}
		entities.Clear();
	}

	private void FreeEntity(IRoomEntity entity)
	{
		_scrollInitialized.Remove(entity);
		if (entity is INativeItemRoomEntity nativeItem) nativeItem.ReleaseNativeItemSlot();
		if (entity is BombRoomEntity bomb) bomb.Bomb.ReleaseNativeEnabled();
		if (entity is SomariaBlockRoomEntity somaria) somaria.Block.ReleaseNativeEnabled();
		if (entity is INativeInteractionSlotBinding nativeInteraction)
			nativeInteraction.ReleaseNativeInteractionSlot();
		ReleaseSpecialObject(entity, preserveRetained: false);
		entity.OnRetired();
		if (entity.PresentationNode is NpcCharacter npc)
		{
			npc.NativeActivationChanged = null;
			if (InteractionSlots.IndexOf(entity) is var slot && slot >= 0) _aButtons.Remove(0xd0 + slot);
			npc.RegisterButton = null;
			npc.NotifyRetired();
		}
		InteractionSlots.Release(entity);
		PartSlots.Release(entity);
		EnemySlots.Retire(entity);
		UnregisterNpcTalkLifecycle(entity);
		if (entity.PresentationNode is not { } node) return;
		if (!GodotObject.IsInstanceValid(node) ||
			node.IsQueuedForDeletion())
		{
			return;
		}
		if (node.GetParent() == _worldRoot)
			_worldRoot.RemoveChild(node);
		node.QueueFree();
	}

	internal void OnTimePortalEntered(TimePortal portal) => TimePortalEntered?.Invoke(portal);
	internal void OnGroundTreasureCollected(
		GroundTreasurePickup treasure,
		Player player) =>
		ActivateGroundTreasure(treasure, player, immediate: false);

	private void ActivateGroundTreasure(
		GroundTreasurePickup treasure,
		Player player,
		bool immediate)
	{
		GroundTreasureDatabaseRecord record = treasure.Record;
		if (!immediate &&
			(record.SoundOrder != GroundTreasureSoundOrder.BehaviourThenGrab ||
			 record.DialogueTiming != GroundTreasureDialogueTiming.BeforeGrab ||
			 record.CompletionOwner !=
				GroundTreasureCompletionOwner.SharedInteraction))
		{
			throw new InvalidOperationException(
				$"Collectible ground treasure from {record.Source} has " +
				"immediate-grant-only policy.");
		}
		if (_inventory is null)
		{
			throw new InvalidOperationException(
				$"Ground treasure from {record.Source} cannot write inventory " +
				"without an InventoryState.");
		}

		TreasureObjectRecord treasureObject =
			_treasures.GetObject(record.TreasureObject);
		switch (record.InventoryWrite)
		{
			case GroundTreasureInventoryWrite.TreasureObject:
				_inventory.GiveTreasure(treasureObject);
				break;
			case GroundTreasureInventoryWrite.UnappraisedRing:
				_inventory.GiveTreasure(TreasureId.Ring, record.NativeRingGrantParameter!.Value);
				break;
			default:
				throw new InvalidOperationException(
					$"Ground treasure from {record.Source} has unsupported " +
					$"inventory policy {record.InventoryWrite}.");
		}

		if (record.RoomFlagTiming == GroundTreasureRoomFlagTiming.OnActivation)
		{
			if (_saveData is null)
			{
				throw new InvalidOperationException(
					$"Ground treasure from {record.Source} cannot set " +
					"ROOMFLAG_ITEM without OracleSaveData.");
			}
			_saveData.SetRoomFlag(
				record.Group, record.Room, OracleSaveData.RoomFlagItem);
		}

		if (record.GrabMode != TreasureGrabMode.SpinSlash && record.SoundOrder == GroundTreasureSoundOrder.BehaviourThenGrab)
			PlayGroundTreasureBehaviourSound(treasureObject);

		GroundTreasureCollected?.Invoke(treasure, player);
		if (record.DialogueTiming == GroundTreasureDialogueTiming.BeforeGrab)
			RequestGroundTreasureDialogue(treasure, treasureObject, player);

		if (record.SpawnMode == TreasureSpawnMode.FromUnderwater)
			OnSoundRequested(SoundId.SndGetItem);
		if (!immediate)
			return;

		treasure.BeginGranted(player);
		if (record.GrabMode != TreasureGrabMode.SpinSlash && record.SoundOrder == GroundTreasureSoundOrder.GrabThenBehaviour)
			PlayGroundTreasureBehaviourSound(treasureObject);
		if (record.DialogueTiming == GroundTreasureDialogueTiming.AfterGrab)
			RequestGroundTreasureDialogue(treasure, treasureObject, player);
	}

	private void PlayGroundTreasureBehaviourSound(
		TreasureObjectRecord treasure)
	{
		int sound = _treasures.GetBehaviour(treasure.TreasureId).Sound;
		if (sound != SoundId.MusNone)
			OnSoundRequested(sound);
	}

	private void RequestGroundTreasureDialogue(
		GroundTreasurePickup treasure,
		TreasureObjectRecord treasureObject,
		Player player)
	{
		if (!string.IsNullOrEmpty(treasureObject.Message))
		{
			GroundTreasureDialogueRequested?.Invoke(
				treasure, treasureObject, player);
		}
	}
	internal void OnDungeonEntranceTriggered(int textId, string message) =>
		DungeonEntranceTriggered?.Invoke(textId, message);
	internal void OnRoomWarpRequested(Warp warp) =>
		_pendingRoomWarp = warp;
	internal void OnItemDropEnteredHazard(
		Vector2 position,
		HazardType hazard) => TryCreateSplash(position, hazard);
	internal void OnObjectFellInHole(ObjectFellInHoleKind kind)
	{
		_factory.PublishFallingHoleEvent(_roomForActiveEntities, kind);
		ObjectFellInHole?.Invoke(kind);
	}

	internal void OnDungeonEssenceTriggered(
		DungeonEssence essence,
		Player player) => DungeonEssenceTriggered?.Invoke(essence, player);

	internal void OnRoomEntityDialogueRequested(
		int textId,
		string message,
		Vector2 position) =>
		RoomEntityDialogueRequested?.Invoke(textId, message, position);

	internal void OnMapleDialogueRequested(
		int textId,
		string message,
		Player player) =>
		MapleDialogueRequested?.Invoke(textId, message, player);

	internal bool OnMapleItemCollected(
		MapleItemRecord item,
		Player player)
	{
		if (item.Index == 0)
		{
			// itemFromMaple.s @func_4e6e: checked creation precedes bit7 and
			// PART deletion. Only INTERAC$60 owns inventory/presentation.
			if (!TryCreateGroundTreasure(new(_roomForActiveEntities.Group, _roomForActiveEntities.Id,
				item.Index, (int)player.Position.Y & 0xff, (int)player.Position.X & 0xff,
				"TREASURE_OBJECT_HEART_PIECE_02", "itemFromMaple.s:@func_4e6e createTreasure TREASURE_HEART_PIECE,$02")
				{ ExpectedTreasureId = TreasureId.HeartPiece, ExpectedSubId = 2, ExpectedObjectParameter = 1,
					RoomFlagTiming = GroundTreasureRoomFlagTiming.Never })) return false;
			_saveData!.SetMapleState(_saveData.MapleState | 0x80);
			return true;
		}
		MapleItemCollected?.Invoke(item, player);
		return true;
	}

	internal void OnSeedTreeMessageRequested(
		int textId,
		string message,
		Vector2 position) =>
		SeedTreeMessageRequested?.Invoke(textId, message, position);

	internal void OnOwlStatueMessageRequested(
		int textId,
		string message,
		Vector2 position) =>
		OwlStatueMessageRequested?.Invoke(textId, message, position);

	// Native setTile can reject a full queue. Publish changed-room notification only on acceptance.
	internal bool TryWriteQueuedRoomTile(RoomSession rooms, byte position, byte tile)
	{
		bool changed = rooms.TrySetTile(position, tile);
		if (changed) OnRoomTileChanged();
		return changed;
	}

	internal void OnRoomTileChanged() => RoomTileChanged?.Invoke();
	internal void OnSoundRequested(int sound) => SoundRequested?.Invoke(sound);
	internal void OnRoomMusicRequested(int group, int room) =>
		RoomMusicRequested?.Invoke(group, room);

	private void DispatchPendingRoomWarp()
	{
		if (_pendingRoomWarp is not { } warp)
			return;
		_pendingRoomWarp = null;
		RoomWarpRequested?.Invoke(warp);
	}

	private static List<T> SelectNodes<T>(IEnumerable<IRoomEntity> entities) where T : Node2D
	{
		var result = new List<T>();
		foreach (IRoomEntity entity in entities)
		{
			if (entity.PresentationNode is T node)
				result.Add(node);
		}
		return result;
	}

	private static bool ReadGameButtonJustPressed() =>
		Input.IsActionJustPressed("attack") ||
		Input.IsActionJustPressed("item") ||
		Input.IsActionJustPressed("move_up") ||
		Input.IsActionJustPressed("move_right") ||
		Input.IsActionJustPressed("move_down") ||
		Input.IsActionJustPressed("move_left");
}

internal readonly record struct RoomEntityManagerState(
	byte ActiveTriggers,
	double FrameAccumulator,
	int FrameCounter,
	RecentEnemyDefeatsState RecentEnemyDefeats);

internal readonly record struct RoomEntityFrame(
	Player Player,
	int Counter,
	bool AnyButtonJustPressed,
	Vector2? ScentSeedTarget = null,
	int SwitchHookState = 0,
	Vector2? EnemyTarget = null,
	Vector2? LinkTarget = null,
	NativeLinkObjectPose? LinkObjectPose = null)
{
	internal NativeLinkObjectPose NativeLinkPose => LinkObjectPose ?? NativeLinkObjectPose.Capture(Player);
}

internal sealed record SwordBeamSpawn(Vector2 LinkPosition, int Direction)
	: RoomEntitySpawn;

internal sealed record AllocatedPartUpdateSpawn(IRoomEntity Entity) : RoomEntitySpawn;

internal sealed record ItemDropSpawn(
	int SubId,
	Vector2 Position,
	int Angle = ObjectAngle.Up,
	bool DugUp = false,
	bool UpdateThisFrame = false,
	int ZHigh = 0,
	int InvincibilityCounter = 0,
	bool AllocatedByGetFreePartSlot = false) : RoomEntitySpawn(UpdateThisFrame);

internal sealed record FallingDownHoleSpawn(Vector2 Position, bool Silent = false,
	ObjectFellInHoleKind? ObjectKind = null) : RoomEntitySpawn;

internal enum ObjectFellInHoleKind
{
	Bomb = 0,
	Bombchu = 1,
	CaneOfSomariaBlock = 2,
	EmberSeed = 3,
	ScentSeed = 4,
	GaleSeed = 5,
	MysterySeed = 6,
	BraceletObject = 7,
	PushBlock = 8,
	HarmlessHardhatBeetle = 9
}

internal sealed record EnemySplashSpawn(
	Vector2 Position,
	HazardType Hazard,
	int ZHigh = 0,
	int SubId = 0) : RoomEntitySpawn;
