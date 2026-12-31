
namespace Oracles;

// creation shares the manager's authoritative state and named operations.
// Live providers are sampled by the owner when actors call them, including
// providers assigned after this factory and those actors were constructed.
internal sealed partial class AgesRoomEntityFactory : IRoomEntityFactory
{
    internal MooshRescueEvent? MooshRescue { get; set; }
    internal ImpaIntroEvent? ImpaIntro { get; set; }
    internal NayruIntroEvent? NayruIntro { get; set; }
    internal RickyGlovesEvent? RickyGloves { get; set; }
    internal MooshGoodbyeEvent? MooshGoodbye { get; set; }
    internal Func<NpcRecord, IRoomEntity>? BlackTowerRalphFactory { get; set; }
    internal Func<NpcRecord, IRoomEntity>? ZeldaRescueFactory { get; set; }
    internal Func<NpcRecord, IRoomEntity>? RoomOfRitesZeldaFactory { get; set; }
    internal Func<FinalDungeonEntryDatabase, IRoomEntity>? FinalDungeonEnergyFactory { get; set; }
    internal Func<DungeonObjectRecord, RoomOfRitesRitualDatabase, IRoomEntity>? ZeldaApproachFactory { get; set; }
    internal Func<NpcRecord, IRoomEntity>? VeranFaceFactory { get; set; }
    internal Func<NpcRecord, IRoomEntity>? PostD7AmbiFactory { get; set; }
    internal Func<NpcRecord, IRoomEntity>? PoeFactory { get; set; }
    internal Func<NpcRecord, IRoomEntity>? DefeatedMoblinFactory { get; set; }
    internal Func<NpcRecord, IRoomEntity>? PalaceRalphFactory { get; set; }
    internal Func<NpcRecord, IRoomEntity>? RaftonFactory { get; set; }
    internal Func<OracleRoomData, NativeObjectInstruction, IRoomEntity>? PatchResetFactory { get; set; }
    internal Func<NpcRecord, IRoomEntity>? RalphSceneFactory { get; set; }
    internal Func<OracleRoomData, NativeObjectInstruction, IRoomEntity>? RaftwreckFactory { get; set; }
    internal TokayTheftEvent? TokayTheft { get; set; }
    internal TokayTradingEvent? TokayTrading { get; set; }
    internal VasuShopEvent? VasuScript { get; set; }
    internal Func<NpcRecord, IRoomEntity>? GhostKidsFactory { get; set; }
    internal Func<NpcRecord, IRoomEntity>? ShootingGalleryKeeperFactory { get; set; }
    internal Func<OracleRoomData, NativeObjectInstruction, IRoomEntity>? RemoteMakuFactory { get; set; }
    internal Func<OracleRoomData, NativeObjectInstruction, IRoomEntity>? PostD3Factory { get; set; }
    internal Func<VireEntranceDatabase, IRoomEntity>? VireEntranceFactory { get; set; }
    internal AgesCompanionScriptController? NativeCompanions { get; set; }
    private AgesCompanionScriptController CompanionScripts => NativeCompanions ??
        throw new InvalidOperationException("Ages native animals require their script services.");
    public IRoomEntity? CreateStandaloneEnemy(int id, int subId, OracleRoomData room, Vector2 position,
        string source, out string error) => EnemyFactory.CreateStandaloneEnemy(id,subId,room,position,source,out error);

    public string AssetRoot => enemies.AssetRoot;
    public bool CanReconstructDebugSpecialObject(OracleRuntimeState memory, int group, int room) =>
        memory.ReadWramByte(0xd101) == SpecialObjectId.Raft
            ? RaftRoomEntity.CanReconstruct(memory, Resources.Raft.Behavior)
            : _common.CanReconstructDebugSpecialObject(memory, group, room);
    public void ValidateDebugNativeInteractions(OracleRuntimeState memory)
    {
        _common.ValidateDebugMinecarts(memory);
        for (int slot = 2; slot < 16; slot++)
        {
            int at = 0xd040 + slot * 0x100;
            if (memory.ReadWramByte(at) != 0 && memory.ReadWramByte(at + 1) == 0x7c)
                throw new NotSupportedException($"screenDistortion.s: INTERAC $7c slot${at:x4} has no transient debug reconstruction.");
            if (memory.ReadWramByte(at) == 0 || memory.ReadWramByte(at + 1) != 0xe6) continue;
            if (!RaftInteractionRoomEntity.CanReconstruct(memory, slot, Resources.Raft.Behavior))
                throw new NotSupportedException($"INTERAC $e6:${memory.ReadWramByte(at + 2):x2} slot${at:x4} state${memory.ReadWramByte(at + 4):x2}: native debug reconstruction is unsupported.");
        }
    }
    public int OpenShutterTile => Resources.DungeonMechanics.OpenTile;
    public int GetDungeonIndex(OracleRoomData room) => rooms?.GetDungeonIndex(room.Group,room.Id) ?? -1;
    private readonly RoomEntityManager owner;
    private readonly EnemyDatabase enemies;
    private readonly TimePortalDatabase timePortals;
    private readonly RoomSession? rooms;
    internal AgesRoomEntityResources Resources { get; }
    internal FairiesWoodsEvent? FairiesWoods { get; set; }
    internal WingDungeonCollapseEvent? WingDungeonCollapse { get; set; }
    internal HarpOfAgesEvent? HarpEvent { get; set; }
    internal ToiletHandEvent? ToiletHandEvent { get; set; }
    internal CompanionForestEvent? CompanionForest { get; set; }
    internal Func<CarpenterExitRoomEntity>? CarpenterExitFactory { get; set; }
    internal Action? BeginPalacePassage { get; set; }
    internal AgesRoomEnemyFactory EnemyFactory { get; }

    private readonly BipinBlossomFamilyStateResolver _familyState;
    private readonly ItemDropDatabase _itemDrops;
    private readonly OracleRandom _random;
    private readonly OracleSaveData? _saveData;
    private readonly OracleRuntimeState _runtimeState;
    private readonly InventoryState? _inventory;
    private readonly TreasureDatabase _treasures;
    private readonly Func<long> _animationTick;
    private readonly MovingPlatformRidingState _platformRiding;
    private readonly CommonRoomEntityFactory _common;
    private AgesRickyStateAController? _rickyStateA;
    private AgesDimitriStateAController? _dimitriStateA;
    private void UpdateDimitriStateA(DimitriCompanionRoomEntity body,RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)=>
        (_dimitriStateA??=new(_runtimeState,owner.OnSoundRequested)).Update(body,frame,spawns);
    private void UpdateRickyStateA(RickyCompanionRoomEntity body,RoomEntityFrame frame,ICollection<RoomEntitySpawn> spawns)=>
        (_rickyStateA??=new(_runtimeState,rooms??throw new InvalidOperationException("Ages rickyStateA requires its live room owner."),
            Resources.RickyBody,Resources.RickyDeparture,owner.IsTextActive,owner.OnRoomEntityDialogueRequested,owner.OnSoundRequested)).Update(body,frame);

    internal AgesRoomEntityFactory(RoomEntityManager owner, EnemyDatabase enemies,
        TimePortalDatabase timePortals, RoomSession? rooms)
    {
        this.owner = owner;
        this.enemies = enemies;
        this.timePortals = timePortals;
        this.rooms = rooms;
        _familyState = owner.FamilyStateResolver;
        _itemDrops = owner.ItemDrops;
        _random = owner.Random;
        _saveData = owner.SaveData;
        _runtimeState = owner.RuntimeState;
        _inventory = owner.Inventory;
        _treasures = owner.Treasures;
        _animationTick = owner.AnimationTick;
        _platformRiding = owner.PlatformRiding;
        Resources = AgesRoomEntityResources.CreateSession(rooms);
        _common = new CommonRoomEntityFactory(owner,() => Resources.SwordBeam,rooms,UpdateRickyStateA,UpdateDimitriStateA);
        EnemyFactory = new(owner, enemies, Resources, rooms, _common);
    }

    public IEnumerable<bool> PrepareResources() => Resources.PrepareResources();
    public bool TryCreateRoomInitializationOverride(int group, OracleRoomData room, out IRoomEntity? entity)
    {
        entity = null;
        // initializeRoom tail-jumps to checked INTERAC_SCREEN_DISTORTION creation.
        if (_runtimeState.ReadField("wSentBackByStrangeForce") != 1) return false;
        if (owner.InteractionSlotAvailable) entity = new ScreenDistortionRoomEntity(owner);
        return true;
    }
    public void RefreshState(IEnumerable<IRoomEntity> entities) => owner.RefreshAgesNpcState(entities);

    public void UpdateSeedTreeRefillState(
        int activeGroup,
        int activeRoom)
    {
        if ((owner.ActiveRoom.TilesetFlags & (int)TilesetFlags.Outdoors) != 0)
            Resources.SeedTrees.UpdateRefillState(_runtimeState, activeGroup, activeRoom);
    }

    public IEnumerable<IRoomEntity> CreateRoomInitializationEntities(int group, OracleRoomData room)
    {
        if (owner.ReconstructingDebugObjects && _saveData is not null)
            for (int slot = 2; slot < 16; slot++)
            {
                int at = 0xd040 + slot * 0x100;
                if (_runtimeState.ReadWramByte(at) != 0 && _runtimeState.ReadWramByte(at + 1) == 0x16)
                {
                    Vector2 cartPosition = new(_runtimeState.ReadWramByte(at + 0x0d), _runtimeState.ReadWramByte(at + 0x0b));
                    yield return new MinecartInteractionRoomEntity(new MinecartInteractionSpawn(cartPosition,
                        NativeReconstructionSlot: slot), room, _runtimeState,
                        MinecartData.For(AssetRoot).Visual, owner);
                    continue;
                }
                if (_runtimeState.ReadWramByte(at) == 0 || _runtimeState.ReadWramByte(at + 1) != 0xe6) continue;
                Vector2 position = new(_runtimeState.ReadWramByte(at + 0x0d) + _runtimeState.ReadWramByte(at + 0x0c) / 256f,
                    _runtimeState.ReadWramByte(at + 0x0b) + _runtimeState.ReadWramByte(at + 0x0a) / 256f);
                yield return new RaftInteractionRoomEntity(new RaftInteractionSpawn(position, group, room.Id,
                    _runtimeState.ReadWramByte(at + 2), NativeReconstructionSlot: slot),
                    room, Resources.Raft.Behavior, _saveData, _runtimeState, owner);
            }
        int activeGroup = group;
        if(Resources.TokayDimitri.Matches(activeGroup,room.Id)&&!CompanionRuntimeState.AnyActive(_runtimeState))
            CompanionRuntimeState.ClearScriptScratch(_runtimeState);
        // initializeRoom calls createSeaEffectsPartIfApplicable after room
        // code, before companions and the ordered placed object stream.
        if (SuctionPitDatabase.For(AssetRoot).ShouldSpawn(room) && owner.PartSlotAvailable)
            yield return new SuctionPitRoomEntity(owner);
        // bank0.initializeRoom calls checkLoadPirateShip after sea effects,
        // before parsing companions and placed objects. This creates the
        // reserved $d1 ship for destination state-0 scrolling preload without
        // advancing the global course (which only runs in cutscene01).
        CheckLoadPirateShip();
        foreach (var portal in SavedTimePortal(group, room)) yield return portal;
        if (owner.GetCompanionForReconstruction() is not { } active)
            yield break;
        if (active.Id == SpecialObjectId.Raft && _saveData is not null)
            yield return Create(new RaftSpawn(active.Position, active.Direction, activeGroup, room.Id), room);
        else if (_common.ReconstructAnimal(active, activeGroup, room.Id) is { } spawn)
        {
            if (spawn is CompanionInitializationSpawn { Id: SpecialObjectId.Moosh } &&
                Resources.MooshGoodbye.Matches(activeGroup, room.Id))
                yield return (MooshGoodbye ?? throw new InvalidOperationException("Moosh native initialization requires its Ages content binding.")).CreateBody(active.Position);
            else
                yield return Create(spawn, room);
        }
    }

    public IRoomEntity CreateRememberedCompanion(RememberedCompanionAdmission source, OracleRoomData room)
    {
        if (source.IsInteraction)
        {
            if (source is not { SpecialObjectId: 0x13, InteractionId: 0xe6, InteractionSubId: 2 } || _saveData is null)
                throw new NotSupportedException($"{source.Source}: unbound remembered interaction content.");
            return new RaftInteractionRoomEntity(new RaftInteractionSpawn(source.Position, room.Group, room.Id),
                room, Resources.Raft.Behavior, _saveData, _runtimeState, owner);
        }
        if (source.SpecialObjectId is not (SpecialObjectId.Ricky or SpecialObjectId.Dimitri or SpecialObjectId.Moosh))
            throw new NotSupportedException($"{source.Source}: no native animal body binding.");
        if (_runtimeState.SpecialObjectSlotState != AnimalCompanionState.Initializing)
            throw new NotSupportedException($"{source.Source}: retained state ${_runtimeState.SpecialObjectSlotState:x2} has no fresh remembered-body binding.");
        return source.SpecialObjectId == SpecialObjectId.Moosh && Resources.MooshGoodbye.Matches(room.Group, room.Id)
            ? (MooshGoodbye ?? throw new InvalidOperationException($"{source.Source}: the room's native Moosh host is unbound.")).CreateBody(source.Position)
            : CompanionScripts.CreateBody(source.SpecialObjectId, source.Position);
    }

    public IRoomEntity CreateMaple(OracleRoomData room) => _common.CreateMaple(room);

    internal void CheckLoadPirateShip()
    {
        if (_saveData is null || _saveData.HasGlobalFlag(AgesGlobalFlag.PiratesGone)) return;
        var room = owner.ActiveRoom;
        var flags = (TilesetFlags)room.TilesetFlags;
        if ((flags & (TilesetFlags.Outdoors | TilesetFlags.Underwater)) != TilesetFlags.Outdoors ||
            ((flags & TilesetFlags.Past) == 0) != _saveData.IsLinkedGame ||
            room.Id != _saveData.ReadField("wPirateShipRoom") ||
            owner.ReservedPushBlock is { Active: true } || owner.InteractionSlots.Resolve(1) is not null) return;
        var ship = new PirateShipRoomEntity(owner, PirateShipDatabase.Shared.Ship(room.Group, room.Id, 0,
            _saveData.ReadField("wPirateShipY"), _saveData.ReadField("wPirateShipX")));
        owner.InteractionSlots.Bind(ship, 1);
        owner.AddEntity(ship);
    }

    public IEnumerable<IRoomEntity> CreateRoomEntities(
        int group,
        OracleRoomData room,
        EnemyPlacementContext placementContext)
    {
        using var diagnostics = OracleRoomLoadDiagnostics.Begin("factory", group, room.Id);
        var program = NativeObjectStreamDatabase.For(AssetRoot);
        var placements = new AgesRoomPlacements(program, group, room.Id);
        var impaHelp = RoomEventSourceData.Shared.Impa.HelpRecord;
        // The live story session registers its controller; standalone room-only
        // content fixtures do not create or execute story events.
        if (_saveData is not null && ImpaIntro is { } impa && group == impaHelp.Group && room.Id == impaHelp.Room)
            placements.Bind(null, impaHelp.InteractionId, impaHelp.SubId, (position, var03) =>
                [impa.CreateHelpInteraction(room, position, var03)]);

        var stone = RoomEventSourceData.Shared.Impa.StoneRecord.Actor;
        if (_saveData is not null && ImpaIntro is { } stoneEvent && group == stone.Group && room.Id == stone.Room)
            placements.Bind(null, stone.InteractionId, stone.SubId, (position, _) =>
                [stoneEvent.CreateStonePlacement(room, NativeObjectPool.Interaction, stone.InteractionId, stone.SubId, position)]);

        if (_saveData is not null && Resources.VireEntrance.Matches(group, room.Id))
            placements.Bind(null, 0xb8, 0, () => [VireEntranceFactory?.Invoke(Resources.VireEntrance) ??
                throw new InvalidOperationException($"{Resources.VireEntrance.Source}: active $b8:$00 requires its Ages story binding.")]);
        var collapse = RoomEventSourceData.Shared.WingCollapse.Record;
        if (_saveData is not null && group == collapse.Group && room.Id == collapse.Room)
            placements.Bind(null, collapse.InteractionId, collapse.SubId, () => [new WingDungeonCollapseRoomEntity(
                collapse, owner, _saveData, () => WingDungeonCollapse)]);
        if (_saveData is not null && Resources.FairiesWoods.TryController(group, room.Id, out var fairyController))
            placements.Bind(fairyController.Order, fairyController.Id, fairyController.SubId, () => [new FairyHidingMinigameRoomEntity(
                fairyController, Resources.FairiesWoods, _saveData, _runtimeState, () => FairiesWoods)]);
        if (_saveData is not null)
            foreach (var record in Resources.CompanionForest.RoomObjects(group, room.Id))
                placements.Bind(record.Order, record.Id, record.SubId, () => [CreateForestObject(record, room)]);
        if (_saveData is not null && group == 0 && room.Id == Resources.Carpenters.Constant("search-exit-room"))
            placements.Bind(null, AgesInteractionId.Carpenter, 0xff, () =>
                [CarpenterExitFactory?.Invoke() ?? throw new InvalidOperationException("carpenter.s: $9a:$ff requires its room context.")]);
        if (_saveData is not null && Resources.KeyholeControllers.TryGet(group, room.Id, out var keyhole))
            placements.Bind(keyhole.Order, keyhole.Id, keyhole.SubId, () => [new KeyholeControllerRoomEntity(keyhole, _saveData, rooms)]);
        int activeGroup = group;
        Resources.KingMoblin.ApplyRoomLayout(group,room,_animationTick());
        if (group == Resources.Patch.ResetGroup && room.Id == Resources.Patch.ResetRoom &&
            PatchResetFactory is not null)
        {
            var source = program.PlacementInstruction(group, room.Id, null, AgesInteractionId.MiscPuzzles, 0x10, null, null);
            placements.Bind(null, source.Id, source.SubId, () => [PatchResetFactory(room, source)]);
        }
        foreach (var dive in Resources.DiveWarps.ForRoom(group, room.Id))
            placements.Bind(dive.Order, 0x1f, 0, () => [new DiveWarpRoomEntity(_runtimeState, 0x1f, 0,
                new(dive.RouteIndex, dive.SourcePosition), dive.CollisionRadius, dive.SourceCenter,
                _ => dive.ToWarp(), owner.OnRoomWarpRequested)]);
        foreach (var waterfall in Resources.WaterfallWarps.Records)
            if (waterfall.Group == group && waterfall.Room == room.Id && _saveData is not null)
                placements.Bind(null, 0x1f, waterfall.Subid, () => [new WaterfallWarpRoomEntity(waterfall, _saveData, _runtimeState,
                    () => _runtimeState.ReadField("wLinkObjectIndex") == 0xd1 &&
                        CompanionRuntimeState.IsActive(_runtimeState, SpecialObjectId.Dimitri), owner.OnRoomWarpRequested)]);
        if (_saveData is not null && !owner.ReconstructingDebugObjects)
            foreach (RaftPlacement placement in Resources.Raft.GetPlacements(activeGroup, room.Id))
                placements.Bind(null, Resources.Raft.Behavior.InteractionId, placement.SubId, () => [new RaftInteractionRoomEntity(
                    new RaftInteractionSpawn(new(placement.X, placement.Y), activeGroup, room.Id, placement.SubId),
                    room, Resources.Raft.Behavior, _saveData, _runtimeState, owner)]);
        if (_saveData is not null)
        {
            if (Resources.MooshGoodbye.Matches(group, room.Id))
            {
                MooshGoodbyeEvent goodbye = MooshGoodbye ?? throw new InvalidOperationException(
                    "mainData.s:group0Map6bObjectData requires its Ages native companion binding.");
                foreach (MooshGoodbyePlacementRecord placement in Resources.MooshGoodbye.Placements)
                {
                    placements.Bind(placement.Order, placement.Id, placement.SubId, () => [placement.Id switch
                    {
                        0x71 => new CompanionBarrierRoomEntity(Resources.CompanionBarriers.GetRoomRecords(group, room.Id).Single(),
                            _saveData, _runtimeState, owner.SetSpecialObjectBarrierCoordinate, owner.OnRoomEntityDialogueRequested),
                        0x67 => new CompanionPresetSpawnerRoomEntity(placement.Id, placement.SubId, goodbye.SpawnPreset),
                        _ => throw new NotSupportedException($"{placement.Source}: unsupported native interaction ${placement.Id:x2}:${placement.SubId:x2}.")
                    }]);
                }
            }
            if (Resources.Ricky.Matches(group, room.Id))
            {
                RickyGlovesEvent ricky = RickyGloves ?? throw new InvalidOperationException(
                    "mainData.s:group0Map6aObjectData requires its Ages native interaction bindings.");
                foreach (RickyGlovesPlacementRecord placement in Resources.Ricky.Placements)
                {
                    placements.Bind(placement.Order, placement.Id, placement.SubId, () => [placement.Id switch
                    {
                        0x31 => new ImpaEncounterRoomEntity(NpcCharacter.CreateFromRecord(
                            NpcDatabase.For(AssetRoot).GetRoomNpcs(group, room.Id).Single(npc =>
                                npc.Id == placement.Id && npc.SubId == placement.SubId), AssetRoot),
                            ImpaIntro ?? throw new InvalidOperationException("Impa encounter requires its event owner.")),
                        0xdc => new RoomTileChangeWatcherRoomEntity(
                            Resources.TileChangeWatchers.GetRoomRecords(group, room.Id).Single(), room, _saveData),
                        0x71 when placement.SubId is 4 or 5 => new CompanionBarrierRoomEntity(
                            Resources.CompanionBarriers.GetRoomRecords(group, room.Id).Single(record => record.SubId == placement.SubId),
                            _saveData, _runtimeState, owner.SetSpecialObjectBarrierCoordinate, owner.OnRoomEntityDialogueRequested),
                        0x67 => new CompanionPresetSpawnerRoomEntity(placement.Id, placement.SubId, ricky.SpawnPreset),
                        0x71 when placement.SubId == 3 => new RickyGlovesControllerRoomEntity(ricky),
                        _ => throw new NotSupportedException($"{placement.Source}: unsupported native interaction ${placement.Id:x2}:${placement.SubId:x2}.")
                    }]);
                }
            }
            if (Resources.Moosh.Matches(group, room.Id))
            {
                MooshRescueEvent rescue = MooshRescue ?? throw new InvalidOperationException(
                    "mainData.s:group0Map6cObjectData requires its Ages native interaction bindings.");
                foreach (MooshRescuePlacementRecord placement in Resources.Moosh.Placements)
                {
                    placements.Bind(placement.Order, placement.Id, placement.SubId, () => [placement.Id switch
                    {
                        0x73 => new MooshRescueGhiniRoomEntity(NpcCharacter.CreateFromRecord(
                            NpcDatabase.For(AssetRoot).GetRoomNpcs(group, room.Id).Single(npc =>
                                npc.Id == placement.Id && npc.SubId == placement.SubId), AssetRoot), rescue),
                        0x71 when placement.SubId == 0 => new MooshRescueControllerRoomEntity(rescue),
                        0x71 when placement.SubId == 2 => new CompanionBarrierRoomEntity(
                            Resources.CompanionBarriers.GetRoomRecords(group, room.Id).Single(), _saveData, _runtimeState,
                            owner.SetSpecialObjectBarrierCoordinate, owner.OnRoomEntityDialogueRequested),
                        0x67 when placement.SubId == 0 => new CompanionPresetSpawnerRoomEntity(placement.Id, placement.SubId, rescue.SpawnPreset),
                        _ => throw new NotSupportedException($"{placement.Source}: unsupported native interaction ${placement.Id:x2}:${placement.SubId:x2}.")
                    }]);
                }
            }
            foreach (var ship in PirateShipDatabase.Shared.Placements)
                if (ship.Group == group && ship.Room == room.Id &&
                    _saveData.IsLinkedGame == (ship.SubId == 2) && _saveData.HasGlobalFlag(AgesGlobalFlag.PiratesGone) &&
                    !_saveData.HasRoomFlag(group, room.Id, PirateShipRoomEntity.DepartureCompletedRoomFlag))
                    placements.Bind(ship.Order, 0xc2, ship.SubId, () => [new PirateShipRoomEntity(owner,
                        PirateShipDatabase.Shared.Ship(group, room.Id, ship.SubId, ship.Y, ship.X))]);
            foreach (CompanionTutorialRecord tutorial in
                Resources.CompanionTutorials.GetRoomRecords(activeGroup, room.Id))
            {
                placements.Bind(tutorial.Order, tutorial.Id, tutorial.SubId, () => [new CompanionTutorialRoomEntity(
                    tutorial,
                    _runtimeState,
                    _saveData,
                    owner.OnRoomEntityDialogueRequested)]);
            }
            foreach (CompanionBarrierRecord barrier in
                Resources.CompanionBarriers.GetRoomRecords(activeGroup, room.Id).Where(_ => !Resources.Moosh.Matches(group, room.Id) &&
                    !Resources.Ricky.Matches(group, room.Id) && !Resources.MooshGoodbye.Matches(group, room.Id)))
            {
                placements.Bind(barrier.Order, barrier.Id, barrier.SubId, () => [new CompanionBarrierRoomEntity(
                    barrier,
                    _saveData,
                    _runtimeState,
                    owner.SetSpecialObjectBarrierCoordinate,
                    owner.OnRoomEntityDialogueRequested)]);
            }
            foreach(var source in Resources.DimitriDeparture.Placements.Where(p=>p.Group==group && p.Room==room.Id))
                placements.Bind(source.Order, 0x71, 6, () => [new DimitriDepartureRoomEntity(rooms!,owner,Resources.DimitriDeparture)]);
            foreach(var source in Resources.GroundTreasures.GetRoomRecords(group,room.Id).Where(p=>p.NativeSpawnerId==0x74))
                placements.Bind(source.Order, 0x74, 0, () => [new RickyGloveSpawnerRoomEntity(source,_saveData,
                    _inventory??throw new InvalidOperationException("$74 requires the live inventory owner."),owner)]);

        }

        // the original object-pointer and tileset tables alias side-scrolling
        // groups $06/$07 to dungeon/interior groups $04/$05. Keep ActiveGroup
        // on the RoomSession, but resolve every placed object through the
        // shared source group just as getObjectDataAddress does.
        group = group switch
        {
            6 => 4,
            7 => 5,
            _ => group
        };
        foreach (DungeonSpinnerPlacement spinner in
            Resources.DungeonSpinners.GetRoomRecords(group, room.Id))
        {
            if (DungeonSpinnerDatabase.IsEnabled(spinner, _saveData) && owner.InteractionSlotAvailable)
            {
                yield return _common.CreateSpinner(spinner);
            }
        }
        if (group == Resources.Room2e3.Record.Group &&
            room.Id == Resources.Room2e3.Record.Room)
        {
            var record = Resources.Room2e3.Record;
            placements.Bind(record.Order, record.Id, record.SubId, () => CreateRoom2e3Interaction() is { } actor ? [actor] : []);
        }
        if (group == Resources.Room5b6.Record.Group &&
            room.Id == Resources.Room5b6.Record.Room)
        {
            var record = Resources.Room5b6.Record;
            placements.Bind(record.Order, record.Id, record.SubId, () => CreateRoom5b6Interaction() is { } actor ? [actor] : []);
        }
        if (group == Resources.Room5bf.Constants.Group &&
            room.Id == Resources.Room5bf.Constants.Room)
        {
            BindRoom5bfInteractions(placements);
        }
        IReadOnlyList<DarkRoomDatabaseRecord> darkRoomRecords =
            Resources.DarkRooms.GetRoomRecords(group, room.Id);
        if (darkRoomRecords.Count > 0)
        {
            var torches = LightableTorchDatabase.For(AssetRoot);
            var darkRoomState = new DarkRoomState(room, torches, owner.RoomTransitionOwnsPalette);
            foreach (DarkRoomDatabaseRecord record in darkRoomRecords)
            {
                placements.Bind(record.Order, record.Id, record.SubId, () => [record.Kind switch
                {
                    DarkRoomDatabaseObjectKind.Reward =>
                        new DarkRoomRewardRoomEntity(
                            record, Resources.DarkRooms, darkRoomState, _saveData, owner),
                    DarkRoomDatabaseObjectKind.Handler =>
                        new DarkRoomHandlerRoomEntity(
                            record, room, torches, darkRoomState, owner),
                    _ => throw new InvalidOperationException(
                        $"Unsupported dark-room object kind in {record.Source}.")
                }]);
            }
        }

        var laterDungeonRecords = Resources.LaterDungeonRecords(group, room.Id);
        BindDungeonPlacements(placements, group, room, placementContext, laterDungeonRecords);

        foreach (var record in Resources.CollapsingFloors.InRoom(group, room.Id))
            placements.Bind(record.Order, 0xdc, 0x0b, () => [new CollapsingFloorRoomEntity(record,owner.OnSoundRequested,
                (position,tile) => owner.BreakCrackedFloor(rooms ?? throw new InvalidOperationException("INTERAC$dc:$0b requires its room session."),position,tile),
                () => owner.InteractionSlotAvailable, owner.RuntimeState)]);

        foreach (FountainPlacement fountain in Resources.Fountains.InRoom(group, room.Id))
            placements.Bind(null, 0x80, fountain.SubId, () => [new FountainDecorationRoomEntity(fountain, Resources.Fountains, _runtimeState, _saveData)]);

        if(group==Resources.JabuExterior.Group && room.Id==Resources.JabuExterior.Room)
            foreach(byte subid in Resources.JabuExterior.ActorSubIds)
                placements.Bind(null, 0xdc, subid, () => [new JabuExteriorActorRoomEntity(subid,Resources.JabuExterior,owner,
                    rooms ?? throw new InvalidOperationException("INTERAC $dc:$09/$0a requires its room session."))]);

        foreach (VolcanoPlacement record in Resources.Volcano.Placements(group, room.Id))
            placements.Bind(record.Order, 0xdc, record.SubId, () => [CreateVolcanoController(record, room)]);

        if (_saveData is not null)
        {
            // room 3:9e places its watcher after Impa, Nayru, and Zelda.
            // Nayru's house binds its watcher alongside its Impa variants.
            if (!Resources.Ricky.Matches(group, room.Id) && (group != Resources.NayruHouse.Record.Group ||
                room.Id != Resources.NayruHouse.Record.Room))
            {
                foreach (RoomTileChangeWatcherDatabaseRecord record in
                    Resources.TileChangeWatchers.GetRoomRecords(group, room.Id))
                {
                    placements.Bind(record.Order, 0xdc, 8, () => [new RoomTileChangeWatcherRoomEntity(record, room, _saveData)]);
                }
            }
        }

        if (group == 1 && room.Id == 0x46)
            placements.Bind(0, 0x6b, 2, () => [new PalaceApproachRoomEntity(owner, rooms!, Resources.PalaceApproach)]);
        foreach (var button in Resources.PalaceButtons.GetRoomRecords(group, room.Id))
            placements.Bind(null, 0xbe, button.Subid, () => [new PalaceButtonRoomEntity(owner,
                rooms ?? throw new InvalidOperationException($"{button.Source}: palace button requires live room/save ownership."), button, () => BeginPalacePassage?.Invoke())]);
        foreach (var record in Resources.SeedTrees.GetRoomRecords(group, room.Id))
            placements.Bind(record.Order, record.Id, record.SubId, () => [SeedTreeController.Create(Resources.SeedTrees, record, owner, room)]);

        foreach (TokayEntranceEyeRecord eye in Resources.TokayEntranceEyes.GetRoomEyes(group, room.Id))
            placements.Bind(eye.Order, eye.Id, eye.SubId, () => [new TokayEntranceEyeRoomEntity(eye,
                _runtimeState, _saveData ?? throw new InvalidOperationException("Tokay eye requires save state."))]);

        // rooms 2:ea/2:eb place only the $ac family spawner at this point in
        // their source object streams. Execute its state writes and expansion
        // here, before any of the spawned actors receive their first update.
        diagnostics?.Mark("before-npcs");
        IReadOnlyList<NpcRecord> roomNpcs =
            _familyState.ResolveRoomNpcs(
                group, room.Id, _saveData, _runtimeState).Where(n =>
                    !(_saveData is not null && Resources.Moosh.Matches(group, room.Id) && n.Id == AgesInteractionId.GhiniHarassingMoosh) &&
                    !laterDungeonRecords.Any(placed =>
                    placed.Kind == DungeonObjectKind.Zelda && placed.Id == n.Id && placed.SubId == n.SubId &&
                    placed.X == n.X && placed.Y == n.Y)).ToArray();
        diagnostics?.Mark("npc-resolution");
        if (group == 0 && roomNpcs.Any(record => record.Id == AgesInteractionId.Carpenter))
        {
            if (room.Id == 0x25 && _saveData?.HasGlobalFlag(Resources.Carpenters.Constant("bridge-flag")) == true)
            {
                for (int x = 0; x < 3; x++)
                for (int y = 5; y <= 6; y++)
                    room.SetPositionTileAndCollision(new Vector2(x * 16 + 8, y * 16 + 8),
                        (byte)Resources.Carpenters.Constant(y == 5 ? "bridge-top" : "bridge-bottom"), null, _animationTick());
            }
            foreach (NpcRecord record in roomNpcs)
            {
                RequireNpcImplementation(record, NpcImplementationClassification.EventOwned);
                placements.BindNpc(record, () => new CarpenterRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot), Resources.Carpenters,
                    _runtimeState, _saveData, room, _animationTick()));
            }
        }
        else if (roomNpcs.Any(record => record.Id == AgesInteractionId.Patch))
        {
            foreach (NpcRecord record in roomNpcs)
            {
                RequireNpcImplementation(record, NpcImplementationClassification.EventOwned);
                if (record.Id != AgesInteractionId.Patch || record.SubId > 2)
                    throw new InvalidOperationException($"patch.s: unexpected room NPC ${record.Id:x2}:${record.SubId:x2}.");
                placements.BindNpc(record, () => new PatchRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot), _runtimeState));
            }
        }
        else if (roomNpcs.Any(record => record.Id == AgesInteractionId.SymmetryNpc))
        {
            if (group == Resources.TuniNut.Constant("group") && room.Id == Resources.TuniNut.Constant("room"))
                placements.Bind(0, 0xb1, 0, () => [new TuniNutRoomEntity(Resources.TuniNut, Resources.Symmetry, _inventory, _saveData, room)]);
            foreach (NpcRecord record in roomNpcs)
            {
                RequireNpcImplementation(record, NpcImplementationClassification.EventOwned);
                if (record.Id != AgesInteractionId.SymmetryNpc)
                    throw new InvalidOperationException($"symmetryNpc.s: unexpected NPC ${record.Id:x2}:${record.SubId:x2} in room ${group:x}:${room.Id:x2}.");
                placements.BindNpc(record, () => new SymmetryRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot), Resources.Symmetry, _saveData, _runtimeState));
            }
        }
        else if (Resources.MakuSproutRoom.MatchesRoom(group, room.Id))
        {
            BindMakuSproutRoom(placements, room, roomNpcs);
        }
        else if (group == 1 && room.Id == 0x48)
        {
            BindRoom148Npcs(placements, roomNpcs);
        }
        else if (group == 1 && room.Id == 0x49)
        {
            BindRoom149Family(placements, roomNpcs);
        }
        else if (group == Resources.NayruHouse.Record.Group &&
            room.Id == Resources.NayruHouse.Record.Room)
        {
            BindNayruHouseNpcs(placements, room, roomNpcs);
        }
        else if (group == Resources.LynnaShop.Group &&
            (room.Id == Resources.LynnaShop.Room || room.Id == Resources.HiddenShop.Room) || group == 3 && room.Id == 0xfe)
        {
            diagnostics?.Mark("shop-dispatch");
            BindLynnaShop(placements, room, roomNpcs);
        }
        else if (group == 3 && room.Id == 0xed)
        {
            var database = RoomEventSourceData.Shared.SyrupShop;
            foreach (NpcRecord record in roomNpcs)
            {
                RequireNpcImplementation(record, NpcImplementationClassification.EventOwned);
                placements.BindNpc(record, () => CreateActor(record));
            }

            IRoomEntity CreateActor(NpcRecord record)
            {
                NpcCharacter actor = NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot);
                actor.SetDialogue(0, string.Empty, canFace: false);
                actor.SetScriptButtonSensitive(true);
                actor.SetBlocksLink(record.Id == 0x5f);
                actor.SetCollisionRadii(record.Id == 0x5f ? database.Constant("syrup-radius-y") : 6,
                    record.Id == 0x5f ? database.Constant("syrup-radius-x") : 6);
                return new SyrupShopActorRoomEntity(actor);
            }
        }
        else if (group == Resources.TokayShop.Group && room.Id == Resources.TokayShop.Room)
        {
            BindTokayShop(placements, roomNpcs);
        }
        else if (group == Resources.VasuShop.Group && room.Id == Resources.VasuShop.Room)
        {
            BindVasuShopNpcs(placements, roomNpcs);
        }
        else
        {
            foreach (var placed in Resources.Library.Placements.Where(p => p.Group == group && p.Room == room.Id))
                placements.Bind(placed.Order, placed.Id, placed.SubId, () => [new LibraryActorRoomEntity(NpcCharacter.CreateFromRecord(
                    Resources.Library.Actor(group, room.Id, placed.Id, placed.SubId, placed.Y, placed.X), AgesGameContent.AssetRoot),
                    Resources.Library, _saveData, _runtimeState)]);
            if (group == 2 && room.Id is 0xea or 0xeb)
                placements.Bind(0, 0xac, room.Id - 0xea, () => roomNpcs.SelectMany(CreateNpc));
            else
                foreach (var npc in roomNpcs)
                {
                    if (npc.Implementation == NpcImplementationClassification.DeliberatelyUnsupported ||
                        Resources.Ricky.Matches(group, room.Id) && npc is { Id: 0x31, SubId: 0 }) continue;
                    // the rupee old man's selected pose is displaced from his placement coordinates.
                    Vector2? position = npc.Id == AgesInteractionId.OldManWithRupees ? null : new(npc.X, npc.Y);
                    placements.Bind(null, npc.Id, npc.SubId, () => CreateNpc(npc), position, npc.Var03);
                }
        }

        IEnumerable<IRoomEntity> CreateNpc(NpcRecord record)
        {
            if (record is { Id: AgesInteractionId.Ralph, SubId: 0x0d } && NayruIntro is { IntroCompleted: false } &&
                _runtimeState.ReadField("wScreenTransitionDirection") != ObjectDirection.Right)
            {
                // ralphState0 initializes graphics, then @initSubid0d deletes unless entering right.
                yield return NayruIntro.CreateRetiringRalph(record, room);
                yield break;
            }
            switch (record.Implementation)
            {
                case NpcImplementationClassification.OrdinaryGeneric:
                    if (Resources.LinkedNpcs.TryGet(record, out var linkedSecret))
                    {
                        yield return CreateLinkedSecretNpc(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot), linkedSecret);
                        break;
                    }
                    if (record.Id == AgesInteractionId.Tokay)
                    {
                        var tokay = new TokayCharacter { Name=$"Npc_48_{record.SubId:x2}" };
                        tokay.Initialize(record, AgesGameContent.AssetRoot);
                        ConfigureTokayActor(tokay);
                        tokay.NativeAnimation=TokayAnimationMode.FaceLink;
                        yield return new TokayNpcRoomEntity(tokay, InitializeTokayAccessory, _runtimeState);
                        break;
                    }
                    var ordinary = record.Id == AgesInteractionId.Zora
                        ? new ZoraNpcRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot))
                        : new NpcRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot),
                            initializeStoryOnce: record is { Id: AgesInteractionId.MiscMan, SubId: 2 or 3 or 5 or 6 }
                                or { Id: AgesInteractionId.MiscMan2, SubId: 3 or 4 }
                                or { Id: AgesInteractionId.PastGuy, SubId: 1 or 2 }
                                or { Id: AgesInteractionId.PastOldLady, SubId: 1 }
                                or { Id: AgesInteractionId.OldLady, SubId: 2 }
                                or { Id: AgesInteractionId.MaleVillager, SubId: 8 }
                                or { Id: AgesInteractionId.MaleVillager, SubId: 7 }
                                or { Id: AgesInteractionId.FemaleVillager, SubId: 3 }
                                or { Id: AgesInteractionId.FemaleVillager, SubId: 4 }
                                or { Id: AgesInteractionId.PastGirl, SubId: 0 }
                                or { Id: AgesInteractionId.Subrosian, SubId: 0 }
                                or { Id: AgesInteractionId.Subrosian, SubId: 2 }
                                or { Id: AgesInteractionId.Zelda, SubId: 8 }
                                or { Id: AgesInteractionId.Ambi, SubId: 0x0a }
                                or { Id: AgesInteractionId.Ralph, SubId: 0x12 }
                                or { Id: AgesInteractionId.Nayru, SubId: 0x0b or 0x0c or 0x0d or 0x0f }
                                or { Id: AgesInteractionId.ImpaNpc, SubId: 1 or 2 or 3 }
                                or { Id: 0x39, SubId: 2 or 3 },
                            // both postgame actors call npcFaceLinkAndAnimate
                            // before interactionRunScript consumes the A-button.
                            animateBeforeDialogue: record is { Id: AgesInteractionId.Ambi, SubId: 0x0a }
                                or { Id: AgesInteractionId.Ralph, SubId: 0x12 },
                            // These state-zero dispatchers explicitly jump to
                            // interactionDelete when their imported visibility
                            // predicate fails. They still allocate in room order.
                            deleteIfInactiveOnInitialization: record is { Id: 0x39, SubId: 2 or 3 }
                                or { Id: AgesInteractionId.MaleVillager, SubId: >= 4 and <= 8 }
                                or { Id: AgesInteractionId.FemaleVillager, SubId: >= 1 and <= 5 }
                                or { Id: AgesInteractionId.Boy, SubId: 2 }
                                or { Id: AgesInteractionId.PastGirl, SubId: 0 }
                                or { Id: AgesInteractionId.MiscMan, SubId: <= 6 }
                                or { Id: AgesInteractionId.MiscMan2, SubId: 0 or 2 or 3 or 4 }
                                or { Id: AgesInteractionId.PastGuy, SubId: 1 or 2 }
                                or { Id: AgesInteractionId.ImpaNpc, SubId: 1 or 2 or 3 }
                                or { Id: AgesInteractionId.Zelda, SubId: 8 }
                                or { Id: AgesInteractionId.OldLady, SubId: 2 }
                                or { Id: AgesInteractionId.Ambi, SubId: 0x0a }
                                or { Id: AgesInteractionId.Ralph, SubId: 0x12 }
                                or { Id: AgesInteractionId.HardhatWorker, SubId: 1 }
                                or { Id: AgesInteractionId.Soldier, SubId: 0 or 1 }
                                or { Id: AgesInteractionId.PastOldLady, SubId: 0 or 1 }
                                // Rosa $68:$01 initializes graphics and runs a linked-game
                                // script predicate before deleting its physical slot.
                                or { Id: AgesInteractionId.Rosa, SubId: 1 }
                                or { Id: AgesInteractionId.Subrosian, SubId: 0 or 2 }
                                or { Id: AgesInteractionId.Nayru, SubId: 0x0b or 0x0c or 0x0d or 0x0f });
                    BindGenericConversation(ordinary);
                    yield return ordinary;
                    break;
                case NpcImplementationClassification.SpecializedNative:
                    IRoomEntity specialized = group == 4 && room.Id is 0xe0 or 0xe1 or 0xe2 or 0xe7 or 0xe8
                        ? CreateBlackTowerNpc(record) : CreateSpecializedNpc(record, room);
                    yield return specialized;
                    if (specialized.Node is TokayCharacter { Accessory: { } accessory } actor && actor.Record.SubId!=0x1d)
                        yield return accessory;
                    if (specialized is RosaNpcRoomEntity { Shovel: { } shovel })
                        yield return shovel;
                    break;
                case NpcImplementationClassification.EventOwned:
                    if (record is { Id: 0x3c, SubId: 3 or 4 } or { Id: 0x3f, SubId: 2 })
                    {
                        yield return GhostKidsFactory?.Invoke(record) ??
                            throw new InvalidOperationException("Fearful child requires its native script owner.");
                        break;
                    }
                    // These source state-zero handlers initialize graphics before
                    // checking their admission predicate and deleting the slot.
                    if (record is { Id: AgesInteractionId.Soldier, SubId: 0x02 or 0x03 or 0x04 or 0x05 or 0x06 or 0x07 or 0x09 or 0x0b })
                    {
                        var soldier = NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot);
                        yield return new ConditionalEventOwnedNpcRoomEntity(soldier)
                        {
                            // Native palace soldiers check admission before graphics.
                            ArrivalGraphics = () => soldier.Active ? InteractionGraphicsHeaders.For(AssetRoot)
                                .Get(record.Id, record.SubId) : null,
                            OnAdmittedInitialization = record.SubId == 0x0b ? npc =>
                            {
                                // soldierSubid0b writes palette2 and visible82;
                                // state one only advances animation.
                                npc.SetSourceOamFlags(2);
                                npc.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex);
                            } : null
                        };
                        break;
                    }
                    if (record is { Id: AgesInteractionId.Ralph, SubId: 0x0a }
                        or { Id: 0x31, SubId: 4 or 5 }
                        or { Id: AgesInteractionId.Nayru, SubId: 0x01 or 0x0a }
                        or { Id: AgesInteractionId.Ambi, SubId: 0 }
                        or { Id: AgesInteractionId.Zelda, SubId: 4 })
                    {
                        yield return new ConditionalEventOwnedNpcRoomEntity(
                            NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot))
                        {
                            ArrivalGraphics = () => InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot)
                                .Get(record.Id, record.SubId)
                        };
                        break;
                    }
                    if(record is {Id:0x2d,SubId:0})
                    {
                        yield return VeranFaceFactory?.Invoke(record) ??
                            throw new InvalidOperationException("INTERAC_VERAN_CUTSCENE_FACE $2d:$00 requires its native script host.");
                        break;
                    }
                    if (record is {Id:0x4d,SubId:6})
                    {
                        yield return owner.BlackTowerPossession.CreateAmbi(record);
                        break;
                    }
                    if (record is { Id: 0x37, SubId: 0x0c })
                    {
                        yield return BlackTowerRalphFactory?.Invoke(record) ??
                            throw new InvalidOperationException("INTERAC_RALPH $37:$0c requires its Black Tower event owner.");
                        break;
                    }
                    if (record.Id == AgesInteractionId.PirateCaptain)
                    {
                        yield return new PirateCaptainRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot), owner);
                        break;
                    }
                    if (record is { Id: 0x4d, SubId: 3 })
                    {
                        yield return PostD7AmbiFactory?.Invoke(record) ??
                            throw new InvalidOperationException("INTERAC_AMBI $4d:$03 requires the post-D7 native controller.");
                        break;
                    }
                    if (record.Id == 0x32 && record.SubId == 2)
                    {
                        yield return new SeaFairyNpcRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot));
                        break;
                    }
                    if (record.Id == AgesInteractionId.KingZora || record.Id == AgesInteractionId.Zora && record.SubId is 0x10 or 0x11 or 0x12)
                    {
                        yield return new OceanScriptNpcRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot));
                        break;
                    }
                    if (record is { Id: AgesInteractionId.Tokay, SubId: < 5 } && TokayTheft is not null)
                    {
                        yield return TokayTheft.CreateThief(record);
                        break;
                    }
                    yield return record is { Id: 0x6d, SubId: 0 }
                        ? new PalacePossessionRoomEntity(owner,Resources.PalacePossession,0x6d,0,new(record.X,record.Y),
                            entryDirection: placementContext.BossEntryDirection==Vector2I.Down?2:
                                placementContext.BossEntryDirection==Vector2I.Left?3:
                                placementContext.BossEntryDirection==Vector2I.Right?1:0)
                        : record is { Id: AgesInteractionId.Ralph, SubId: 0x09 }
                        ? PalaceRalphFactory?.Invoke(record) ?? throw new InvalidOperationException("INTERAC_RALPH $37:$09 requires its native palace event owner.")
                        : record is { Id: AgesInteractionId.Ralph, SubId: 0x0d }
                        ? new EventOwnedNpcRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot))
                        {
                            // ralphState0 initializes graphics before the portal entry/one-shot guard.
                            ArrivalGraphics = () => InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot)
                                .Get(AgesInteractionId.Ralph, record.SubId)
                        }
                        : record is { Id: AgesInteractionId.HardhatWorker, SubId: 2 }
                        ? new InitialVisitEventOwnedNpcRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot))
                        : record is { Id: AgesInteractionId.Plen, SubId: 0 }
                        ? new PlenRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot))
                        : record is { Id: AgesInteractionId.KingMoblinDefeated, SubId: 0 }
                        // An unadmitted placed $72 still occupies its original slot until state zero.
                        ? _saveData is not null && DefeatedMoblinEvent.IsAdmitted(_saveData)
                            ? DefeatedMoblinFactory!.Invoke(record)
                            : new ConditionalEventOwnedNpcRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot))
                        : record is { Id: AgesInteractionId.BombUpgradeFairy, SubId: 0 }
                        ? new BombUpgradeFairyRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot), _runtimeState)
                        : record.Id is AgesInteractionId.Goron or AgesInteractionId.GoronElder || record is {Id:AgesInteractionId.ShootingGallery,SubId:1} or {Id:AgesInteractionId.Troy,SubId:0}
                            ? new GoronCaveRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot), _runtimeState)
                            : record is { Id: AgesInteractionId.Zelda, SubId: 0 }
                            ? RoomOfRitesZeldaFactory?.Invoke(record) ?? throw new InvalidOperationException("Room $5:$f1 requires its Zelda $ad:$00 native owner.")
                            : record is { Id: 0x31, SubId: 0x07 } or { Id: 0x4c, SubId: 0x04 }
                            ? ZeldaRescueFactory?.Invoke(record) ?? throw new InvalidOperationException("Room $0:$65 requires its Zelda rescue native owner.")
                            : new EventOwnedNpcRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot));
                    break;
                case NpcImplementationClassification.DeliberatelyUnsupported:
                    break;
                default:
                    throw UnsupportedNpcClassification(record);
            }
        }

        foreach (var record in Resources.SharedInteractions.NpcTail(group, room.Id))
            placements.Bind(record.Order, record.Id, record.SubId, () => [CreateSharedDecoration(record, room)]);

        if(_saveData is not null&&Resources.TokayDimitri.Matches(group,room.Id))
        {
            // the complete placed prefix reserves $d2-$d5 before state-zero
            // $67:$03 may delete. $71:$07 must retain the later physical slot.
            foreach(var placement in Resources.TokayDimitri.Placements.Where(p=>p.Id!=0x48))
            {
                placements.Bind(placement.Order, placement.Id, placement.SubId, () => [placement.Id == 0x67
                    ? new CompanionPresetSpawnerRoomEntity(placement.Id, placement.SubId, () => SpawnDimitriPreset(activeGroup,room))
                    : new DimitriRescueScriptRoomEntity(_saveData)]);
            }
        }

        // group1MapacObjectData places the room-flag-gated $80:$04
        // decoration immediately after the $48:$11 Tokay. Its initial state
        // deletes it while bit $80 is clear; the planting script recreates it
        // dynamically after setting that flag.
        if (_saveData is not null && Resources.TokaySeedlingPlot.MatchesRoom(group, room.Id))
            placements.Bind(null, 0x80, 4, () => [new TokaySeedlingDecorationRoomEntity(
                Resources.TokaySeedlingPlot.Record, _runtimeState, _saveData)]);

        var doorway = Resources.BlackTowerDoorway.Data;
        if (_saveData is not null && group == doorway.Group && room.Id == doorway.Room)
        {
            placements.Bind(null, doorway.InteractionId, doorway.SubId, () => [new ContactWarpRoomEntity(
                owner, doorway.InteractionId, doorway.SubId, new(doorway.X, doorway.Y),
                new(doorway.ObjectRadiusX, doorway.ObjectRadiusY),
                () =>
                {
                    foreach (int packed in new[] { doorway.ClearPositionA, doorway.ClearPositionB })
                        // interactiondc_subid10 writes wRoomLayout only.
                        // Preserve the independently loaded collision byte and tilemap.
                        room.SetLayoutTileOnly(
                            OracleRoomData.MetatileCenter(packed), 0, _animationTick());
                },
                () =>
                {
                    bool swapped = _saveData.HasRoomFlag(group, room.Id, (byte)doorway.RoomFlagMask);
                    return new Warp(group, room.Id, -1, 0, 0,
                        swapped ? doorway.SetDestinationGroup : doorway.ClearDestinationGroup,
                        swapped ? doorway.SetDestinationRoom : doorway.ClearDestinationRoom,
                        doorway.DestinationPosition, (doorway.WarpTransition >> 4) & 7,
                        doorway.WarpTransition & 15, NativeSource: doorway.Source,
                        DirectRoomLoad: doorway.WarpTransition2 == 1);
                }, doorway.Sound)]);
        }

        if (_saveData is not null && Resources.GashaSpots.TryGetSpot(group, room.Id, out SpotRecord spot))
            placements.Bind(null, InteractionId.GashaSpot, spot.SubId, () => [GashaSpotInteraction.Create(Resources.GashaSpots, spot, room, _saveData, owner)]);

        foreach (GroundTreasureDatabaseRecord record in
            Resources.GroundTreasures.GetRoomRecords(group, room.Id))
        {
            if(record.NativeSpawnerId>=0)continue;
            // $dc:$07 always occupies its placement slot, even after the
            // room item was collected. Its first visit allocates $60 before deleting.
            placements.Bind(record.Order, 0xdc, 7, () => [new StaticTreasureProducerRoomEntity(
                new(record.X, record.Y), () =>
                {
                    if (GroundTreasureDatabase.ShouldSpawn(record, _saveData, _inventory) &&
                        owner.InteractionSlotAvailable)
                        owner.AddEntity(_common.CreateGroundTreasure(new(record, 0), room, hideUntilFirstUpdate: true));
                })]);
        }

        // $dc:$03/$04 precede both $e1 portals in the source object stream.
        // Keep their state-0 updates separate from creation and from reveal.
        foreach (var portal in timePortals.GetRoomPortals(group, room.Id))
            placements.Bind(null, 0xe1, portal.SubId, () => [CreatePlacedPortal(portal, room)], new Vector2(portal.X, portal.Y));
        if (_saveData is not null)
        {
            foreach (PortalRevealRecord record in timePortals.GetRoomReveals(group, room.Id))
                placements.Bind(record.Order, 0xdc, record.SubId, () => [new PortalRevealRoomEntity(
                    record, room, _saveData, owner.OnSoundRequested, owner.OnRoomTileChanged, _animationTick)]);
        }

        // $9e follows $e1 in the water-control room's object stream. Both
        // variants perform their complementary flag check in native state 0.
        if (_saveData is not null)
            foreach (var record in Resources.WaterPushblocks.GetRoom(group, room.Id))
                placements.Bind(record.Order, 0x9e, record.SubId, () => [new WaterPushblockRoomEntity(_runtimeState, record, Resources.WaterPushblocks, room, _saveData,
                    owner.OnSoundRequested, () => owner.OnRoomMusicRequested(group, room.Id), owner.OnRoomTileChanged, _animationTick)]);

        foreach (var entity in owner.CreateNativeObjectStream(group, room, program.Root(group, room.Id),
            placementContext, () => _saveData?.GetRoomFlags(group, room.Id) ?? 0, BoundStreamOrder, instruction => placements.At(instruction.Address)))
            yield return entity;
        int? BoundStreamOrder(NativeObjectInstruction instruction)
        {
            if (instruction.Opcode is 1 or 2 &&
                instruction.Id is InteractionId.MovingSideScrollPlatform or InteractionId.DisappearingPlatform or InteractionId.Roller) return 0;
            if (instruction.Opcode == 8 && instruction.Id == PartId.TriforceStone && ImpaIntro is not null)
                return 0;
            if (instruction.IsInteraction && NayruIntro is not null &&
                (instruction.Id == AgesInteractionId.PlayNayruMusic || instruction is { Id: AgesInteractionId.Miscellaneous1, SubId: 1 }))
                return 0;
            if (instruction.IsInteraction && instruction.Id == AgesInteractionId.HarpOfAgesSpawner && HarpEvent is not null) return 0;
            if (instruction.IsInteraction && instruction.Id == AgesInteractionId.RaftwreckCutscene && RaftwreckFactory is not null) return 0;
            if (instruction.IsInteraction && instruction is { Id: AgesInteractionId.Miscellaneous1, SubId: 8 } && TokayTheft is not null) return 0;
            if (instruction.IsInteraction && instruction.Id == AgesInteractionId.RemoteMakuCutscene &&
                RemoteMakuFactory is not null) return 0;
            if (instruction.IsInteraction && instruction is { Id: AgesInteractionId.Miscellaneous1, SubId: 6 } &&
                PostD3Factory is not null) return 0;
            // other main-data interactions have typed construction bindings above.
            return enemies.PlacementOrder(group, room.Id, instruction.Address);
        }
    }

    public IRoomEntity CreateStreamInteraction(NativeObjectInstruction source, OracleRoomData room, EnemyPlacementContext placement) =>
        source.Id == AgesInteractionId.HarpOfAgesSpawner && HarpEvent is not null
            ? HarpEvent.CreateSpawner(room, source) :
        source.Id == AgesInteractionId.RaftwreckCutscene && RaftwreckFactory is not null
            ? RaftwreckFactory(room, source) :
        source is { Id: AgesInteractionId.Miscellaneous1, SubId: 8 } && TokayTheft is not null
            ? TokayTheft.CreateWave(room, source) :
        source.Id == AgesInteractionId.RemoteMakuCutscene && RemoteMakuFactory is not null
            ? RemoteMakuFactory(room, source) :
        source is { Id: AgesInteractionId.Miscellaneous1, SubId: 6 } && PostD3Factory is not null
            ? PostD3Factory(room, source) :
        source is { Id: AgesInteractionId.Miscellaneous1, SubId: 1 } ?
            (NayruIntro ?? throw new InvalidOperationException($"{source.Source}: gathering controller requires the Ages story session."))
                .CreateCrowdController(room, source) :
        source is { Id: AgesInteractionId.PlayNayruMusic, SubId: 0 } ?
            (NayruIntro ?? throw new InvalidOperationException($"{source.Source}: music override requires the Ages story session."))
                .CreateMusicOverride(room, source) :
        source is { Opcode: 1 or 2, Id: InteractionId.Roller, SubId: <= 2 } ? _common.CreateDungeonRoller(source, room) :
        source is { Opcode: 1 or 2, Id: InteractionId.DisappearingPlatform } ? _common.CreateDisappearingPlatform(source) :
        source is { Opcode: 1 or 2, Id: InteractionId.MovingSideScrollPlatform } ?
            new MovingSideScrollPlatformRoomEntity(new(source.X, source.Y),
                Resources.DungeonInteractions.SidePlatform(source.SubId),
                Resources.DungeonVisuals.Visual("moving-side-platform"), _runtimeState, _platformRiding) :
            throw new NotSupportedException($"{source.Source}: Ages INTERAC ${source.Id:x2}:${source.SubId:x2} has no native construction binding.");

    public IEnumerable<IRoomEntity> CreateStaticRoomEntities(int group, OracleRoomData room)=>_common.CreateStaticRoomEntities(room);

    public IRoomEntity CreateStaticObject(StaticObjectRecord source, OracleRoomData room) =>
        _common.CreateStaticObject(source,room);

    private IRoomEntity? CreateSpiritsGraveInteraction(
        DungeonObjectRecord record,
        OracleRoomData room,
        ColoredCubePuzzleState? puzzle,
        EnemyPlacementContext placementContext,
        LightableTorchState? torches)
    {
        switch (record.Kind)
        {
            case DungeonObjectKind.EnemySmallKey:
                return CreateEnemySmallKeyReward(CreateFallingSmallKeyRequest(record));
            case DungeonObjectKind.BraceletReward:
            case DungeonObjectKind.BossReward:
            case DungeonObjectKind.MinibossReward:
                return CreateDungeonReward(record, room);
            case DungeonObjectKind.MovingPlatform:
                return _common.CreateMovingPlatform(record.Position, record.SubId,
                    rooms?.GetDungeonIndex(record.Group, record.Room) ?? -1);
            case DungeonObjectKind.SpawnMovingPlatform:
                return new SpiritsGraveMovingPlatformSpawner(
                    owner.TriggerIsActive,
                    owner.OnSoundRequested,
                    Resources.SpiritsGrave.Constant("moving-platform-spawn-wait"),
                    _runtimeState, owner.IsScriptTextActive,
                    owner.TryCreatePuzzlePuff, owner.TryCreateMovingPlatform);
            case DungeonObjectKind.TorchStairs:
                return CreateDungeonReward(record, room, torches: torches ??
                    throw new InvalidOperationException($"{record.Source}: torch script requires its room torch state."));
            case DungeonObjectKind.ColoredCube:
            case DungeonObjectKind.CubeFlame:
            case DungeonObjectKind.CubeLightSensor:
            case DungeonObjectKind.CubeTriggerSensor:
                return CreateColoredCubeInteraction(record, room, puzzle);
            case DungeonObjectKind.GiantGhini:
                var giantGhini = new GiantGhiniBoss
                {
                    Name = "GiantGhini",
                    ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex
                };
                giantGhini.Initialize(
                    Resources.DungeonBosses.Enemy(AgesEnemyId.GiantGhini), room, record.Position, _random,
                    owner.OnSoundRequested, owner.BossShuttersClosed,
                    owner, owner.ToScreen, owner.InitializeBossRoom);
                return new GiantGhiniBossRoomEntity(
                    giantGhini);
            case DungeonObjectKind.PumpkinHead:
                ImportedEnemyDefinition pumpkin = Resources.DungeonBosses.Enemy(AgesEnemyId.PumpkinHead);
                var pumpkinSource = new EnemyCombatSourceDescriptor(AssetRoot, pumpkin.Id, 0,
                    ObjectCollisionDatabase.For(AssetRoot).EnemyMode(pumpkin.Id), 0, 0, record.Source);
                return new MultipartBossSpawner(owner, pumpkinSource, 3, parentEnabled =>
                {
                    var boss = new PumpkinHeadBoss(pumpkin, room, record.Position, _random, owner.OnSoundRequested,
                        () => -Mathf.FloorToInt(owner.ToScreen(Vector2.Zero).Y), owner.BeginScreenShake,
                        owner.DisableLinkCollisionsAndMenu, () => owner.OnRoomMusicRequested(record.Group, record.Room),
                        Resources.DungeonBosses.Constant("pumpkin-body-palette"),
                        Resources.DungeonBosses.Constant("pumpkin-ghost-palette"), _runtimeState, owner.TryCreateQueuedPart);
                    // The original spawner allocates the body and head through
                    // ecom_spawnUncountedEnemyWithSubid01, but transfers its
                    // complete live enabled byte to the ghost before deletion.
                    owner.TryAllocateEnemy(_ => new PumpkinHeadBossRoomEntity(boss, pumpkin.DamageQuarters,
                        pumpkinSource with { SubId = 1 }), nativeEnabled: 1);
                    for (int subId = 2; subId <= 3; subId++)
                        owner.TryAllocateEnemy(_ => new PumpkinHeadFollowerRoomEntity(boss, pumpkinSource with
                        { SubId = subId, CollisionMode = subId == 2 ? 0x5e : 0x5d, ObjectFlags = EnemyCombatSourceDescriptor.Uncounted },
                        owner, room, new BossBraceletData(AssetRoot)), nativeEnabled: subId == 2 ? parentEnabled : (byte)1);
                }, ready: owner.BossShuttersClosed, nativePosition: record.Position) { Position = record.Position };
            case DungeonObjectKind.Essence:
                return new DungeonEssence(
                    owner, record,
                    Resources.DungeonVisuals.Visual("eternal-spirit"),
                    Resources.DungeonVisuals.Visual("essence-pedestal"),
                    Resources.DungeonVisuals.Visual("essence-glow"),
                    Resources.DungeonVisuals.Visual("energy-bead"),
                    room,
                    _saveData?.HasRoomFlag(
                        record.Group, record.Room, OracleSaveData.RoomFlagItem) == true,
                    _animationTick,
                    owner.OnDungeonEssenceTriggered,
                    new DungeonEssenceDefinition(
                        0,
                        Resources.SpiritsGrave.EssenceMessage,
                        new Warp(
                            4, 0x11, -1, 0, 0, 0,
                            0x8d, 0x26, 0, WarpDestinationTransition.SetRespawn)));
            default:
                throw new ArgumentOutOfRangeException(
                    nameof(record), record, "Unsupported Spirit's Grave object.");
        }
    }

    private IRoomEntity CreateColoredCubeInteraction(
        DungeonObjectRecord record,
        OracleRoomData room,
        ColoredCubePuzzleState? puzzle)
    {
        // INTERAC_COLORED_CUBE and its sensors share their source dispatch across dungeons.
        switch (record.Kind)
        {
            case DungeonObjectKind.ColoredCube:
                return new ColoredCubeRoomEntity(
                    record, Resources.DungeonVisuals.Visual("colored-cube"), room,
                    Resources.DungeonInteractions,
                    RequireColoredCubePuzzle(puzzle, record),
                    Resources.DungeonVisuals.CubePalettes,
                    owner.OnSoundRequested, owner.OnRoomTileChanged, _animationTick);
            case DungeonObjectKind.CubeFlame:
                return new ColoredCubeFlameRoomEntity(
                    record, Resources.DungeonVisuals.Visual("cube-flame"),
                    RequireColoredCubePuzzle(puzzle, record), owner.RuntimeState);
            case DungeonObjectKind.CubeLightSensor:
            case DungeonObjectKind.CubeTriggerSensor:
                return new ColoredCubeSensorRoomEntity(
                    record, room, RequireColoredCubePuzzle(puzzle, record),
                    owner.SetTrigger, owner.OnSoundRequested);
            default:
                throw new ArgumentOutOfRangeException(nameof(record), record,
                    "Unsupported colored-cube interaction.");
        }
    }

    private ToggleFloorRoomEntity CreateToggleFloor(OracleRoomData room) => new(room,Resources.DungeonInteractions,
        () => _runtimeState.ReadWramByte(AgesWramAddress.wActiveTilePos),owner.TryCreateFloorToggleTile,
        () => owner.Entities<ToggleFloorTileRoomEntity>().Count,owner.IsOutgoingEntity,owner.OnRoomTileChanged,_animationTick);

    private DungeonSignalScriptRoomEntity CreateDungeonSignalScript(DungeonObjectRecord record)
    {
        if (rooms is null || _saveData is null) throw new InvalidOperationException($"{record.Source}: dungeon signal script requires active room/save owners.");
        var profile=Resources.SignalScripts.Profile(rooms.World.GetDungeonIndex(record.Group,record.Room),record);
        return new(record,profile,_runtimeState,() => owner.ActiveTriggers,owner.SetTrigger,
            () => owner.ActiveRoomHasFlag(_saveData,(byte)profile.OutputMask),
            () => _saveData.SetRoomFlag(owner.ActiveRoom.Group,owner.ActiveRoom.Id,(byte)profile.OutputMask),
            owner.IsScriptTextActive,owner.TryCreateBridgeSpawner,owner.OnSoundRequested)
            { Name=$"DungeonSignalScript_{record.SubId:x2}",Visible=false };
    }

    private DungeonTileScriptRoomEntity CreateDungeonTileScript(DungeonObjectRecord record, LightableTorchState? torches)
    {
        if (rooms is null || _saveData is null) throw new InvalidOperationException($"{record.Source}: tile script requires room/save owners.");
        var profile = rooms.World.GetDungeonIndex(record.Group, record.Room) is 9 or 10 or 11 && record.SubId == 3
            ? new DungeonTileScriptProfile(DungeonTileScriptKind.NorthEnemyStairs, 0,
                (byte)Resources.HerosCave.Constant("north-stairs"), OracleSaveData.RoomFlagItem, 0,
                "scripts/ages/dungeonScripts.s:herosCaveScript_spawnNorthStairsWhenEnemiesKilled")
            : Resources.AncientTomb.Script(record.SubId);
        return new(record, profile, _runtimeState, () => owner.ActiveTriggers, () => torches?.LitCount ?? 0,
            () => owner.RoomEnemyCount, () => owner.ActiveRoomHasFlag(_saveData, profile.Flag),
            () => _saveData.SetRoomFlag(owner.ActiveRoom.Group, owner.ActiveRoom.Id, profile.Flag),
            owner.IsScriptTextActive, tile => {
                byte position = (byte)(((int)record.Position.Y & 0xf0) | ((int)record.Position.X >> 4));
                if (rooms.TrySetTile(position, tile)) owner.OnRoomTileChanged();
            }, owner.OnNativeSoundRequested, owner.TryCreatePuzzlePuff, owner.OnWallRetractionTriggered);
    }

    private SharedDungeonScriptRoomEntity CreateSharedDungeonScript(DungeonObjectRecord record, LightableTorchState? torches)
    {
        if (rooms is null || _saveData is null) throw new InvalidOperationException($"{record.Source}: dungeon script requires room/save owners.");
        return new(record, Resources.SharedInteractions.Script(rooms.World.GetDungeonIndex(record.Group, record.Room), record.SubId),
            _runtimeState, owner.IsScriptTextActive, () => torches?.LitCount ?? 0, () => owner.RoomEnemyCount,
            flag => owner.ActiveRoomHasFlag(_saveData, (byte)flag),
            flag => _saveData.SetRoomFlag(owner.ActiveRoom.Group, owner.ActiveRoom.Id, (byte)flag),
            owner.OnNativeSoundRequested, handler => {
                switch (handler)
                {
                    case "SpawnSmallKey": owner.TryCreateGroundTreasure(CreateFallingSmallKeyRequest(record)); break;
                    case "SpawnRupees":
                    case "SpawnFeather":
                        // Both spawnitem commands select a native treasure table row.
                        // The imported flags distinguish the rupee's no-hold grant from the feather's two-hand pose.
                        owner.TryCreateGroundTreasure(GroundTreasureGrantRequest.FromNativeObject(owner.ActiveRoom,
                            record.Order, record.Y, record.X, _treasures.GetObject(handler == "SpawnRupees"
                                ? "TREASURE_OBJECT_RUPEES_0c" : "TREASURE_OBJECT_FEATHER_00"), record.Source));
                        break;
                    case "CreatePuff": owner.TryCreatePuzzlePuff(record.Position); break;
                    case "SetStairs": case "SetChest":
                        byte position = (byte)((record.Y & 0xf0) | (record.X >> 4));
                        if (rooms.TrySetTile(position, handler == "SetStairs" ? (byte)0x45 : (byte)0xf1)) owner.OnRoomTileChanged();
                        break;
                    default: throw new InvalidOperationException($"{record.Source}: unsupported dungeon script handler '{handler}'.");
                }
            });
    }

    private Color[] LoadLinkStatuePalette(OracleRoomData room)
    {
        var colors = new Color[1, 4];
        for (int shade = 0; shade < 4; shade++)
            colors[0, shade] = (room.TilesetFlags & (int)TilesetFlags.Past) == 0
                ? Resources.SharedInteractions.PresentStatuePalette[0, shade] : Resources.MakuSproutRoom.StatuePalette[shade];
        owner.LoadNativeObjectPaletteSlots(6, colors);
        return owner.NativeObjectPalettes![6];
    }

    private IRoomEntity CreateSharedDecoration(DungeonObjectRecord record, OracleRoomData room)
    {
        if (_saveData is null) throw new InvalidOperationException($"{record.Source}: native decoration requires save state.");
        return record.Kind switch {
            DungeonObjectKind.LinkStatue => new MakuLinkStatueRoomEntity(NpcCharacter.CreateFromRecord(
                Resources.MakuSproutRoom.Record.CreateStatueNpcRecord() with {
                    Group = record.Group, Room = record.Room, X = record.X, Y = record.Y }, AgesGameContent.AssetRoot),
                Resources.MakuSproutRoom, room, _saveData, _animationTick, () => LoadLinkStatuePalette(room)),
            DungeonObjectKind.MoblinFlag => _common.CreateMoblinFlag(record.Position, record.SubId,
                ObjectDrawPriority.FixedLowPriorityZIndex, () => _saveData.HasGlobalFlag(AgesGlobalFlag.MoblinsKeepDestroyed)),
            DungeonObjectKind.PortalDecoration => new MakuPortalDecorationRoomEntity(record, room,
                () => owner.TryCreatePortalDecoration(record)),
            DungeonObjectKind.SavedMonkeys => CreateSavedMonkey(record),
            DungeonObjectKind.FaroreMemory => new FaroreMemoryRoomEntity(new FaroreMemoryDatabase(AssetRoot).CreateActor(record), _saveData),
            _ => throw new InvalidOperationException($"{record.Source}: unsupported native decoration ${record.Id:x2}:${record.SubId:x2}.")
        };
    }

    internal DecorationRoomEntity CreatePortalDecoration(DungeonObjectRecord producer) =>
        new(producer with { Id = AgesInteractionId.Decoration, SubId = 0, Kind = DungeonObjectKind.Decoration },
            Resources.FinalDungeonEntry.Decoration);

    public IEnumerable<IRoomEntity> CreateRoomLoadEntities(int group, OracleRoomData room, EnemyPlacementContext placement)
    {
        if (Resources.SharedInteractions.TryGetGashaReward(group, room.Id, out var record) && owner.InteractionSlotAvailable)
            yield return new MakuGashaRewardRoomEntity(record, _saveData!, _inventory!, request => owner.TryCreateGroundTreasure(request));
        foreach (var controller in _common.CreateMinecartShutterControllers(room, placement))
            yield return controller;
    }
    internal MonkeyRoomEntity CreateSavedMonkey(DungeonObjectRecord record) => new(record, Resources.Monkeys, owner, _saveData!);

    private DungeonRoomFlagMirrorRoomEntity CreateRoomFlagMirror(DungeonObjectRecord record)
    {
        var profile = Resources.RoomFlagMirrors.Profile(record);
        if (_saveData is null) throw new InvalidOperationException($"{profile.Source}: room-flag mirror requires live save bytes.");
        return new(record,owner.IsOutgoingEntity,() => owner.ActiveRoomHasFlag(_saveData,profile.Flag),
            () => _saveData.SetRoomFlag(owner.ActiveRoom.Group,profile.TargetRoom,profile.Flag));
    }

    private MermaidTorchOrderRoomEntity CreateMermaidTorchOrder(DungeonObjectRecord record,OracleRoomData room,LightableTorchState state)
    {
        if (_saveData is null || rooms is null) throw new InvalidOperationException($"{record.Source}: torch order requires live room/save owners.");
        return new(Resources.MermaidTorchOrder,room,() => owner.ActiveRoomHasFlag(_saveData,0x80),
            () => owner.RecreateLightableTorches(state),(position,tile) => {
                if (rooms.TrySetTile(position,tile)) owner.OnRoomTileChanged();
            },owner.OnSoundRequested,() => {
                // FF~(DISABLE_ITEMS|DISABLE_ALL_BUT_INTERACTIONS) = $6f.
                _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects,0x6f);
                _runtimeState.SetWramByte(AgesWramAddress.wMenuDisabled,0x6f);
                _saveData.SetRoomFlag(owner.ActiveRoom.Group,0x25,0x40);
                owner.OnWallRetractionTriggered();
            });
    }

    internal MermaidChangingFloorWorkerRoomEntity CreateMermaidChangingFloorWorker(int subid) => new(
        subid,Resources.MermaidChangingFloor.Worker(subid),_runtimeState,(position,tile) =>
        {
            if (rooms is null) throw new InvalidOperationException($"INTERAC$90:${subid:x2}: floor worker requires the active room session.");
            if (rooms.TrySetTile(position,tile)) owner.OnRoomTileChanged();
        });

    private FloorColorChangerRoomEntity CreateFloorColorChanger(DungeonObjectRecord record) => new(record,
        () => owner.ActiveRoom,Resources.DungeonInteractions,owner.TryCreateFloorColorWorker,
        () => owner.Entities<FloorColorWorkerRoomEntity>().Count);

    internal FloorColorWorkerRoomEntity CreateFloorColorWorker(Vector2 position,byte tile) => new(position,tile,
        Resources.DungeonInteractions,() => owner.ActiveRoom,(packed,replacement) =>
        {
            if (rooms is null) throw new InvalidOperationException("INTERAC $22:$01 lost its active room session.");
            bool accepted = rooms.TrySetTile(packed,replacement);
            if (accepted) owner.OnRoomTileChanged();
            return accepted;
        },_random,_runtimeState);

    internal ToggleFloorTileRoomEntity CreateFloorToggleTile(byte position,byte takeoff) => new(position,takeoff,
        Resources.DungeonInteractions.Constant("red-toggle-floor"),() => owner.ActiveRoom,(packed,tile) =>
        {
            if (rooms is null) throw new InvalidOperationException("INTERAC$15:$01 setTile requires its active room session.");
            bool written = rooms.TrySetTile(packed,tile);
            if (written) owner.OnRoomTileChanged();
            return written;
        },owner.OnSoundRequested);

    private IRoomEntity? CreateWingDungeonInteraction(
        DungeonObjectRecord record,
        OracleRoomData room,
        ColoredCubePuzzleState? puzzle,
        EnemyPlacementContext placementContext)
    {
        if (record.Kind is DungeonObjectKind.FloorPatternKey or DungeonObjectKind.ColoredBlockKey or DungeonObjectKind.ToggleFloor or DungeonObjectKind.FloorColorChanger && !owner.InteractionSlotAvailable)
            return null;
        if (record.Kind is DungeonObjectKind.CubeSwitchSensor or DungeonObjectKind.RedFloorTrigger or DungeonObjectKind.FloorSwitchBit or
            DungeonObjectKind.CubeColorSource or DungeonObjectKind.RedFlameTrigger or DungeonObjectKind.MinecartGate && !owner.InteractionSlotAvailable) return null;
        switch (record.Kind)
        {
            case DungeonObjectKind.RupeeReward:
            case DungeonObjectKind.FeatherReward:
                return CreateSharedDungeonScript(record, null);
            case DungeonObjectKind.FloorPatternKey:
            case DungeonObjectKind.ColoredBlockKey:
                return new DungeonPatternKeyRoomEntity(
                    record,
                    () => owner.ActiveRoom,
                    Resources.DungeonInteractions.Constant(
                        record.Kind == DungeonObjectKind.FloorPatternKey
                            ? "red-toggle-floor"
                            : "red-pushable-block"),
                    [
                        Resources.WingDungeon.Pattern(record.Kind, 0),
                        Resources.WingDungeon.Pattern(record.Kind, 1),
                        Resources.WingDungeon.Pattern(record.Kind, 2)
                    ],
                    CreateFallingSmallKeyRequest(record),
                    () => owner.ActiveRoomHasFlag(_saveData,OracleSaveData.RoomFlagItem), owner.TryCreateGroundTreasure, owner.IsOutgoingEntity);
            case DungeonObjectKind.ToggleFloor:
                return CreateToggleFloor(room);
            case DungeonObjectKind.ColoredCube:
            case DungeonObjectKind.CubeFlame:
            case DungeonObjectKind.CubeLightSensor:
                return CreateColoredCubeInteraction(record, room, puzzle);
            case DungeonObjectKind.CubeSwitchSensor:
            case DungeonObjectKind.RedFloorTrigger:
            case DungeonObjectKind.FloorSwitchBit:
            case DungeonObjectKind.CubeColorSource:
            case DungeonObjectKind.RedFlameTrigger:
                return new DungeonStateController(
                    record, () => owner.ActiveRoom, Resources.DungeonInteractions,
                    puzzle ?? CreateColoredCubePuzzleState(),
                    _runtimeState, owner.SetTrigger);
            case DungeonObjectKind.SwitchTileToggler:
                return CreateSwitchTileToggler(record,room);
            case DungeonObjectKind.MinecartGate:
                return new MinecartGateRoomEntity(
                    record, () => owner.ActiveRoom, _runtimeState,
                    Resources.DungeonVisuals.Visual("minecart-gate"), owner.OnSoundRequested,
                    owner.OnRoomTileChanged, _animationTick);
            case DungeonObjectKind.EnemySmallKey:
                return CreateEnemySmallKeyReward(CreateFallingSmallKeyRequest(record));
            case DungeonObjectKind.MinibossReward:
                return CreateDungeonReward(record, room);
            case DungeonObjectKind.FloorColorChanger:
                return CreateFloorColorChanger(record);
            case DungeonObjectKind.CircularSidePlatform:
                return new CircularSideScrollPlatformRoomEntity(
                    record,
                    Resources.DungeonVisuals.Visual("circular-side-platform"),
                    Resources.DungeonInteractions.CircularSidePlatform(record.SubId), _runtimeState, _platformRiding);
            case DungeonObjectKind.HeadThwomp:
                ImportedEnemyDefinition headThwomp =
                    Resources.DungeonBosses.Enemy(AgesEnemyId.HeadThwomp);
                var headThwompBoss = new HeadThwompBoss();
                headThwompBoss.Initialize(
                    headThwomp,
                    room,
                    record.Position,
                    _random,
                    Resources.DungeonBosses.HeadThwompPalettes,
                    owner.OnSoundRequested,
                    owner.BeginScreenShake,
                    owner.DisableLinkCollisionsAndMenu,
                    () => owner.OnRoomMusicRequested(record.Group, record.Room),
                    _animationTick,owner.InitializeBossRoom);
                return new HeadThwompBossRoomEntity(
                    headThwompBoss);
            case DungeonObjectKind.Swoop:
                ImportedEnemyDefinition swoopRecord =
                    Resources.DungeonBosses.Enemy(AgesEnemyId.Swoop);
                var swoop = new SwoopBoss();
                swoop.Initialize(
                    swoopRecord,
                    room,
                    record.Position,
                    _random,
                    owner.OnSoundRequested,
                    owner.BossShuttersClosed,
                    () => -Mathf.FloorToInt(owner.ToScreen(Vector2.Zero).Y),
                    owner.BeginScreenShake,
                    owner.LockNativeMinibossIntro,
                    owner.ReleaseNativeMinibossIntro,
                    owner,
                    owner.OnRoomEntityDialogueRequested,
                    owner.IsTextActive,
                    _animationTick,
                    Resources.WingDungeon.SwoopMessage);
                return new SwoopBossRoomEntity(
                    swoop);
            case DungeonObjectKind.BossReward:
                return CreateDungeonReward(record, room, wingBoss: true);
            case DungeonObjectKind.Essence:
                return new DungeonEssence(
                    owner, record,
                    Resources.DungeonVisuals.Visual("ancient-wood"),
                    Resources.DungeonVisuals.Visual("essence-pedestal"),
                    Resources.DungeonVisuals.Visual("essence-glow"),
                    Resources.DungeonVisuals.Visual("energy-bead"),
                    room,
                    _saveData?.HasRoomFlag(
                        record.Group,
                        record.Room,
                        OracleSaveData.RoomFlagItem) == true,
                    _animationTick,
                    owner.OnDungeonEssenceTriggered,
                    new DungeonEssenceDefinition(
                        1,
                        Resources.WingDungeon.EssenceMessage,
                        new Warp(
                            4, 0x38, -1, 0, 0, 1,
                            0x83, 0x25, 0, WarpDestinationTransition.SetRespawn)));
            default:
                throw new ArgumentOutOfRangeException(
                    nameof(record), record, "Unsupported Wing Dungeon object.");
        }
    }

    private IRoomEntity CreateMoonlitGrottoInteraction(
        DungeonObjectRecord record,
        OracleRoomData room,
        EnemyPlacementContext placementContext)
    {
        switch (record.Kind)
        {
            case DungeonObjectKind.Essence:
                return new DungeonEssence(
                    owner, record,
                    Resources.DungeonVisuals.Visual("echoing-howl"),
                    Resources.DungeonVisuals.Visual("essence-pedestal"),
                    Resources.DungeonVisuals.Visual("essence-glow"),
                    Resources.DungeonVisuals.Visual("energy-bead"),
                    room,
                    _saveData?.HasRoomFlag(
                        record.Group,
                        record.Room,
                        OracleSaveData.RoomFlagItem) == true,
                    _animationTick,
                    owner.OnDungeonEssenceTriggered,
                    new DungeonEssenceDefinition(
                        2,
                        Resources.MoonlitGrotto.EssenceMessage,
                        new Warp(
                            4, 0x49, -1, 0, 0, 0,
                            0xba, 0x55, 0, WarpDestinationTransition.SetRespawn)));
            case DungeonObjectKind.BossReward:
            case DungeonObjectKind.MinibossReward:
                return CreateDungeonReward(record, room);
            case DungeonObjectKind.Subterror:
                ImportedEnemyDefinition definition =
                    Resources.DungeonBosses.Enemy(AgesEnemyId.Subterror);
                var subterror = new SubterrorBoss();
                subterror.Initialize(
                    definition,
                    room,
                    record.Position,
                    _random,
                    owner.OnSoundRequested,
                    owner.BossShuttersClosed,
                    owner.LockNativeMinibossIntro,
                    owner.ReleaseNativeMinibossIntro,
                    owner,
                    owner.OnRoomEntityDialogueRequested,
                    owner.IsTextActive,
                    _animationTick,
                    Resources.MoonlitGrotto.SubterrorMessage,
                    () => owner.InitializeBossRoomWithExtraGraphics((byte)definition.Id));
                return new SubterrorBossRoomEntity(
                    subterror, owner);
            case DungeonObjectKind.ShadowHag:
                ImportedEnemyDefinition shadowHagDefinition =
                    Resources.DungeonBosses.Enemy(AgesEnemyId.ShadowHag);
                var shadowHag = new ShadowHagBoss();
                shadowHag.Initialize(
                    shadowHagDefinition,
                    room,
                    record.Position,
                    _random,
                    owner.OnSoundRequested,
                    owner.BossShuttersClosed,
                    owner.DisableLinkCollisionsAndMenu,
                    owner.EnableLinkCollisionsAndMenu,
                    owner.OnRoomEntityDialogueRequested,
                    owner.IsTextActive,
                    Resources.MoonlitGrotto.ShadowHagMessage,
                    () => owner.InitializeBossRoomWithExtraGraphics((byte)shadowHagDefinition.Id));
                return new ShadowHagBossRoomEntity(
                    shadowHag, owner);
            default:
                throw new ArgumentOutOfRangeException(
                    nameof(record),
                    record,
                    "Unsupported Moonlit Grotto native object.");
        }
    }

    private GroundTreasureGrantRequest CreateFallingSmallKeyRequest(
        DungeonObjectRecord record) =>
        CommonRoomEntityFactory.FallingSmallKey(record);

    private GroundTreasureGrantRequest CreateFallingSmallKeyRequest(
        DungeonMechanicDatabaseRecord record,
        string source) => CreateFallingSmallKeyRequest(
            record.Group,
            record.Room,
            record.Order,
            record.PackedPosition,
            record.Parameter,
            source);

    private GroundTreasureGrantRequest CreateFallingSmallKeyRequest(
        int group,
        int room,
        int order,
        int y,
        int x,
        string source) =>
        CommonRoomEntityFactory.FallingSmallKey(new(group,room,order,DungeonObjectKind.EnemySmallKey,
            InteractionId.DungeonStuff,1,y,x,DungeonObjectCondition.ItemClear,source));

    private IRoomEntity CreateArmosWarrior(DungeonObjectRecord record, OracleRoomData room, EnemyPlacementContext placementContext)
    {
        var actor = new ArmosWarriorActor();
        actor.Initialize(Resources.DungeonBosses.Enemy(AgesEnemyId.ArmosWarrior), new ArmosWarriorEnvironment(room, Resources.ArmosWarrior, Resources.DungeonBosses,
            _random, owner.BossShuttersClosed, () => owner.PartSlotAvailable, owner.CanAllocateEnemies,
            () => -(int)owner.ToScreen(Vector2.Zero).Y, owner.OnSoundRequested, owner.BeginScreenShake,
            owner.DisableLinkCollisionsAndMenu, owner.ReleaseNativeMinibossIntro,
            () => owner.OnRoomMusicRequested(record.Group, record.Room), owner.OnRoomEntityDialogueRequested, owner.InitializeBossRoom,
            owner.LockNativeMinibossIntro, owner.EnemySlots.ReadPublishedEnabled), record.Position);
        return new ArmosWarriorRoomEntity(actor);
    }

    private IRoomEntity CreateBlueStalfos(DungeonObjectRecord record, OracleRoomData room, int killableIndex)
    {
        BlueStalfosEnvironment? world = null;
        world = new(room, _random, owner.InitializeBossRoom,
            () => { owner.SetNativeActiveMusic(SoundId.MusMiniboss); owner.OnNativeSoundRequested(SoundId.MusMiniboss); },
            () => owner.CanAllocateVireBats(3), (parent, subid, counted) =>
                owner.TryAllocateEnemy(_ => {
                    var child = new BlueStalfosCharacter { Name = $"BlueStalfos_{subid:x2}" };
                    child.Initialize(Resources.DungeonBosses.Enemy(AgesEnemyId.BlueStalfos, subid), parent.Position, world!,
                        subid == 1 ? -1 : parent.Slot, parent.ZFixed);
                    return new BlueStalfosRoomEntity(child, world!, counted, killableIndex);
                })?.Node as BlueStalfosCharacter,
            slot => owner.EnemySlots.Resolve(slot)?.Node as BlueStalfosCharacter,
            parent => owner.TryCreatePart(new BossShadowSpawn(parent, () => parent.ZFixed >> 8,
                () => !parent.IsDead, 1, 11)),
            (position, z) => owner.TryCreateVirePuff(position, z, 2), owner.InteractionAnimationParameter,
            parent => owner.TryCreatePart(new BlueStalfosProjectileSpawn(parent.Position, parent.ZFixed, parent.Slot, parent.Angle)),
            owner.DisableLinkCollisionsAndMenu,
            parent => owner.TryCreatePart(new BossDeathExplosionSpawn(parent.Position, AgesEnemyId.BlueStalfos, parent.ZFixed >> 8)),
            () => owner.OnRoomMusicRequested(record.Group, record.Room), owner.OnNativeSoundRequested);
        var actor = new BlueStalfosCharacter { Name = "BlueStalfos_Spawner" };
        actor.Initialize(Resources.DungeonBosses.Enemy(AgesEnemyId.BlueStalfos, 0), record.Position, world);
        return new BlueStalfosRoomEntity(actor, world, true, killableIndex);
    }

    private IRoomEntity CreateRamrock(DungeonObjectRecord record, OracleRoomData room, int killableIndex)
    {
        RamrockEnvironment? world = null;
        world = new(room, _runtimeState, _random, () => {
            owner.SetNativeObjectPalette(RamrockProfile.Shared.Palette(0x83));
            owner.InitializeBossRoom();
        }, () => {
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects, 0); _runtimeState.SetWramByte(AgesWramAddress.wMenuDisabled, 0);
            owner.SetNativeActiveMusic(SoundId.MusBoss); owner.OnNativeSoundRequested(SoundId.MusBoss);
        }, () => owner.BossEntrySignal != 0,
        (parent, subid) => owner.TryAllocateEnemy(_ => {
            var hand = new RamrockCharacter { Name = $"RamrockHand_{subid:x2}" };
            hand.Initialize(Resources.DungeonBosses.Enemy(AgesEnemyId.RamrockArms, subid), Vector2.Zero, world!, parent.Slot);
            return new RamrockRoomEntity(hand, world!, 0);
        })?.Node as RamrockCharacter,
        slot => owner.EnemySlots.Resolve(slot)?.Node as RamrockCharacter,
        id => owner.SetNativeObjectPalette(RamrockProfile.Shared.Palette(id)),
        parent => owner.TryCreatePart(new BossShadowSpawn(parent, () => parent.ZFixed >> 8, () => !parent.IsDead, 0, 12)),
        (position, z) => owner.TryCreateVirePuff(position, z, 0), owner.TryCreatePart,
        () => owner.EntityAdapters<BombRoomEntity>().Where(b => !b.Finished).OrderBy(owner.DynamicItemSlotOf).Select(b => b.Bomb).ToArray(),
        owner.ToScreen,
        owner.DisableLinkCollisionsAndMenu,
        parent => owner.TryCreatePart(new BossDeathExplosionSpawn(parent.Position, AgesEnemyId.Ramrock, parent.ZFixed >> 8)),
        owner.OnNativeSoundRequested);
        var actor = new RamrockCharacter { Name = "Ramrock_07" };
        actor.Initialize(Resources.DungeonBosses.Enemy(AgesEnemyId.Ramrock), record.Position, world);
        return new RamrockRoomEntity(actor, world, killableIndex);
    }

    private RamrockPart? AllocateRamrockPart(RamrockPartSpawn spawn)
    {
        if (!owner.TryCreatePart(spawn)) return null;
        return owner.Entities<RamrockPart>().Last(part => part.Id == spawn.Id && part.State == 0);
    }

    private IRoomEntity CreateRamrockPart(RamrockPartSpawn spawn)
    {
        RamrockEnvironment world = spawn.ParentIsPart
            ? (owner.PartSlots.Resolve(spawn.ParentSlot)?.Node as RamrockPart)?.World ?? throw new NotSupportedException("Ramrock part references a deleted/reused part parent.")
            : (owner.EnemySlots.Resolve(spawn.ParentSlot)?.Node as RamrockCharacter)?.World ?? throw new NotSupportedException("Ramrock part references a deleted/reused enemy parent.");
        return new RamrockPart(spawn, world, slot => {
            var entity = owner.PartSlots.Resolve(slot);
            if (entity is not null && entity.Node is not RamrockPart)
                throw new NotSupportedException($"Ramrock references reused PART slot${slot:x2} ({entity.GetType().Name}).");
            return entity?.Node as RamrockPart;
        }, AllocateRamrockPart);
    }

    private IRoomEntity CreateBlueStalfosProjectile(BlueStalfosProjectileSpawn spawn, OracleRoomData room) =>
        new BlueStalfosProjectileRoomEntity(new(spawn, room, _runtimeState, slot => {
            var entity = owner.EnemySlots.Resolve(slot);
            if (entity is not null && entity.Node is not BlueStalfosCharacter)
                throw new NotSupportedException($"PART$3d references reused ENEMY slot${slot:x2} ({entity.GetType().Name}); its native field writes are not represented.");
            return entity?.Node as BlueStalfosCharacter;
        }, () => owner.PartSlots.CanAllocate(6), (parent, angle) => {
            if (!owner.TryCreatePart(new BlueStalfosProjectileSpawn(parent.Position, parent.ZFixed, parent.ParentSlot, angle, 1)))
                throw new InvalidOperationException("PART$3d checked six-child allocation failed.");
        }, owner.OnNativeSoundRequested));

    private IRoomEntity CreateSmasher(DungeonObjectRecord record, OracleRoomData room, EnemyPlacementContext placementContext)
    {
        SmasherRoomEnvironment? environment = null;
        environment = new SmasherRoomEnvironment(
            _ => (owner.TryAllocateEnemy(slot =>
            {
                var child = new SmasherCharacter { Name = "Smasher_74_Parent" };
                child.InitializePending(enemies.ImportedEnemy(AgesEnemyId.Smasher,1),room,Vector2.Zero,_random,slot);
                return new SmasherRoomEntity(child,environment!,false);
            }) as SmasherRoomEntity)?.Character,
            owner.InitializeBossRoom,
            () => { owner.EnableLinkCollisionsAndMenu(); owner.OnSoundRequested(SoundId.MusMiniboss); },
            () => owner.InteractionSlotAvailable,() => owner.PartSlotAvailable,owner.DisableLinkCollisionsAndMenu,
            () => owner.OnRoomMusicRequested(record.Group,record.Room),owner.OnSoundRequested,0,true,() => owner.FrameCounter,owner.TryCreatePuzzlePuff);
        var ball = new SmasherCharacter { Name = "Smasher_74_Ball" };
        ball.InitializePending(enemies.ImportedEnemy(AgesEnemyId.Smasher,0),room,record.Position,_random,0);
        return new SmasherRoomEntity(ball,environment,true);
    }

    private IRoomEntity CreateVire(DungeonObjectRecord record,OracleRoomData room,Vector2 position)
    {
        VireRoomEnvironment? world = null;
        world = new(
            _ => owner.InitializeBossRoom(),
            () => owner.OnSoundRequested(SoundId.MusMiniboss),owner.DisableLinkCollisionsAndMenu,owner.EnableLinkCollisionsAndMenu,
            () => owner.OnRoomMusicRequested(record.Group,record.Room),owner.OnSoundRequested,
            (id,point) => owner.OnRoomEntityDialogueRequested(id,Resources.VireDialogue.Text(id),point),
            () => _saveData?.IsLinkedGame == true,() => -owner.ToScreen(Vector2.Zero),
            owner.TryCreateVirePuff,owner.InteractionAnimationParameter,owner.TryCreateVireProjectile,
            owner.CanAllocateVireBats,
            (parent,index) => owner.TryAllocateEnemy(slot => {
                var child = new VireCharacter { Name = $"VireBat_{index}" };
                child.Initialize(enemies.ImportedEnemy(EnemyId.Vire,1),room,parent.Position,_random,_runtimeState,world!,parent.Slot,index,parent.ZFixed >> 8);
                return new VireRoomEntity(child,world!);
            }) is not null,
            slot => owner.EnemySlots.Resolve(slot)?.Node as VireCharacter,owner.TryCreatePart);
        var actor = new VireCharacter { Name = "Vire_75_Main" };
        actor.Initialize(enemies.ImportedEnemy(EnemyId.Vire,0),room,position,_random,_runtimeState,world);
        return new VireRoomEntity(actor,world);
    }

    private IRoomEntity CreateAnglerFish(DungeonObjectRecord record,OracleRoomData room,EnemyPlacementContext placementContext)
    {
        AnglerFishEnvironment? world = null;
        void SetLinkMask(int value)
        {
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects,(byte)value);
            _runtimeState.SetWramByte(AgesWramAddress.wMenuDisabled,(byte)value);
        }
        world = new(room,_random,_ => owner.InitializeBossRoom(),parent => (owner.TryAllocateEnemy(_ => {
            var child = new AnglerFishCharacter { Name = "AnglerFish_76_Antenna" };
            child.Initialize(Resources.DungeonBosses.Enemy(AgesEnemyId.AnglerFish,1),Vector2.Zero,world!,false,parent);
            return new AnglerFishRoomEntity(child,world!);
        })?.Node as AnglerFishCharacter),parent => owner.TryAllocateEnemy(_ => {
            var bubble = new AnglerFishCharacter { Name = "AnglerFishBubble_26" };
            bubble.Initialize(Resources.DungeonBosses.Enemy(EnemyId.AnglerFishBubble),Vector2.Zero,world!,false,parent);
            return new AnglerFishRoomEntity(bubble,world!);
        }) is not null,(packed,tile) => {
            if(rooms is null)throw new InvalidOperationException($"{record.Source}: Angler Fish tile writes require the room owner.");
            if(rooms.TrySetTile((byte)packed,(byte)tile))owner.OnRoomTileChanged();
        },() => SetLinkMask(1),() => {
            SetLinkMask(0);owner.SetNativeActiveMusic(SoundId.MusMiniboss);owner.OnNativeSoundRequested(SoundId.MusMiniboss);
        },owner.DisableLinkCollisionsAndMenu,
        point => owner.TryCreatePart(new BossDeathExplosionSpawn(point,AgesEnemyId.AnglerFish)),
        () => owner.OnRoomMusicRequested(record.Group,record.Room),owner.OnNativeSoundRequested,
        point => owner.TryCreatePart(new ItemDropSpawn(ItemDropDatabase.ScentSeeds,point,InvincibilityCounter:0xf0)),
        point => owner.TryCreateCandleExplosion(point)>=0);
        var actor = new AnglerFishCharacter { Name = "AnglerFish_76_Main" };
        actor.Initialize(Resources.DungeonBosses.Enemy(AgesEnemyId.AnglerFish),record.Position,world,true);
        return new AnglerFishRoomEntity(actor,world);
    }

    private IRoomEntity CreatePlasmarine(DungeonObjectRecord record,EnemyPlacementContext placementContext)
    {
        void SetLinkMask(int value)
        {
            _runtimeState.SetWramByte(AgesWramAddress.wDisabledObjects,(byte)value);
            _runtimeState.SetWramByte(AgesWramAddress.wMenuDisabled,(byte)value);
        }
        var world = new PlasmarineEnvironment(_random,() => {
            SetLinkMask(1);owner.InitializeBossRoom();
        },() => {
            SetLinkMask(0);owner.SetNativeActiveMusic(SoundId.MusBoss);owner.OnNativeSoundRequested(SoundId.MusBoss);
        },parent => owner.TryCreatePart(new PlasmarineProjectileSpawn(parent.Position.Floor()+new Vector2(0,-20),parent.CurrentOamFlags-1,parent.Slot)),
        owner.DisableLinkCollisionsAndMenu,point => owner.TryCreatePart(new BossDeathExplosionSpawn(point,AgesEnemyId.Plasmarine)),owner.OnNativeSoundRequested);
        var actor = new PlasmarineCharacter {Name="Plasmarine_7e"};
        actor.Initialize(Resources.DungeonBosses.Enemy(AgesEnemyId.Plasmarine),record.Position,world);
        return new PlasmarineRoomEntity(actor,world);
    }

    private IRoomEntity CreateOctogon(DungeonObjectRecord record,Vector2 position)
    {
        OctogonRoomEnvironment? world = null;
        bool SpawnInteraction(Vector2 point,int id,int parameter,int related)
        {
            if (!owner.InteractionSlotAvailable) return false;
            owner.AddEntity(new OctogonInteractionRoomEntity(point,id,parameter,parameter == 1 ? related : -1,
                _random,_runtimeState,slot => owner.EnemySlots.Resolve(slot)?.Node as OctogonCharacter,SpawnInteraction,
                parameter == 0 ? related : 0));
            return true;
        }
        world = new(_ => owner.InitializeBossRoom(),() => owner.BossEntrySignal,owner.OnNativeSoundRequested,owner.NativeActiveMusicSource,owner.SetNativeActiveMusic,owner.DisableLinkCollisionsAndMenu,
        () => owner.OnRoomMusicRequested(record.Group,record.Room),
        () => { _saveData!.SetRoomFlag(5,0x2d,0x80); _saveData.SetRoomFlag(5,0x36,0x80); },
        parent => {
            int childSlot = -1;
            owner.TryAllocateEnemy(slot => {
                childSlot = slot;
                var shell = new OctogonCharacter { Name = "Octogon_7d_Shell" };
                shell.Initialize(enemies.ImportedEnemy(AgesEnemyId.Octogon,2),Vector2.Zero,_random,_runtimeState,world!,parent.Slot);
                return new OctogonRoomEntity(shell,world!);
            }, nativeEnabled: 1);
            return childSlot;
        },slot => owner.EnemySlots.Resolve(slot)?.Node as OctogonCharacter,owner.TryCreatePart,SpawnInteraction);
        var actor = new OctogonCharacter { Name = $"Octogon_7d_{record.SubId:x2}" };
        actor.Initialize(enemies.ImportedEnemy(AgesEnemyId.Octogon,record.SubId),position,_random,_runtimeState,world);
        return new OctogonRoomEntity(actor,world);
    }

    private static IRoomEntity CreateArmosChild(ArmosWarriorChildSpawn spawn)
    {
        var actor = spawn.Spawner.CreateChild(spawn.SubId);
        return new ArmosWarriorRoomEntity(actor);
    }

    private static IRoomEntity CreateKingMoblinMinion(KingMoblinMinionSpawn spawn)
    {
        var actor = new KingMoblinMinion(); actor.Initialize(spawn.Boss,spawn.SubId);
        return new KingMoblinMinionRoomEntity(actor);
    }
    private static IRoomEntity CreateKingMoblinBomb(KingMoblinBombSpawn spawn)
    {
        var actor = new KingMoblinBomb(); actor.Initialize(spawn.Boss,spawn.Minion);
        return new KingMoblinBombRoomEntity(actor);
    }
    private IRoomEntity CreateForestObject(ForestNativeObjectRecord record, OracleRoomData room) => record.Id == 0x71
        ? new CompanionForestControllerRoomEntity(record, Resources.CompanionForest, Resources.FairiesWoods,
            _saveData!, _runtimeState, () => CompanionForest)
        : new CompanionPresetSpawnerRoomEntity(record.Id, record.SubId, () =>
        {
            if (!owner.SpecialObjectSlotAvailable || _saveData!.HasGlobalFlag(AgesGlobalFlag.GotFlute) ||
                !_saveData.HasGlobalFlag(record.SubId == 4 ? AgesGlobalFlag.CompanionLostInForest : AgesGlobalFlag.SavedCompanionFromForest)) return;
            int id = _saveData!.ReadField("wAnimalCompanion");
            Vector2 position = Resources.CompanionForest.Preset(record.SubId);
            CompanionScripts.SpawnPreset(id, position);
        });

    private IRoomEntity CreateEyesoar(DungeonObjectRecord record, OracleRoomData room, EnemyPlacementContext placementContext)
    {
        var actor = new EyesoarActor();
        actor.Initialize(Resources.DungeonBosses.Enemy(AgesEnemyId.Eyesoar), new EyesoarEnvironment(room, Resources.Eyesoar, Resources.DungeonBosses,
            Resources.DungeonVisuals.Visual("eyesoar-spawn"), _random, owner.BossShuttersClosed, () => owner.PartSlotAvailable,
            owner.CanAllocateEnemies, () => owner.InteractionSlotAvailable, owner.OnSoundRequested, owner.DisableLinkCollisionsAndMenu,
            owner.EnableLinkCollisionsAndMenu, owner.InitializeBossRoom), record.Position);
        return new EyesoarRoomEntity(actor);
    }

    private static bool HasColoredCubeState(
        IReadOnlyList<DungeonObjectRecord> records)
    {
        foreach (DungeonObjectRecord record in records)
        {
            if (record.Kind is DungeonObjectKind.ColoredCube or
                DungeonObjectKind.CubeFlame or
                DungeonObjectKind.CubeLightSensor or
                DungeonObjectKind.CubeFloorSensor or
                DungeonObjectKind.CubeSwitchSensor or
                DungeonObjectKind.CubeColorSource or
                DungeonObjectKind.RedFlameTrigger)
            {
                return true;
            }
        }
        return false;
    }

    private Dictionary<string, IReadOnlyList<CutsceneCommand>>? _rewardPrograms;

    private AgesDungeonScriptRoomEntity CreateDungeonReward(
        DungeonObjectRecord record, OracleRoomData room, bool wingBoss = false, LightableTorchState? torches = null)
    {
        string label = record.Kind switch
        {
            DungeonObjectKind.BraceletReward => "spiritsGraveScript_spawnBracelet",
            DungeonObjectKind.TorchStairs => "spiritsGraveScript_stairsToBraceletRoom",
            DungeonObjectKind.MinibossReward => "dungeonScript_minibossDeath",
            DungeonObjectKind.BossReward when wingBoss => "wingDungeonScript_bossDeath",
            DungeonObjectKind.BossReward => "dungeonScript_bossDeath",
            _ => throw new NotSupportedException($"{record.Source}: unsupported INTERAC $20 reward {record.Kind}.")
        };
        _rewardPrograms ??= CutsceneCommandCatalog.LoadPrograms(AssetRoot + "cutscenes/dungeon_scripts.tsv");
        if (!_rewardPrograms.TryGetValue(label, out var commands))
            throw new InvalidOperationException($"{record.Source}: missing INTERAC $20:${record.SubId:x2} program {label}.");
        return new(owner, record, commands, _common, room, rooms, torches);
    }

    private DungeonEssence CreateLaterDungeonEssence(DungeonObjectRecord record, OracleRoomData room)
    {
        var definition = new[] { Resources.SkullDungeon.Essence, Resources.CrownDungeon.Essence, Resources.MermaidDungeon.Essence, Resources.JabuDungeon.Essence, Resources.AncientTomb.Essence }.Single(definition =>
            definition.ExitWarp.SourceGroup == record.Group && definition.ExitWarp.SourceRoom == record.Room);
        string visual = definition.Index switch
        {
            3 => "burning-flame",
            4 => "sacred-soil",
            5 => "bereft-peak",
            6 => "rolling-sea",
            7 => "falling-star",
            _ => throw new InvalidOperationException($"{record.Source}: missing Essence visual for index${definition.Index:x2}.")
        };
        return new DungeonEssence(owner, record, Resources.DungeonVisuals.Visual(visual),
            Resources.DungeonVisuals.Visual("essence-pedestal"), Resources.DungeonVisuals.Visual("essence-glow"),
            Resources.DungeonVisuals.Visual("energy-bead"), room,
            _saveData?.HasRoomFlag(record.Group,record.Room,OracleSaveData.RoomFlagItem)==true,
            _animationTick,owner.OnDungeonEssenceTriggered,definition);
    }

    private EnemyAttachedKeyRoomEntity CreateEnemyAttachedKey(DungeonObjectRecord record) => new(record,
        Resources.DungeonVisuals.Visual("enemy-attached-key"),
        () => owner.ActiveRoomHasFlag(_saveData!, OracleSaveData.RoomFlagItem),
        () => {
            var enemy = owner.EnemySlots.Resolve(0);
            if (enemy is null) return null;
            if (enemy is not IBombchuTargetRoomEntity target || enemy is not IObjectCollisionHeightRoomEntity height)
                throw new NotSupportedException($"{record.Source}: INTERAC$77 reads reused ENEMY slot$00 ({enemy.GetType().Name}) without a native ID/position/height owner.");
            return new NativeEnemyAttachment(target.BombchuTarget.Id, enemy.Node.Position, height.CollisionZ);
        }, position => owner.TryCreateGroundTreasure(new(record.Group, record.Room, record.Order,
            (byte)(int)position.Y, (byte)(int)position.X, "TREASURE_OBJECT_SMALL_KEY_00", record.Source) {
            SpawnMode = TreasureSpawnMode.Puff, GrabMode = TreasureGrabMode.NoChange,
            SpawnDelayFrames = Resources.DungeonInteractions.Constant("treasure-puff-wait")
        }));

    private EnemySmallKeyRoomEntity CreateEnemySmallKeyReward(GroundTreasureGrantRequest request) =>
        new(owner, request);

    private GroundTreasureGrantRequest CreatePlacedFallingSmallKeyRequest(
        DungeonMechanicDatabaseRecord record)
    {
        int y = (record.PackedPosition >> 4) * OracleRoomData.MetatileSize + 8;
        int x = (record.PackedPosition & 0x0f) * OracleRoomData.MetatileSize + 8;
        return CreateFallingSmallKeyRequest(
            record.Group,
            record.Room,
            record.Order,
            y,
            x,
            $"objects/ages/mainData.s:group{record.Group}Map" +
            $"{record.Room:x2}ObjectData/INTERAC_DUNGEON_STUFF $12:$01");
    }

    private static ColoredCubePuzzleState RequireColoredCubePuzzle(
        ColoredCubePuzzleState? puzzle,
        DungeonObjectRecord record) =>
        puzzle ?? throw new InvalidOperationException(
            $"{record.Source} is missing its shared rotating-cube state binding.");

    private ColoredCubePuzzleState CreateColoredCubePuzzleState() =>
        new(_runtimeState,Resources.DungeonInteractions.Constant("red-pushable-block"));

    private bool DungeonObjectConditionMet(
        DungeonObjectRecord record) => record.Predicate switch
    {
        DungeonObjectCondition.Always => true,
        DungeonObjectCondition.ItemClear =>
            _saveData?.HasRoomFlag(
                record.Group, record.Room, OracleSaveData.RoomFlagItem) != true,
        DungeonObjectCondition.Flag80Clear =>
            _saveData?.HasRoomFlag(
                record.Group, record.Room, OracleSaveData.RoomFlag80) != true,
        _ => throw new ArgumentOutOfRangeException(
            nameof(record), record, "Unknown dungeon-object predicate.")
    };

    private IRoomEntity? CreateDungeonMechanic(
        DungeonMechanicDatabaseRecord record,
        OracleRoomData room,
        int group,
        bool enemyMechanicsSupported,
        EnemyPlacementContext placementContext,
        LightableTorchState? lightableTorchState)
    {
        // these source families are placed INTERACTION records. Test their
        // pool before constructors can write tiles or create linked state.
        if (record.Id is InteractionId.DoorController or AgesInteractionId.TriggerTranslator or InteractionId.CreateObjectAtEachTileIndex && !owner.InteractionSlotAvailable)
            return null;
        if (record.Id == AgesInteractionId.Miscellaneous1 && record.SubId == OverworldSwitchBridge.Nuun)
            return owner.InteractionSlotAvailable ? _common.CreateSwitchBridge(record, room) : null;
        if (record.Id == AgesInteractionId.Miscellaneous2 && record.SubId == 0x12)
        {
            if (!owner.InteractionSlotAvailable) return null;
            return new OrbBridgeControllerRoomEntity(record,
                _saveData ?? throw new InvalidOperationException(
                    $"Room {group:x1}:{room.Id:x2} $dc:$12 requires live save state."),
                _runtimeState, owner.OnSoundRequested, Resources.DungeonMechanics.SolveSound, rooms, owner.TryCreateBridgeSpawner);
        }
        if (record.Id == AgesInteractionId.Miscellaneous2 && record.SubId == 0x0e)
        {
            if (!owner.InteractionSlotAvailable) return null;
            return new AncientTombEntranceRoomEntity(record, room,
                _saveData ?? throw new InvalidOperationException($"Room {group:x1}:{room.Id:x2} $dc:$0e requires live save state."),
                _runtimeState, Resources.DungeonMechanics,
                (position, tile) =>
                {
                    if (rooms is null || !ReferenceEquals(rooms.CurrentRoom, room))
                        throw new InvalidOperationException("miscellaneous2.s:$dc:$0e setTile requires its active room session.");
                    rooms.TrySetTile(position, tile);
                }, owner.TryCreatePuzzlePuff, owner.OnSoundRequested) { Visible = false };
        }
        if (record.Id == AgesInteractionId.Miscellaneous2 && record.SubId is 0x15 or 0x16)
        {
            if (!owner.InteractionSlotAvailable) return null;
            var save = _saveData ?? throw new InvalidOperationException($"Room {group:x1}:{room.Id:x2} $dc:${record.SubId:x2} requires live save state.");
            return new ChestContentsRoomEntity(_runtimeState,
                () => save.HasRoomFlag(rooms?.ActiveGroup ?? group, rooms?.CurrentRoom.Id ?? room.Id, OracleSaveData.RoomFlagItem),
                () => _treasures.GetObject(Resources.ChestContents.Object(record.SubId, save.IsLinkedGame)));
        }
        if (record.Id == AgesInteractionId.Miscellaneous2 && record.SubId is 0x0c or 0x0d)
            return new RidgeBridgeControllerRoomEntity(record,
                _saveData ?? throw new InvalidOperationException($"$dc:${record.SubId:x2} requires live save state."),
                () => owner.ActiveTriggers, () => owner.PartSlotAvailable, owner.OnSoundRequested, Resources.DungeonMechanics);
        if (record.Id == InteractionId.Splash)
        {
            return new DungeonOrbRoomEntity(
                record,
                Resources.DungeonMechanics,
                Resources.DungeonVisuals.Visual("grotto-orb"),
                room,
                _runtimeState,
                _animationTick,
                owner.OnSoundRequested);
        }
        if (record.Id == AgesInteractionId.ExtendableBridge)
        {
            return new ExtendableBridgeRoomEntity(
                record,
                room,
                () => owner.ActiveRoom,
                Resources.DungeonMechanics,
                _runtimeState,
                _animationTick,
                owner.OnRoomTileChanged,
                owner.OnSoundRequested);
        }
        if (record.Id == PartId.RotatableSeedThing)
        {
            // obj_Part skips an allocation failure before any
            // object state or constructor side effects can run.
            if (!owner.PartSlotAvailable) return null;
            return new RotatableSeedThingRoomEntity(
                record,
                Resources.DungeonMechanics,
                Resources.DungeonVisuals.Visual("rotatable-seed-thing"),
                room,
                _runtimeState,
                _animationTick, owner.TryCreateSeedReflectorChild, () => owner.ActiveTriggers);
        }
        if (record.Id == AgesInteractionId.TriggerTranslator && record.SubId == 0x02)
        {
            return new TorchTriggerTranslatorRoomEntity(
                record,
                lightableTorchState ?? throw MissingLightableTorchState(record),
                owner.SetTrigger,owner.IsOutgoingEntity);
        }
        if (record.Id == InteractionId.CreateObjectAtEachTileIndex && record.SubId == 0x08)
        {
            return new LightableTorchScannerRoomEntity(
                record,
                room,
                lightableTorchState ?? throw MissingLightableTorchState(record),
                LightableTorchDatabase.For(AssetRoot),owner.TryCreateLightableTorch);
        }
        if (record.Id == InteractionId.CreateObjectAtEachTileIndex && record.SubId == 0x04)
            return new RespawnableBushScannerRoomEntity(record, room, owner.TryCreatePart);
        if (record.Id == PartId.RespawnableBush)
        {
            if (!owner.PartSlotAvailable) return null;
            return Create(new RespawnableBushSpawn(record.PackedPosition, record.SubId), room);
        }
        if (record.Id == AgesInteractionId.DungeonEvents && record.SubId == 0x09)
        {
            if (!owner.InteractionSlotAvailable) return null;
            return new DungeonTilePatternFallingKeyRoomEntity(
                record,
                Resources.DungeonMechanics.TilePattern(record.Id, record.SubId),
                () => owner.ActiveRoom,
                CreateFallingSmallKeyRequest(
                    record,
                    "dungeon_mechanics.tsv:INTERAC_DUNGEON_EVENTS $21:$09"),
                () => owner.ActiveRoomHasFlag(_saveData,OracleSaveData.RoomFlagItem),owner.TryCreateGroundTreasure);
        }
        if (record.Id == AgesInteractionId.DungeonEvents && record.SubId is 0x0a or 0x0c)
        {
            return new MoonlitGrottoArmosEventRoomEntity(
                record,
                Resources.DungeonMechanics,
                _saveData,
                _runtimeState,
                () => owner.ActiveTriggers,
                record.SubId == 0x0c
                    ? CreateFallingSmallKeyRequest(
                        record.Group,
                        record.Room,
                        record.Order,
                        Resources.DungeonMechanics.MoonlitButtonKeyY,
                        Resources.DungeonMechanics.MoonlitButtonKeyX,
                        "objects/ages/extraData3.s:moonlitGrotto_onArmosSwitchPressed")
                    : null,
                owner.TryCreateInteraction);
        }
        if (record.Id == AgesInteractionId.DungeonEvents && record.SubId == 0x0d)
        {
            if (!owner.InteractionSlotAvailable) return null;
            return new MoonlitGrottoCrystalEventRoomEntity(
                record,
                Resources.DungeonMechanics,
                _saveData,
                _runtimeState,
                owner.OnSoundRequested,
                owner.BeginHorizontalScreenShake,
                owner.SetScreenShakeMagnitude,
                owner.OnRoomEntityDialogueRequested,
                owner.IsTextActive);
        }
        if (record.Id == AgesInteractionId.DungeonEvents && record.SubId == 0x0e)
        {
            if (!owner.InteractionSlotAvailable) return null;
            return new MoonlitGrottoFallingKeyRoomEntity(
                record,
                Resources.DungeonMechanics,
                () => owner.ActiveRoom,
                CreateFallingSmallKeyRequest(
                    record,
                    "dungeon_mechanics.tsv:INTERAC_DUNGEON_EVENTS $21:$0e"),
                () => owner.ActiveRoomHasFlag(_saveData,OracleSaveData.RoomFlagItem),owner.TryCreateGroundTreasure);
        }
        if (record.Id == AgesInteractionId.TriggerTranslator)
        {
            if (!owner.PartSlotAvailable) return null;
            return new MoonlitGrottoCrystalRoomEntity(
                record,
                Resources.DungeonMechanics,
                Resources.DungeonVisuals.Visual("grotto-crystal"),
                room,
                _saveData,
                _runtimeState,
                _animationTick,
                position => TryCreateCrystalBreak(room, position));
        }
        if (record.Id == InteractionId.Puff)
        {
            return CreateDungeonSwitch(record,room);
        }
        if (record.Id == InteractionId.SnowDebris)
        {
            if (!owner.PartSlotAvailable) return null;
            return new GroundButtonRoomEntity(
                record, room, Resources.DungeonMechanics, owner.SetTrigger,
                (position,tile) =>
                {
                    if (rooms is null || !ReferenceEquals(rooms.CurrentRoom,room))
                        throw new InvalidOperationException("PART$09 setTile requires its active room session.");
                    if (rooms.TrySetTile(position,tile)) owner.OnRoomTileChanged();
                }, owner.OnSoundRequested);
        }
        if (record.Id == AgesInteractionId.DungeonEvents && record.SubId == 0x17)
        {
            // no object updates occur between these placed interaction rows;
            // a full pool leaves this record unallocated, without retry.
            if (!owner.InteractionSlotAvailable) return null;
            return new RetractableTriggerChestRoomEntity(record,room,Resources.DungeonMechanics,() => owner.ActiveTriggers,
                () => _saveData?.HasRoomFlag(group,room.Id,OracleSaveData.RoomFlagItem)==true,
                owner.IsOutgoingEntity,(position,tile) =>
                {
                    if(rooms is null || !ReferenceEquals(rooms.CurrentRoom,room))
                        throw new InvalidOperationException("INTERAC$21:$17 setTile requires its active room session.");
                    if(rooms.TrySetTile(position,tile)) owner.OnRoomTileChanged();
                },owner.TryCreatePuzzlePuff,owner.OnSoundRequested);
        }
        if (record.Id == InteractionId.DungeonScript)
        {
            if (record.SubId != 0) throw new InvalidOperationException("Unsupported trigger chest script subtype.");
            return new DungeonTriggerChestScriptRoomEntity(
                OracleRoomData.MetatileCenter(record.PackedPosition), _runtimeState, record.Parameter,
                Resources.DungeonMechanics.ChestWait, () => owner.ActiveTriggers,
                () => _saveData?.HasRoomFlag(group, room.Id, OracleSaveData.RoomFlagItem) == true,
                owner.IsScriptTextActive, owner.OnSoundRequested,
                () => _common.SetPuzzleTile(room, (byte)record.PackedPosition, (byte)Resources.DungeonMechanics.ChestTile),
                record.Predicate, record.SubId);
        }
        if (record.Id == InteractionId.DungeonStuff && record.SubId == 0x01)
        {
            if (_saveData?.HasRoomFlag(
                    group, room.Id, OracleSaveData.RoomFlagItem) == true ||
                !enemyMechanicsSupported)
            {
                return null;
            }
            return CreateEnemySmallKeyReward(
                CreatePlacedFallingSmallKeyRequest(record));
        }
        if (record.Id == InteractionId.DungeonStuff && record.SubId == 0x04)
        {
            if (!record.CountSourceComplete || !DungeonEnemyCountIsComplete(group, room))
                throw new InvalidOperationException($"INTERAC$12:$04 in {group:x1}:{room.Id:x2} requires complete enemy counting.");
            if (!owner.InteractionSlotAvailable) return null;
            return new EnemyClearStairsRoomEntity(record, room, Resources.DungeonMechanics,
                _saveData ?? throw new InvalidOperationException("INTERAC$12:$04 requires room flags."),
                () => owner.RoomEnemyCount, _animationTick, owner.OnSoundRequested, owner.TryCreatePuzzlePuff);
        }
        if (record.Id == InteractionId.DungeonStuff)
        {
            if (!record.CountSourceComplete ||
                !DungeonEnemyCountIsComplete(group, room))
            {
                return null;
            }
            return _common.CreateEnemyClearChest(record);
        }
        if (record.Id == InteractionId.PushBlockTrigger && !enemyMechanicsSupported)
            return null;
        return record.Id switch
        {
            InteractionId.PushBlockTrigger => _common.CreatePushBlockTrigger(record, room),
            InteractionId.DoorController => new DungeonDoorRoomEntity(
                _runtimeState, record, room, Resources.DungeonMechanics, () => owner.RoomEnemyCount,
                owner.TriggerIsActive, owner.ToScreen, _animationTick,
                owner.OnSoundRequested, placementContext, enemyMechanicsSupported,
                (position,tile) => {
                    if (rooms is null || !ReferenceEquals(rooms.CurrentRoom,room))
                        throw new InvalidOperationException("INTERAC$1e setTile requires its active room session.");
                    return rooms.TrySetTile(position,tile);
                },owner.UpdateBossShutterSignal,owner.IsScriptTextActive,owner.IsOutgoingEntity,() => owner.DoorPaletteFadeActive,
                record.SubId >= 0x14
                    ? () => (lightableTorchState ?? throw MissingLightableTorchState(record)).LitCount : null,
                () => _runtimeState.SetWramByte(AgesWramAddress.wTmpcfc0,
                    (byte)(_runtimeState.ReadWramByte(AgesWramAddress.wTmpcfc0)^Resources.DungeonMechanics.DoorEntryScratchMask))),
            _ => throw new InvalidOperationException(
                $"Unsupported dungeon interaction ${record.Id:x2}:" +
                $"${record.SubId:x2} in room {group:x1}:{room.Id:x2}.")
        };
    }

    private static InvalidOperationException MissingLightableTorchState(
        DungeonMechanicDatabaseRecord record) => new(
        $"Room {record.Group:x1}:{record.Room:x2} ${record.Id:x2}:" +
        $"${record.SubId:x2} is missing its room-local torch state.");

    private IRoomEntity CreateHerosCavePortal(DungeonObjectRecord record)
    {
        var destination = Resources.HerosCave.Portal(record.X & 15);
        var portal = new MinibossPortal();
        portal.Initialize(Resources.DungeonEntrances);
        portal.Position = PointForPackedPosition(record.Y);
        var placement = new PlacementRecord(record.Group, record.Room, record.Order,
            DungeonEntranceInteractionDatabaseObjectKind.MinibossPortal, record.Id, record.SubId,
            record.Y, record.X, 0x0b, record.Source);
        return new MinibossPortalRoomEntity(portal, placement, Resources.DungeonEntrances, _saveData,
            owner.OnRoomWarpRequested, owner.OnSoundRequested, owner.IsOutgoingEntity, _runtimeState,
            new Warp(record.Group, record.Room, record.Y, 0, 3, 4, destination.Room,
                destination.Position, 0, 0, DirectFadeOut: true));
    }

    private IRoomEntity CreateSharedDungeonInteraction(
        PlacementRecord record,
        OracleRoomData room,
        EnemyPlacementContext placementContext)
    {
        switch (record.Kind)
        {
            case DungeonEntranceInteractionDatabaseObjectKind.Entry:
                return new DungeonEntranceRoomEntity(
                    new Vector2(record.X, record.Y),
                    Resources.DungeonEntrances.Entry(record.Dungeon),
                    Resources.DungeonEntrances.EntryMinimumY, Resources.DungeonEntrances.EntryRadius,
                    _runtimeState,
                    dungeon => StaticObjectState.LoadDungeon(_runtimeState, dungeon),
                    owner.OnDungeonEntranceTriggered);

            case DungeonEntranceInteractionDatabaseObjectKind.EyeSpawner:
                if (record.SubId == 3)
                    return new StatueEyeballSpawnerRoomEntity(room, Resources.DungeonEntrances,
                        owner.TryCreateEyePuzzleEye, () => EyePuzzleDatabase.For(AssetRoot).PrepareEyes(owner));
                return new StatueEyeballSpawnerRoomEntity(room, Resources.DungeonEntrances, owner.TryCreateStatueEyeball);

            case DungeonEntranceInteractionDatabaseObjectKind.MinibossPortal:
                return _common.CreateMinibossPortal(record);

            default:
                throw new InvalidOperationException(
                    $"Unsupported shared dungeon interaction kind in {record.Source}.");
        }
    }

    private IRoomEntity CreateSmogProjectile(SmogProjectileSpawn spawn, OracleRoomData room)
    {
        if (!owner.PartSlotAvailable)
            throw new NotSupportedException("smog.s ecom_spawnProjectile PART$4a: unchecked allocation into a full native PART pool is not represented.");
        int group = rooms?.ActiveGroup ?? 0;
        return new SmogProjectileRoomEntity(new SmogProjectilePart(Resources.SmogProjectile, owner.RuntimeState, room, spawn.Position, spawn.SubId),
            Resources.SmogProjectile, () => (Vector2I)(-owner.ToScreen(Vector2.Zero)).Floor(),
            () => _saveData?.HasRoomFlag(group, room.Id, OracleSaveData.RoomFlag40) == true ? 0x40 : 0, () => owner.RoomEnemyCount, owner.OnSoundRequested);
    }

    private bool DungeonChestItemFlagSet()
    {
        // getThisRoomFlags reads the active room, including outgoing $21:$12.
        return owner.ActiveRoomHasFlag(_saveData,OracleSaveData.RoomFlagItem);
    }

    private void WriteDungeonChest(DungeonObjectRecord record)
    {
        if (rooms is null)
            throw new InvalidOperationException($"INTERAC ${record.Id:x2} chest has no room session at {record.Source}.");
        // objectGetTileAtPosition and setTile use the current CF/CE buffers.
        // Outgoing $21:$12 has no enabled$02 deletion gate; an incoming cube
        // signal can complete it while its original position is retained.
        OracleRoomData room = rooms.CurrentRoom;
        if (rooms.TrySetTile((byte)room.GetPackedPosition(record.Position),(byte)Resources.DungeonMechanics.ChestTile)) owner.OnRoomTileChanged();
    }

    private IRoomEntity CreateSmogSentinel(DungeonObjectRecord record, OracleRoomData room, EnemyPlacementContext placementContext)
    {
        return CreateSmogEnemy(new(record.Position,record.SubId),room);
    }

    internal SmogEncounterRoomEntity CreateSmogEncounter(Vector2I position, OracleRoomData room) =>
        new(Resources.SmogController,position,SmogEncounterServices.Bind(owner,
            rooms ?? throw new NotSupportedException("INTERAC$33 requires the active room session and save-byte owner."),
            room,spawn => CreateSmogEnemy(spawn,room)));

    private IRoomEntity CreateSmogEnemy(SmogEnemySpawn spawn, OracleRoomData room)
    {
        if (!owner.CanAllocateEnemies(1)) throw new NotSupportedException("smog.s unchecked ENEMY$7c allocation into a full native pool is not represented.");
        var environment = new SmogRoomEnvironment(owner,room,rooms,enemies.SmogIntroText,child => CreateSmogEnemy(child,room));
        var actor = new SmogCharacter();
        var record = enemies.ImportedEnemy(AgesEnemyId.Smog,0);
        if (spawn.SubId is 0 or 1) actor.InitializeIntro(record,spawn.SubId,spawn.Position);
        else if (spawn.SubId is 2 or 0x82) actor.InitializeSmallCloud(record,spawn.SubId,spawn.Phase,spawn.Position,spawn.Direction,environment.Collision);
        else if (spawn.SubId is 3 or 0x83) actor.InitializeMergedCloud(record,spawn.SubId,spawn.Phase,spawn.Position,spawn.Direction,environment.Collision);
        else if (spawn.SubId is 5 or 6) actor.InitializeRoomSentinel(record,spawn.SubId,spawn.Position);
        else { actor.Free(); throw new NotSupportedException($"Smog spawn subid${spawn.SubId:x2} is not represented."); }
        return new SmogRoomEntity(actor,Resources.SmogCollisions,owner.OnSoundRequested,environment);
    }

    public IRoomEntity Create(RoomEntitySpawn spawn, OracleRoomData room) => spawn is CompanionInitializationSpawn initialization
        ?CompanionScripts.CreateBody(initialization.Id,initialization.Position):spawn is DimitriCompanionSpawn dimitri
        ?CreateDimitri(dimitri,room):spawn is MooshCompanionSpawn moosh
        ?CreateMoosh(moosh,room):_common.TryCreate(spawn,room) ?? spawn switch
    {
        RaftSpawn raft => new RaftRoomEntity(raft, room, Resources.Raft.Behavior,
            _saveData ?? throw new InvalidOperationException("SPECIALOBJECT $13 requires the live save owner."), _runtimeState, owner),
        RaftInteractionSpawn raft => new RaftInteractionRoomEntity(raft, room, Resources.Raft.Behavior,
            _saveData ?? throw new InvalidOperationException("INTERAC $e6 requires the live save owner."), _runtimeState, owner),
        PalaceApproachRalphSpawn => new PalaceApproachRoomEntity(owner, rooms!, Resources.PalaceApproach, ralph: true),
        SmogEnemySpawn smog => CreateSmogEnemy(smog,room),
        DungeonSwitchSpawn switchPart => CreateDungeonSwitch(switchPart.Record,room),
        TimedSparkleSpawn sparkle => new TimedSparkleRoomEntity(sparkle),
        FaroreRewardSpawn faroreReward => new FaroreRewardRoomEntity(faroreReward.Parent),
        FaroreMakeChestSpawn faroreChest => new FaroreMakeChestRoomEntity(faroreChest.Parent, owner),
        FaroreSparkleSpawn faroreSparkle => new FaroreSparkleRoomEntity(faroreSparkle, owner),
        VolcanoHandlerSpawn volcano => new VolcanoEruptionRoomEntity(volcano.Position, Resources.Volcano.Steps,
            VolcanoRockKind.Falling, repeat: true, owner),
        MoonlitGrottoOrbSpawn orb => new DungeonOrbRoomEntity(
            orb.Group,
            orb.Room,
            Resources.DungeonMechanics.MoonlitOrbPosition,
            Resources.DungeonMechanics.MoonlitOrbMask,
            Resources.DungeonMechanics.SwitchSound,
            Resources.DungeonVisuals.Visual("grotto-orb"),
            room,
            _runtimeState,
            _animationTick,
            owner.OnSoundRequested, nativeSubId: Resources.DungeonMechanics.MoonlitOrbSubId),
        EnemyClearChestSpawn chest => _common.CreateEnemyClearChest(new(chest.Group,chest.Room,0,
            InteractionId.DungeonStuff,2,chest.PackedPosition,0,TriggerPredicate.None,true)),
        EnemySmallKeyRewardSpawn key => CreateEnemySmallKeyReward(key.Request),
        KeeseFireSpawn fire => CreateKeeseFire(fire),
        SpikedBallSpawn ball => new SpikedBallRoomEntity(ball.Part, ball.Sound),
        LibraryPodiumSpawn podium => podium.Owner.CreatePodium(podium.SubId),
        BariChildSpawn bari => EnemyFactory.CreateBariChild(bari, room),
        CuccoAttackerSpawn attacker => CreateCuccoAttacker(attacker),
        BlueEnergyBeadSpawn bead => new BlueEnergyBeadRoomEntity(bead.Index, bead.Center, bead.Duration,
            Resources.DungeonVisuals.Visual("energy-bead"), _random, _runtimeState,bead.Outgoing),
        PlasmarineProjectileSpawn projectile => new PlasmarineProjectileRoomEntity(new PlasmarineProjectile(projectile,room,_runtimeState,
            slot => owner.EnemySlots.Resolve(slot)?.Node as PlasmarineCharacter)),
        ArmosWarriorChildSpawn child => CreateArmosChild(child),
        DefeatedMoblinActorSpawn actor => DefeatedMoblinFactory!.Invoke(actor.Record),
        KingMoblinMinionSpawn child => CreateKingMoblinMinion(child),
        KingMoblinBombSpawn bomb => CreateKingMoblinBomb(bomb),
        KingMoblinExplosionSpawn explosion => _common.CreateInteractionExplosion(new InteractionExplosionSpawn(explosion.Position,0,Resources.Patch.ExplosionVisual,Var03:0)),
        EyesoarChildSpawn child => new EyesoarRoomEntity(child.Spawner.CreateChild(child.Index)),

        EyesoarSpawnEffectSpawn effect => new FixedEffectRoomEntityAdapter<EyesoarSpawnEffect>(effect.Effect, NativeObjectPool.Interaction),
        BlueStalfosProjectileSpawn shot => CreateBlueStalfosProjectile(shot, room),
        RamrockPartSpawn part => CreateRamrockPart(part),
        SubterrorDirtSpawn dirt => CreateSubterrorDirt(dirt),
        ShadowHagShadowSpawn shadow => CreateShadowHagShadow(shadow),
        HeadThwompBombDropSpawn => throw new InvalidOperationException("headThwomp.s: bomb pair requires the manager's checked two-PART allocation."),
        HeadThwompBombDropperSpawn dropper => new HeadThwompBombDropRoomEntity(room, _random,
            () => owner.PartSlots.Resolve(dropper.DropSlot)?.Node as ItemDropEffect, dropper.Position, _runtimeState),
        GreenPoofSpawn poof => new GreenPoofRoomEntity(Resources.DungeonVisuals.Visual("green-poof"), poof.Position, poof.Z),
        TingleKoolooSparkleSpawn sparkle =>
            // tingle.s writes Interaction.angle ($49), not the separate var03
            // foreground selector. objectCreateSparkle leaves var03 clear.
            CommonRoomEntityFactory.CreateInteractionSparkle(sparkle.Position, sparkle.SourceAngle, sparkle.Visual, nativeVar03: 0),
        GoronCaveNpcSpawn goron => new GoronCaveRoomEntity(NpcCharacter.CreateFromRecord(goron.Record, AgesGameContent.AssetRoot), _runtimeState, goron.Interactive),
        GoronBombSpawn bomb => new GoronBombRoomEntity(NpcCharacter.CreateFromRecord(bomb.Owner.Database.BombRecord, AgesGameContent.AssetRoot),bomb.Owner,bomb.SubId),
        TingleBalloonExplosionSpawn explosion =>
            _common.CreateInteractionExplosion(new(explosion.Position, explosion.ZOffset, explosion.Visual)),
        WildTokayMeatSpawn => CreateWildTokayMeat(),
        TokayEntranceEyeSpawn eye =>
            new TokayEntranceEyeRoomEntity(eye.Record, _runtimeState, _saveData!),
        TokaySeedlingDecorationSpawn seedling =>
            new TokaySeedlingDecorationRoomEntity(seedling.Record, _runtimeState, _saveData!),
        CutsceneNpcSpawn npc => CreateCutsceneNpc(npc),
        GroundTreasureSpawn treasure => _common.CreateGroundTreasure(new(treasure.Record, 0), room, hideUntilFirstUpdate: true),
        PickaxeDirtChipSpawn debris => CreatePickaxeDirtChip(debris),
        ShootingGalleryGameControllerSpawn controller =>
            CreateShootingGalleryController(controller, room),
        ShootingGalleryBallSpawn ball =>
            CreateShootingGalleryBall(ball, room),
        ShootingGalleryTargetDebrisSpawn debris =>
            CreateShootingGalleryTargetDebris(debris),
        SmogProjectileSpawn smog => CreateSmogProjectile(smog, room),
        OctogonPartSpawn shot => new OctogonPartRoomEntity(new OctogonPart(shot,room,_runtimeState,_random,
            slot => owner.EnemySlots.Resolve(slot)?.Node.Visible == true,owner.TryCreatePart,owner.OnSoundRequested),owner.OnSoundRequested),
        VireProjectileSpawn shot => new VireProjectileRoomEntity(new VireProjectile(enemies.VireProjectile,
            room, _runtimeState, shot, owner.ReadNativeEnemyHealth, owner.TryCreateVireProjectile, owner.PartSlots.CanAllocate,
            owner.TryCreateTransformationPuff, owner.InteractionAnimationParameter, owner.TryCreatePuzzlePuff), owner.OnSoundRequested),
        StatueEyeballSpawn eye => CreateStatueEyeball(eye),
        GiantGhiniChildSpawn child => CreateGiantGhiniChild(child, room),
        ShadowHagBugSpawn bug => CreateShadowHagBug(bug),
        PumpkinHeadProjectileSpawn projectile =>
            CreatePumpkinHeadProjectile(projectile, room),
        HeadThwompProjectileSpawn projectile =>
            CreateHeadThwompProjectile(projectile, room),
        HeadThwompBoulderSpawn => CreateHeadThwompBoulder(room),
        TokayRescueEmberSpawn ember => new TokayRescueEmberRoomEntity(ember,owner.IsTextActive),
        TokayAttachedVisualSpawn accessory => new TokayAttachedVisualRoomEntity(
            accessory.Parent, accessory.Record, accessory.Offset),
        KingZoraPotionSpawn potion => new KingZoraPotionRoomEntity(NpcCharacter.CreateFromRecord(potion.Record, AgesGameContent.AssetRoot)),
        SeaPowderSpawn powder => new SeaPowderRoomEntity(powder, _random),
        SeaFairySparkleSpawn sparkle => new SeaFairySparkleRoomEntity(sparkle, _runtimeState, owner.ToScreen),
        CleanSeasZoraSpawn zora => new CleanSeasZoraRoomEntity(zora, _runtimeState, owner.IsScriptTextActive),
        CleansedFairySpawn fairy => new CleansedFairyRoomEntity(fairy.Data, fairy.Position, _runtimeState, owner.OnSoundRequested,
            message => owner.OnRoomEntityDialogueRequested(0x4109, message, fairy.Position),
            owner.TextActiveSource, owner.PaletteFadeActiveSource, fairy.Fade, fairy.Clean),
        _ => throw new ArgumentOutOfRangeException(nameof(spawn), spawn, "Unknown room-entity spawn request.")
    };

    private void SpawnDimitriPreset(int group,OracleRoomData room)
    {
        if(_saveData is null||!Resources.DimitriStory.ShouldSpawnPreset(group,room.Id,_saveData)||!owner.SpecialObjectSlotAvailable)return;
        Vector2 position=Resources.DimitriStory.PresetPosition;
        CompanionScripts.SpawnPreset(SpecialObjectId.Dimitri, position);
    }
    private IRoomEntity CreateDimitri(DimitriCompanionSpawn spawn, OracleRoomData room)
    {
        _=_saveData??throw new InvalidOperationException("Dimitri requires live save state.");
        // State0 samples live flags on its visit, never during construction.
        if(!spawn.Riding && spawn.FluteDestination is null && _runtimeState.SpecialObjectSlotState == AnimalCompanionState.Initializing)
            return CompanionScripts.CreateBody(SpecialObjectId.Dimitri,spawn.Position);
        return _common.TryCreate(spawn,room)??throw new InvalidOperationException("Common SPECIALOBJECT $0c binding is missing.");
    }

    private IRoomEntity CreateMoosh(MooshCompanionSpawn spawn, OracleRoomData room)
    {
        if (MooshCompanionRoomEntity.RequiresScriptedBody(_runtimeState.SpecialObjectSlotState))
            return CompanionScripts.CreateBody(SpecialObjectId.Moosh, spawn.Position);
        return _common.TryCreate(spawn, room) ?? throw new InvalidOperationException("Common SPECIALOBJECT $0d binding is missing.");
    }

    private IRoomEntity CreateGiantGhiniChild(
        GiantGhiniChildSpawn spawn,
        OracleRoomData room)
    {
        var child = new GiantGhiniChild
        {
            Name = $"GiantGhiniChild_{spawn.Index}",
            ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex
        };
        child.Initialize(
            Resources.DungeonBosses.Enemy(AgesEnemyId.GiantGhiniChild), spawn.Owner, room, spawn.Index, _random);
        return new GiantGhiniChildRoomEntity(
            child, owner.OnSoundRequested);
    }

    private IRoomEntity CreateShadowHagBug(ShadowHagBugSpawn spawn)
    {
        var bug = new ShadowHagBug();
        bug.Initialize(
            Resources.DungeonBosses.Enemy(AgesEnemyId.ShadowHagBug),
            spawn.Owner,
            _random,
            spawn.Position);
        return new ShadowHagBugRoomEntity(bug, owner.OnSoundRequested);
    }

    private IRoomEntity CreateShadowHagShadow(ShadowHagShadowSpawn spawn)
    {
        var shadow = new ShadowHagShadowEffect
        {
            Name = $"ShadowHagShadow_{spawn.AngleIndex}"
        };
        shadow.Initialize(
            spawn.Owner,
            spawn.AngleIndex,
            Resources.DungeonVisuals.Visual("shadow-hag-shadow"), _runtimeState);
        return new ShadowHagShadowRoomEntity(shadow);
    }

    private IRoomEntity CreatePumpkinHeadProjectile(
        PumpkinHeadProjectileSpawn spawn,
        OracleRoomData room) =>
        new PumpkinHeadProjectileRoomEntity(
            new PumpkinHeadProjectile(
                Resources.DungeonVisuals.Visual("pumpkin-projectile"),
                room,
                spawn.Position,
                spawn.Angle, spawn.SubId, owner.TryCreatePart, spawn.ZHigh, _runtimeState));

    private IRoomEntity CreateHeadThwompProjectile(
        HeadThwompProjectileSpawn spawn,
        OracleRoomData room)
    {
        DungeonInteractionVisual visual = Resources.DungeonVisuals.Visual(
            spawn.Kind == HeadThwompProjectileKind.Fireball
                ? "head-thwomp-fireball"
                : "head-thwomp-circular-projectile");
        DungeonInteractionVisual? impactVisual =
            spawn.Kind == HeadThwompProjectileKind.Fireball
                ? Resources.DungeonVisuals.Visual("head-thwomp-fireball-impact")
                : null;
        return new HostileProjectileRoomEntity<HeadThwompProjectile>(
            new HeadThwompProjectile(
                spawn, visual, impactVisual, room, _random, owner.OnSoundRequested, _runtimeState));
    }

    private VolcanoRoomEntity CreateVolcanoController(VolcanoPlacement record, OracleRoomData room) =>
        new(record, Resources.Volcano, room, _saveData, _runtimeState, _random, owner.OnSoundRequested, owner.SetScreenShake,
            owner.SetScreenShakeMagnitude, owner.TryCreateInteraction);

    private IRoomEntity CreateHeadThwompBoulder(OracleRoomData room) =>
        new HostileProjectileRoomEntity<HeadThwompBoulder>(
            new HeadThwompBoulder(
                room,
                _random,
                Resources.DungeonVisuals.Visual("head-thwomp-boulder"),
                Resources.DungeonVisuals.Visual("head-thwomp-boulder-impact"),
                owner.OnSoundRequested));


    private IRoomEntity CreateStatueEyeball(StatueEyeballSpawn spawn)
    {
        var eye = new StatueEyeball();
        eye.Initialize(spawn.Position, Resources.DungeonEntrances);
        if (spawn.Puzzle) return new EyePuzzleStatueRoomEntity(eye, owner);
        return new StatueEyeballRoomEntity(eye, owner);
    }

    private WildTokayMeatRoomEntity CreateWildTokayMeat()
    {
        var meat = new WildTokayMeat
        {
            Name = "WildTokayMeat",
            ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex
        };
        meat.Initialize(
            owner, Resources.WildTokayMeat,
            rooms?.CurrentRoom ?? throw new InvalidOperationException(
                "Wild Tokay meat requires an active room."),
            Resources.Bomb.Data,
            owner.OnSoundRequested);
        return new WildTokayMeatRoomEntity(meat);
    }

    private IRoomEntity CreateSpecializedNpc(
        NpcRecord record,
        OracleRoomData room)
    {
        RequireNpcImplementation(
            record, NpcImplementationClassification.SpecializedNative);

        if (record is { Group: 1, Room: 0x90, Id: 0xd6, SubId: 0 })
            return new DekuScrubRoomEntity(
                NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot), Resources.DekuScrub);

        if (record is { Id: AgesInteractionId.Pirate, SubId: <= 3 })
            return new PirateCrewRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot), owner);

        if (record.Id == AgesInteractionId.ChildJabu && record.SubId == 0)
            return new ChildJabuRoomEntity(record);

        if (record is { Id: AgesInteractionId.Soldier, SubId: 0x0d })
            return new PalaceFriendlySoldierRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot),
                Resources.PalaceSoldiers, _saveData!, _runtimeState, owner.IsScriptTextActive,
                owner.OnRoomEntityDialogueRequested);

        if (record is { Id: AgesInteractionId.Miscellaneous1, SubId: 0x13 or 0x14 })
            return new GoronBombStatueRoomEntity(
                NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot), room, _animationTick);

        if (record.Id == AgesInteractionId.KnowItAllBird)
        {
            var bird = new AgesKnowItAllBirdCharacter { Name = $"Npc_e3_{record.SubId:x2}" };
            bird.InitializeBird(record, Resources.KnowItAllBirds, _random, owner.IsTextActive);
            return new KnowItAllBirdRoomEntity(bird);
        }

        if (record is { Id: AgesInteractionId.ForestFairy, SubId: >= 5 and <= 0x10 })
            return new ForestNpcRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot),
                entity => owner.RefreshAgesNpcState([entity]), owner.ShouldShowAgesNpc);
        if (record is { Id: 0x5d, SubId: 2, Var03: 0 })
            return new WaitingNayruAnimalRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot), owner,
                Resources.SharedNpcs, _saveData ?? throw new InvalidOperationException("bear.s:$02 requires save state."));

        if (record is { Id: 0x36, SubId: 0x13 } or { Id: 0x37, SubId: 0x11 }
            or { Id: 0x3c, SubId: 0x10 } or { Id: 0x39, SubId: 7, Var03: 1 }
            or { Id: 0x5d, SubId: 2, Var03: 1 } or { Id: 0x29, SubId: 0 }
            or { Id: 0x2e, SubId: 0 })
            return new AgesScriptNpcRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot), Resources.SharedNpcs, owner);

        if (record is { Id: AgesInteractionId.ImpaNpc, SubId: 1 })
        {
            var impa = NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot);
            int text = _saveData?.IsLinkedGame == true ? 0x012e : 0x012b;
            impa.SetDialogue(text, Resources.SharedNpcs.Text(text), true);
            return BindGenericConversation(new PastImpaRoomEntity(impa));
        }

        if (record is { Id: AgesInteractionId.HardhatWorker, SubId: 3 })
            return new BlackTowerPatrollingWorkerRoomEntity(
                NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot), Resources.BlackTower);

        if (record is { Group: 1, Room: 0xba, Id: AgesInteractionId.Pirate, SubId: 0x04 })
        {
            if (_saveData is null || _inventory is null)
            {
                throw new InvalidOperationException(
                    "The Tokay Eyeball socket requires live save and inventory state.");
            }
            return new TokayEyeballSlotRoomEntity(
                record,
                Resources.TokayEntranceEyes,
                room,
                _saveData,
                _inventory,
                owner.OnRoomEntityDialogueRequested,
                owner.OnSoundRequested,
                owner.BeginHorizontalScreenShake,
                owner.OnRoomMusicRequested,
                owner.OnRoomTileChanged,
                _animationTick, owner);
        }

        if (Resources.Tingle.Matches(record))
        {
            if (_inventory is null)
                throw new InvalidOperationException("Tingle requires live inventory state.");
            return new TingleRoomEntity(record, Resources.Tingle, _inventory, owner);
        }

        if (record is { Id: AgesInteractionId.Tokay, SubId: >= 0x06 and <= 0x0a })
        {
            if (_saveData is null)
            {
                throw new InvalidOperationException(
                    "Tokay item holders require live room-flag state.");
            }
            TokayHeldItemRecord item = Resources.TokayInteractions.HeldItem(record.SubId);
            var holder = new TokayHoldingItemCharacter
            {
                Name = $"Npc_{record.Id:x2}_{record.SubId:x2}",
                ZIndex = ObjectDrawPriority.BehindLinkZIndex
            };
            holder.InitializeHoldingItem(
                record,
                item,
                _saveData.HasRoomFlag(
                    record.Group, record.Room, OracleSaveData.RoomFlag40));
            ConfigureTokayActor(holder);
            bool returned = _saveData.HasRoomFlag(record.Group, record.Room, OracleSaveData.RoomFlag40);
            holder.ReturnedItemDialogue = returned && _inventory is not null &&
                new TokayTheftEventDatabase().Record.StolenItems
                    .Where(treasure => treasure != TreasureId.Shield)
                    .All(_inventory.HasTreasure) ? 0x0a0d : 0x0a0c;
            if (returned)
            {
                holder.SetFacingDirection(Vector2I.Down);
                holder.NativeAnimation = TokayAnimationMode.FaceLink;
            }
            return new TokayNpcRoomEntity(holder, InitializeTokayAccessory, _runtimeState);
        }

        if (record.Id == AgesInteractionId.Tokay)
        {
            var tokay = new TokayCharacter { Name = $"Npc_48_{record.SubId:x2}" };
            tokay.Initialize(record, AgesGameContent.AssetRoot);
            ConfigureTokayActor(tokay);
            if (record.SubId == 0x0b && tokay.Active)
                _runtimeState.SetWramByte(AgesWramAddress.wDiggingUpEnemiesForbidden, 1);
            if (record.SubId == 0x1e)
            {
                room.SetPositionTileAndCollision(tokay.Position, 0, 0x0f,
                    _animationTick(), preserveRenderedTile: true);
                owner.OnRoomTileChanged();
            }
            tokay.NativeAnimation = record.SubId switch
            {
                0x05 or >= 0x12 and <= 0x18 or 0x1f => TokayAnimationMode.FaceLink,
                >= 0x1a and <= 0x1c => TokayAnimationMode.Still,
                _ => TokayAnimationMode.Animate
            };
            if (record.SubId is 0x0f or 0x10)
                tokay.SetFacingDirection(record.SubId == 0x0f ? Vector2I.Right : Vector2I.Up);
            if (record.SubId is >=0x1a and <=0x1c)
                return new TokayStatueRoomEntity(tokay,owner,Resources.TokayNative,Resources.TokayInteractions);
            if (record.SubId == 0x1d && _saveData is not null && _inventory is not null)
            {
                bool returned = _saveData.HasRoomFlag(record.Group, record.Room, OracleSaveData.RoomFlag40);
                if (returned) tokay.SetScriptAnimation(Resources.TokayInteractions.Animation(2));
            }
            return new TokayNpcRoomEntity(tokay, InitializeTokayAccessory, _runtimeState);
        }

        if (record is { Group: 1, Room: 0xcb, Id: AgesInteractionId.Rosa, SubId: 0x00 })
        {
            NpcCharacter tokayActor = NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot);
            ConfigureTokayActor(tokayActor);
            TokayAttachedVisualRoomEntity? shovel = null;
            if (tokayActor.Active && _saveData is not null &&
                !_saveData.HasRoomFlag(record.Group, record.Room, OracleSaveData.RoomFlag40))
                shovel = new TokayAttachedVisualRoomEntity(tokayActor,
                    Resources.TokayNative.Visual("rosa-shovel", record.Group, record.Room), new Vector2(0x48, 0x38))
                    { FollowParent = false, ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex };
            return new RosaNpcRoomEntity(tokayActor, _inventory!, shovel);
        }

        if (record.Group == Resources.ShootingGallery.Record.Group &&
            record.Room == Resources.ShootingGallery.Record.Room &&
            record.Id == Resources.ShootingGallery.Record.InteractionId &&
            record.SubId == Resources.ShootingGallery.Record.SubId)
        {
            if(ShootingGalleryKeeperFactory is not null)return ShootingGalleryKeeperFactory(record);
            var keeper = new ShootingGalleryCharacter
            {
                Name = $"Npc_{record.Id:x2}_{record.SubId:x2}",
                ZIndex = ObjectDrawPriority.BehindLinkZIndex
            };
            keeper.InitializeShootingGallery(record);
            return new NpcTalkRoomEntity(keeper);
        }
        if (record.Group == Resources.Comedian.Record.Group &&
            record.Room == Resources.Comedian.Record.Room &&
            record.Id == Resources.Comedian.Record.InteractionId &&
            record.SubId == Resources.Comedian.Record.SubId)
        {
            var comedian = new ComedianCharacter
            {
                Name = $"Npc_{record.Id:x2}_{record.SubId:x2}",
                ZIndex = ObjectDrawPriority.BehindLinkZIndex
            };
            comedian.InitializeComedian(record, Resources.Comedian.Record);
            return new ComedianRoomEntity(comedian);
        }
        if (record.Id == AgesInteractionId.Tokkey && record.SubId == 0)
            return new TokkeyRoomEntity(NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot), _runtimeState);
        if (record.Group == Resources.DumbbellMan.Record.Group &&
            record.Room == Resources.DumbbellMan.Record.Room &&
            record.Id == Resources.DumbbellMan.Record.InteractionId &&
            record.SubId == Resources.DumbbellMan.Record.SubId)
        {
            var man = new TradeNpcCharacter
            {
                Name = $"Npc_{record.Id:x2}_{record.SubId:x2}",
                ZIndex = ObjectDrawPriority.BehindLinkZIndex
            };
            man.InitializeTradeNpc(record, Resources.DumbbellMan.Record);
            return new NpcTalkRoomEntity(man);
        }
        if (record.Id == AgesInteractionId.OldZora && record.SubId == 0)
        {
            var zora = new OldZoraCharacter
            {
                Name = $"Npc_{record.Id:x2}_{record.SubId:x2}",
                ZIndex = ObjectDrawPriority.BehindLinkZIndex
            };
            zora.InitializeOldZora(record);
            return new NpcTalkRoomEntity(zora);
        }
        if (record.Group == Resources.MaskSalesman.Record.Group &&
            record.Room == Resources.MaskSalesman.Record.Room &&
            record.Id == Resources.MaskSalesman.Record.InteractionId &&
            record.SubId == Resources.MaskSalesman.Record.SubId)
        {
            var salesman = new TradeNpcCharacter
            {
                Name = $"Npc_{record.Id:x2}_{record.SubId:x2}",
                ZIndex = ObjectDrawPriority.BehindLinkZIndex
            };
            salesman.InitializeTradeNpc(record, Resources.MaskSalesman.Record);
            return new NpcTalkRoomEntity(salesman);
        }
        if (Resources.Cheval.Matches(record))
        {
            var cheval = new ChevalCharacter
            {
                Name = $"Npc_{record.Id:x2}_{record.SubId:x2}",
                ZIndex = ObjectDrawPriority.BehindLinkZIndex
            };
            cheval.InitializeCheval(record, Resources.Cheval.Record);
            return new ChevalRoomEntity(cheval, Resources.Cheval.Record);
        }
        if (Resources.RalphAfterCheval.Matches(record) || record is { Id: AgesInteractionId.Ralph, SubId: 0x0b })
            return RalphSceneFactory?.Invoke(record) ?? throw new InvalidOperationException(
                "INTERAC_RALPH $37:$0b/$10 requires its native scene script owner.");
        if (Resources.RalphAfterRafton.Matches(record))
        {
            var ralph = new RalphAfterRaftonCharacter
            {
                Name = $"Npc_{record.Id:x2}_{record.SubId:x2}",
                ZIndex = ObjectDrawPriority.BehindLinkZIndex
            };
            ralph.InitializeRalph(record, Resources.RalphAfterRafton.Record);
            return new RalphAfterRaftonRoomEntity(ralph);
        }
        if (Resources.Rafton.Matches(record))
            return RaftonFactory?.Invoke(record) ?? throw new InvalidOperationException(
                "INTERAC_RAFTON requires its native script owner.");
        if (record.Group == Resources.DepressedBoy.Record.Group &&
            record.Room == Resources.DepressedBoy.Record.Room &&
            record.Id == Resources.DepressedBoy.Record.InteractionId &&
            record.SubId == Resources.DepressedBoy.Record.SubId)
        {
            var boy = new DepressedBoyCharacter
            {
                Name = $"Npc_{record.Id:x2}_{record.SubId:x2}",
                ZIndex = ObjectDrawPriority.BehindLinkZIndex
            };
            boy.InitializeDepressedBoy(record);
            return new NpcTalkRoomEntity(boy, scriptSensitive: true);
        }

        bool isOverworldPoe =
            record.Group == Resources.Poe.Record.Group &&
            record.Room == Resources.Poe.Record.Room &&
            record.Var03 is 0x00 or 0x02;
        bool isTombPoe =
            record.Group == Resources.Poe.Record.TombGroup &&
            record.Room == Resources.Poe.Record.TombRoom &&
            record.Var03 == 0x01;
        if ((isOverworldPoe || isTombPoe) &&
            record.Id == Resources.Poe.Record.InteractionId &&
            record.SubId == Resources.Poe.Record.SubId)
        {
            return PoeFactory?.Invoke(record) ?? throw new InvalidOperationException(
                "INTERAC_POE requires its native script owner.");
        }
        if (record is
            {
                Group: 2,
                Room: 0x2f,
                Id: AgesInteractionId.Postman,
                SubId: 0x00,
                Var03: 0x00
            })
        {
            var postman = new PostmanCharacter
            {
                Name = "Npc_55_00",
                ZIndex = ObjectDrawPriority.BehindLinkZIndex
            };
            postman.InitializePostman(record);
            return new PostmanRoomEntity(postman);
        }
        if (record is
            {
                Group: 2,
                Room: 0x3e,
                Id: AgesInteractionId.ToiletHand,
                SubId: 0x00,
                Var03: 0x00
            })
        {
            var toiletHand = new ToiletHandCharacter
            {
                Name = "Npc_5b_00",
                ZIndex = ObjectDrawPriority.BehindLinkZIndex
            };
            toiletHand.InitializeToiletHand(
                record, Resources.ToiletHand.Record);
            return new ToiletHandRoomEntity(toiletHand, ToiletHandEvent ??
                throw new InvalidOperationException("Missing physical Toilet Hand script owner."));
        }

        NpcCharacter npc = NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot);
        if (record.Id == AgesInteractionId.OldMan && record.SubId <= 6)
            return new LibraryActorRoomEntity(npc, Resources.Library, _saveData, _runtimeState);
        if (Resources.Library.IsReader(record))
            return new LibraryReaderRoomEntity(npc, Resources.Library, _saveData, owner);
        if (record.Id == AgesInteractionId.MamamuYan && record.SubId == 0)
        {
            npc.SetAnimationRate(0);
            npc.SetScriptButtonSensitive(false);
            return new MamamuRoomEntity(npc);
        }
        if (record.Id == AgesInteractionId.MamamuDog && record.SubId == 0)
        {
            if (_saveData is not null)
                npc.SetActive(new NpcVisibilityRuleDatabase(AssetRoot).ShouldShow(record, _saveData, _runtimeState));
            return new MamamuDogRoomEntity(npc, () => _random.Next().Value, owner.IsTextActive);
        }
        if (record.Id == AgesInteractionId.MamamuDog && record.SubId == 1)
        {
            if (_saveData is null)
                throw new InvalidOperationException($"{NpcSource(record)} requires save data for roaming dog $54:$01.");
            return new MamamuRoamingDogRoomEntity(npc,_saveData,_runtimeState,
                () => _random.Next().Value,owner.OnRoomEntityDialogueRequested,
                owner.OnSoundRequested,owner.OnRoomWarpRequested,owner.IsTextActive);
        }
        if (record is { Id: AgesInteractionId.OldManWithRupees, SubId: 0x01 })
            return new OldManRupeesRoomEntity(npc);
        if (Resources.StoneRabbit.Matches(record))
        {
            return new StoneRabbitRoomEntity(npc, Resources.StoneRabbit);
        }
        if (Resources.BusinessScrub.Matches(record))
        {
            return new BusinessScrubRoomEntity(
                npc,
                Resources.BusinessScrub,
                room,
                owner,
                () => _inventory?.ShieldLevel ?? 0);
        }
        if (Resources.Room20e.Matches(record))
        {
            return new Room20eNpcRoomEntity(
                npc, Resources.Room20e, _saveData);
        }
        if (Resources.TroyHouse.Matches(record))
        {
            if (_saveData is null)
            {
                throw new InvalidOperationException(
                    $"{NpcSource(record)} requires save data for its " +
                    "specialized Troy interaction.");
            }
            return new AgesTroyHouseRoomEntity(
                npc, Resources.TroyHouse, _saveData, _random);
        }
        if (record is { Group: 5, Room: 0xcf, Id: InteractionId.Farore, SubId: 0 })
            return new FaroreRoomEntity(npc);
        if (record is
            {
                Group: 0,
                Room: 0x83,
                Id: AgesInteractionId.GreatFairy,
                SubId: 0x00,
                Var03: 0x00
            })
        {
            return new GreatFairyRoomEntity(npc, owner.OnSoundRequested, _runtimeState);
        }
        if (record is
            {
                Id: AgesInteractionId.LinkedGameGhini,
                SubId: 0x00,
                Var03: 0x00
            })
        {
            return CreateLinkedSecretNpc(npc,
                Resources.LinkedNpcs.Get(record.Group, record.Room, record.Id, record.SubId));
        }
        if (record is { Id: InteractionId.Bipin, SubId: 0 or 0x0a } ||
            record.Group == 2 && record.Room is 0xea or 0xeb &&
            record.Id is InteractionId.Bipin or InteractionId.Blossom or InteractionId.Child)
        {
            return owner.FamilyActors.Create(npc);
        }

        throw new InvalidOperationException(
            $"{NpcSource(record)} is classified specialized-native but has " +
            "no native room-entity dispatch.");
    }

    private IRoomEntity CreateShootingGalleryController(
        ShootingGalleryGameControllerSpawn spawn,
        OracleRoomData room)
    {
        var controller = new ShootingGalleryGameController
        {
            Name = "ShootingGalleryController"
        };
        controller.Initialize(
            spawn.Session.VariantDatabase ?? Resources.ShootingGallery,
            spawn.Session,
            room,
            _random,
            owner.OnSoundRequested,
            _animationTick);
        return new ShootingGalleryGameControllerRoomEntity(controller);
    }

    private IRoomEntity CreateShootingGalleryBall(
        ShootingGalleryBallSpawn spawn,
        OracleRoomData room)
    {
        var ball = new ShootingGalleryBall
        {
            Name = "ShootingGalleryBall",
            ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex
        };
        ball.Initialize(
            spawn.Session.VariantDatabase ?? Resources.ShootingGallery,
            spawn.Session,
            room,
            _random,
            spawn.Position,
            owner.OnSoundRequested,
            _animationTick,
            _runtimeState,
            owner.ToScreen);
        return new ShootingGalleryBallRoomEntity(ball);
    }

    private IRoomEntity CreateShootingGalleryTargetDebris(
        ShootingGalleryTargetDebrisSpawn spawn)
    {
        var debris = new ShootingGalleryTargetDebris
        {
            Name = "ShootingGalleryTargetDebris",
            ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex
        };
        debris.Initialize(Resources.ShootingGallery.Debris, spawn, _runtimeState);
        return new ShootingGalleryTargetDebrisRoomEntity(debris);
    }

    private void BindNayruHouseNpcs(AgesRoomPlacements placements,
        OracleRoomData room,
        IReadOnlyList<NpcRecord> roomNpcs)
    {
        List<NpcRecord> impas = new();
        NpcRecord? nayru = null;
        NpcRecord? zelda = null;
        foreach (NpcRecord record in roomNpcs)
        {
            RequireNpcImplementation(
                record, NpcImplementationClassification.SpecializedNative);
            if (!Resources.NayruHouse.Matches(record))
            {
                throw new InvalidOperationException(
                    $"{NpcSource(record)} is not part of room 3:9e's " +
                    "imported native interaction set.");
            }
            if (record is { Id: AgesInteractionId.ImpaNpc, SubId: 0x00 })
                impas.Add(record);
            else if (record is { Id: AgesInteractionId.Nayru, SubId: 0x0b })
                nayru = record;
            else if (record is { Id: AgesInteractionId.Zelda, SubId: 0x07 })
                zelda = record;
        }

        int[] expectedImpaVariants =
            [0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x09, 0x0a, 0x0b, 0x0d, 0x0e];
        impas.Sort(static (left, right) => left.Var03.CompareTo(right.Var03));
        if (impas.Count != expectedImpaVariants.Length ||
            nayru is null ||
            zelda is null)
        {
            throw new InvalidOperationException(
                "Room 3:9e requires eleven Impa states, Nayru $36:$0b, and " +
                "Zelda $ad:$07.");
        }
        for (int index = 0; index < expectedImpaVariants.Length; index++)
        {
            if (impas[index].Var03 != expectedImpaVariants[index])
            {
                throw new InvalidOperationException(
                    $"Room 3:9e Impa variant {index} should be " +
                    $"${expectedImpaVariants[index]:x2}, got " +
                    $"${impas[index].Var03:x2}.");
            }
        }
        placements.Bind(0, AgesInteractionId.ImpaNpc, 0, () =>
        {
            // The one placed $4f:$00 page selects its imported state-zero
            // variant. Other possible presentations are not placed objects.
            NpcRecord[] selected = _saveData is null ? [impas[0]] : impas.Where(owner.ShouldShowAgesNpc).ToArray();
            if (selected.Length > 1)
                throw new InvalidOperationException("Impa state-zero predicates are not mutually exclusive.");
            // Even a rejected actor owns its native slot until state zero.
            return [CreateNayruHouseNpc(selected.Length == 0 ? impas[0] : selected[0], room)];
        });
        placements.BindNpc(nayru.Value, () => CreateNayruHouseNpc(nayru.Value, room));
        placements.BindNpc(zelda.Value, () => CreateNayruHouseNpc(zelda.Value, room));

        if (_saveData is null)
            return;
        IReadOnlyList<RoomTileChangeWatcherDatabaseRecord> watchers =
            Resources.TileChangeWatchers.GetRoomRecords(
                Resources.NayruHouse.Record.Group, Resources.NayruHouse.Record.Room);
        if (watchers is not [{ Order: 3 }])
        {
            throw new InvalidOperationException(
                "Room 3:9e requires one source-order-3 tile-change watcher.");
        }
        placements.Bind(watchers[0].Order, 0xdc, 8, () => [new RoomTileChangeWatcherRoomEntity(watchers[0], room, _saveData)]);
    }

    private NayruHouseNpcRoomEntity CreateNayruHouseNpc(
        NpcRecord record,
        OracleRoomData room) => new(
            NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot),
            Resources.NayruHouse,
            room,
            _animationTick);

    private static void RequireNpcImplementation(
        NpcRecord record,
        NpcImplementationClassification expected)
    {
        if (record.Implementation != expected)
        {
            throw new InvalidOperationException(
                $"{NpcSource(record)} must be classified {expected}, got " +
                $"{record.Implementation}.");
        }
    }

    private static InvalidOperationException UnsupportedNpcClassification(
        NpcRecord record) =>
        new(
            $"{NpcSource(record)} has invalid implementation classification " +
            $"{record.Implementation}.");

    private static string NpcSource(NpcRecord record) =>
        $"NPC {record.Group}:{record.Room:x2} " +
        $"${record.Id:x2}:${record.SubId:x2} var03=${record.Var03:x2}";

    private void BindMakuSproutRoom(AgesRoomPlacements placements,
        OracleRoomData room,
        IReadOnlyList<NpcRecord> records)
    {
        if (_saveData is null)
        {
            throw new InvalidOperationException(
                "Room 1:38 Maku Sprout interactions require save data.");
        }
        if (records.Count != 1 ||
            !Resources.MakuSproutRoom.MatchesSprout(records[0]))
        {
            throw new InvalidOperationException(
                "Room 1:38 requires exactly one imported placed " +
                "INTERAC_MAKU_SPROUT $88:$00 before its conditional statue.");
        }

        // preserve group1Map38ObjectData order: the sprout is first, then the
        // conditional $6b:$15 Link statue.
        placements.BindNpc(records[0], () => new MakuSproutRoomEntity(
            NpcCharacter.CreateFromRecord(records[0], AgesGameContent.AssetRoot),
            Resources.MakuSproutRoom,
            _saveData));
        placements.Bind(null, 0x6b, 0x15, () => [new MakuLinkStatueRoomEntity(
            NpcCharacter.CreateFromRecord(
                Resources.MakuSproutRoom.Record.CreateStatueNpcRecord(), AgesGameContent.AssetRoot),
            Resources.MakuSproutRoom, room, _saveData, _animationTick,
            () => LoadLinkStatuePalette(room))]);
    }

    private void BindRoom148Npcs(AgesRoomPlacements placements,
        IReadOnlyList<NpcRecord> records)
    {
        bool foundWorker = false;
        foreach (NpcRecord record in records)
        {
            if (record is { Id: AgesInteractionId.PickaxeWorker, SubId: 0x00 })
            {
                RequireNpcImplementation(
                    record,
                    NpcImplementationClassification.SpecializedNative);
                if (foundWorker)
                    throw new InvalidOperationException(
                        "Room 1:48 contains more than one pickaxe worker $57:$00.");
                foundWorker = true;
                placements.BindNpc(record, () =>
                {
                    NpcCharacter npc = NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot);
                    PickaxeRecord pickaxe = Resources.PickaxeWorker.Record;
                    npc.SetDialogue(
                        pickaxe.TextId, pickaxe.Message, canFace: false);
                    npc.SetScriptAnimation(pickaxe.WorkAnimation);
                    return new PickaxeWorkerRoomEntity(npc, pickaxe, owner);
                });
            }
            else
            {
                RequireNpcImplementation(
                    record,
                    NpcImplementationClassification.OrdinaryGeneric);
                placements.BindNpc(record, () => BindGenericConversation(new NpcRoomEntity(
                    NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot))));
            }
        }

        if (!foundWorker)
            throw new InvalidOperationException(
                "Room 1:48 is missing interaction $57:$00.");
    }

    private LinkedSecretNpcRoomEntity CreateLinkedSecretNpc(NpcCharacter npc, LinkedGameNpcDatabaseRecord secret)
    {
        var record = npc.BaseRecord;
        bool ghini = record.Id == AgesInteractionId.LinkedGameGhini;
        return new(npc, _runtimeState, secret,
            () => InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(record.Id, record.SubId),
            runSecondInitializationScript: !ghini, palette: ghini ? 2 : record.Palette);
    }

    private NpcRoomEntity BindGenericConversation(NpcRoomEntity slot)
    {
        var record = slot.Npc.BaseRecord;
        // The audited villager, girl, soldier, miscellaneous man and old lady handlers
        // end in npcFaceLinkAndAnimate or interactionAnimateAsNpc. Reuse that
        // shared post-movement collision rather than a pre-movement blocker.
        slot.NativePostMovementCollision = record is
            { Id: AgesInteractionId.MaleVillager, SubId: 1 or >= 3 and <= 8 } or
            { Id: AgesInteractionId.FemaleVillager, SubId: >= 1 and <= 5 or 7 or 8 } or
            { Id: AgesInteractionId.PastGirl, SubId: 0 } or
            { Id: AgesInteractionId.Soldier, SubId: 0 or 1 } or
            { Id: AgesInteractionId.MiscMan, SubId: <= 6 } or
            { Id: AgesInteractionId.PastOldLady, SubId: 0 or 1 } or
            { Id: AgesInteractionId.ImpaNpc, SubId: 1 } or { Id: AgesInteractionId.Zelda, SubId: 8 };
        bool direct = record is { Id: AgesInteractionId.Zora or AgesInteractionId.Nayru or
                AgesInteractionId.Zelda or AgesInteractionId.ImpaNpc }
            or { Id: AgesInteractionId.FemaleVillager, SubId: 8 } or { Id: AgesInteractionId.MustacheMan, SubId: 1 };
        slot.Script = new GenericNpcScriptHost(slot.Npc, owner, transfer: !direct);
        // villager.s, femaleVillager.s, ambi.s and ralph.s all initialize
        // graphics before dispatching their subid, even when the actor
        // immediately deletes itself. The shared transfer owner retains
        // those warm headers for later actors. Monkeys, boys and hardhat
        // workers, past girls and ordinary Nayru actors likewise request
        // graphics before their state-zero dispatch.
        // miscMan, miscMan2, pastOldLady and soldier subids 0/1 check their progress predicate
        // before requesting graphics; rejected placements still own state zero.
        if (record.Id is AgesInteractionId.MaleVillager or AgesInteractionId.FemaleVillager
                or AgesInteractionId.Ambi or AgesInteractionId.Ralph or AgesInteractionId.Nayru or 0x39
                or AgesInteractionId.PastGirl or AgesInteractionId.Boy or AgesInteractionId.MiscMan or AgesInteractionId.MiscMan2 or AgesInteractionId.PastOldLady ||
            record is { Id: AgesInteractionId.Soldier, SubId: 0 or 1 } ||
            record is { Id: AgesInteractionId.HardhatWorker, SubId: 1 } or { Id: AgesInteractionId.Rosa, SubId: 1 }
                or { Id: AgesInteractionId.Subrosian, SubId: 0 or 2 }
                or { Id: AgesInteractionId.ImpaNpc, SubId: 1 } or { Id: AgesInteractionId.Zelda, SubId: 8 })
        {
            slot.OrdinaryInitializationGraphics = InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(record.Id, record.SubId);
            slot.InitializationGraphicsBeforePredicate = record.Id is not (AgesInteractionId.MiscMan or AgesInteractionId.MiscMan2 or AgesInteractionId.PastOldLady or AgesInteractionId.Soldier or AgesInteractionId.ImpaNpc);
        }
        // The source state-zero graphics/visibility writes precede the
        // script and remain live through scroll preload.
        if (record.Id is AgesInteractionId.MaleVillager or 0x39)
            slot.NativeInitialVisibleFlags = 0xc2;
        slot.NativeInitialOamFlags = record switch
        {
            { Id: AgesInteractionId.MaleVillager, SubId: 4 or 5 } => 2,
            { Id: AgesInteractionId.MaleVillager, SubId: 8 } => 3,
            { Id: 0x39, SubId: 2 } => 2,
            _ => null
        };
        slot.InitializationTail = record switch
        {
            // these native dispatchers return after selecting the state-1 script.
            { Id: AgesInteractionId.Nayru or AgesInteractionId.Ralph or 0x39 or AgesInteractionId.MaleVillager
                or AgesInteractionId.FemaleVillager or AgesInteractionId.OldLady or AgesInteractionId.Ambi
                or AgesInteractionId.ImpaNpc or AgesInteractionId.Zora or AgesInteractionId.Zelda } => NpcInitializationTail.Return,
            // hardhatWorker.s runs its script three times: var03 table, $97, then $eb.
            // The placement already selected the var03 branch.
            { Id: AgesInteractionId.HardhatWorker, SubId: 1 } => NpcInitializationTail.RunScriptTwice,
            // the red dance NPC spends its second state-0 script call writing oamFlags.
            // Its imported pose includes that palette. $97 runs on the next visit.
            { Id: AgesInteractionId.Subrosian, SubId: 2, Var03: 1 } => NpcInitializationTail.Animate,
            { Id: AgesInteractionId.PastGirl or AgesInteractionId.Boy or AgesInteractionId.Boy2 or AgesInteractionId.Soldier
                or AgesInteractionId.MiscMan or AgesInteractionId.MustacheMan or AgesInteractionId.PastGuy or AgesInteractionId.MiscMan2
                or AgesInteractionId.PastOldLady or AgesInteractionId.Subrosian or AgesInteractionId.Rosa } => NpcInitializationTail.RunScript,
            _ => throw new NotSupportedException($"Ages NPC ${record.Id:x2}:${record.SubId:x2} has no generic script entry binding.")
        };
        return slot;
    }

    private void BindVasuShopNpcs(AgesRoomPlacements placements,
        IReadOnlyList<NpcRecord> records)
    {
        if (records.Count != 5)
        {
            throw new InvalidOperationException(
                $"Room 2:ee must contain five Vasu Jewelers actors, got {records.Count}.");
        }

        foreach (NpcRecord record in records)
        {
            RequireNpcImplementation(
                record,
                NpcImplementationClassification.SpecializedNative);
            bool supported = record.Id == InteractionId.Vasu && record.SubId is 0x00 or 0x01 or 0x06 ||
                record.Id == InteractionId.RingHelpBook && record.SubId is 0x00 or 0x01;
            if (!supported)
            {
                throw new InvalidOperationException(
                    $"Unsupported Vasu Jewelers interaction ${record.Id:x2}:${record.SubId:x2}.");
            }
            placements.BindNpc(record, () => new VasuShopNpcRoomEntity(
                NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot), VasuScript ??
                    throw new InvalidOperationException("Vasu script owner was not bound.")));
        }
    }

    private void BindLynnaShop(AgesRoomPlacements placements,
        OracleRoomData room,
        IReadOnlyList<NpcRecord> records)
    {
        using var diagnostics = OracleRoomLoadDiagnostics.Begin("shop-stock", room.Group, room.Id);
        LynnaShopDatabase database = room.Id == 0xfe ? RoomEventSourceData.Shared.AdvanceShop : room.Id == Resources.HiddenShop.Room ? Resources.HiddenShop : Resources.LynnaShop;
        diagnostics?.Mark("database");
        if (records.Count != 1 || records[0].Id != InteractionId.Shopkeeper ||
            records[0].SubId != database.ShopkeeperSubId)
        {
            throw new InvalidOperationException(
                $"Room 2:{room.Id:x2} must contain shopkeeper $46:${database.ShopkeeperSubId:x2}, got {records.Count} NPC records.");
        }

        // the three $47 placements precede $46:$00 in mainData.s. Stock
        // deletion and replacement run from the placement's state0 slot.
        Texture2D[]? priceDigits = null;
        diagnostics?.Mark("stock-selection");
        foreach (ItemRecord placement in database.Placements)
            placements.Bind(placement.Order, 0x47, placement.SubId, () => [CreateItem(placement)]);

        LynnaShopItemRoomEntity CreateItem(ItemRecord placement)
        {
            var item = new ShopItem
            {
                Name = $"ShopItem_{placement.Order}_{placement.SubId:x2}", Visible = false,
                ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex
            };
            item.Place(new(placement, placement.Order, placement.Y, placement.X));

            var entity = new LynnaShopItemRoomEntity(item, _runtimeState, () =>
            {
                StockRecord? selected = database.ResolvePlacement(_saveData, placement, publish: true);
                if (selected is not { } stock) return false;
                priceDigits ??= ShopItem.BuildPriceDigitTextures(room);
                item.Name = $"ShopItem_{stock.Order}_{stock.Item.SubId:x2}";
                item.Initialize(stock, room, priceDigits);
                item.Visible = true;
                return true;
            }, () => ShopRules.GraphicsHeader(room.AssetRoot,
                database.ResolvePlacement(_saveData, placement, publish: false)));

            return entity;
        }

        NpcRecord record = records[0];
        RequireNpcImplementation(
            record,
            NpcImplementationClassification.SpecializedNative);
        placements.BindNpc(record, () => new LynnaShopkeeperRoomEntity(
            NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot), database));

    }

    private void BindTokayShop(AgesRoomPlacements placements,
        IReadOnlyList<NpcRecord> records)
    {
        if (_inventory is null || _saveData is null)
        {
            throw new InvalidOperationException(
                "Room 2:e4 Tokay trading hut requires live inventory and save state.");
        }
        if (records.Count != 1 || records[0] is not { Id: AgesInteractionId.Tokay, SubId: 0x0e })
        {
            throw new InvalidOperationException(
                $"Room 2:e4 must contain Tokay shopkeeper $48:$0e, got {records.Count} NPC records.");
        }

        foreach (TokayShopPlacementRecord placement in Resources.TokayShop.Placements)
            placements.Bind(placement.Order, 0x81, placement.PlacedSubId, () => [CreateStock(placement)]);

        TokayShopItemRoomEntity CreateStock(TokayShopPlacementRecord placement)
        {
            int subId;
            int treasure;
            bool deleteOnInitialization=false;
            if (placement.PlacedSubId == 0)
            {
                if (_saveData.HasGlobalFlag(Resources.TokayShop.BoughtFeatherFlag))
                    deleteOnInitialization=true;
                bool replace = _inventory.HasTreasure(TreasureId.Feather);
                subId = replace ? 2 : 0;
                treasure = replace
                    ? TreasureId.Shovel
                    : TreasureId.Feather;
            }
            else if (placement.PlacedSubId == 1)
            {
                if (_saveData.HasGlobalFlag(Resources.TokayShop.BoughtBraceletFlag))
                    deleteOnInitialization=true;
                bool replace = _inventory.HasTreasure(TreasureId.Bracelet);
                subId = replace ? 3 : 1;
                treasure = replace
                    ? TreasureId.Shovel
                    : TreasureId.Bracelet;
            }
            else
            {
                if (!_saveData.HasGlobalFlag(Resources.TokayShop.BoughtBraceletFlag))
                    deleteOnInitialization=true;
                subId = Math.Clamp(4 + Math.Max(0, _inventory.ShieldLevel - 1), 4, 6);
                treasure = TreasureId.Shield;
            }

            TokayShopPlacementRecord visual = Resources.TokayShop.Visual(subId) with
            {
                Order = placement.Order,
                Y = placement.Y,
                X = placement.X
            };
            var item = new TokayShopItem
            {
                Name = $"TokayShopItem_{placement.Order}_{subId:x2}",
                DeleteOnInitialization=deleteOnInitialization,
                ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex
            };
            item.Initialize(
                visual, placement.PlacedSubId, subId, treasure,
                Resources.TokayShop.ItemCollisionRadius);
            return new TokayShopItemRoomEntity(item, owner, TokayTrading ?? throw new InvalidOperationException("Tokay stock has no native script context."));
        }

        NpcRecord shopkeeper = records[0];
        RequireNpcImplementation(
            shopkeeper, NpcImplementationClassification.SpecializedNative);
        placements.BindNpc(shopkeeper, () =>
        {
            var npc = new TokayCharacter { Name = "TokayShopkeeper" };
            npc.Initialize(shopkeeper, AgesGameContent.AssetRoot);
            ConfigureTokayActor(npc);
            return new TokayNpcRoomEntity(npc, InitializeTokayAccessory, _runtimeState);
        });
    }

    private void InitializeTokayAccessory(TokayCharacter parent)
    {
        var record = parent.Record;
        // tokay.s @initSubid1d checks flag $40 and allocates $63 during the parent's slot visit.
        if (record.SubId == 0x1d && _saveData is not null && _inventory is not null &&
            !_saveData.HasRoomFlag(record.Group, record.Room, OracleSaveData.RoomFlag40) &&
            owner.InteractionSlotAvailable)
        {
            var accessory = new TokayAttachedVisualRoomEntity(parent,
                Resources.TokayNative.Visual(_inventory.ShieldLevel < 2 ? "shield1" : "shield2", record.Group, record.Room),
                new Vector2(0, -12));
            parent.Accessory = accessory;
            parent.SetScriptAnimation(Resources.TokayInteractions.Animation(6));
            owner.AddEntity(accessory);
        }
        if (parent is TokayHoldingItemCharacter { HeldItemVisible: true } holder)
        {
            if (owner.InteractionSlotAvailable)
                owner.AddEntity(new TokayHeldAccessoryRoomEntity(holder, owner));
            else
                holder.RemoveHeldItem();
        }
    }

    private void ConfigureTokayActor(NpcCharacter npc)
    {
        if (_saveData is null || _inventory is null)
            return;

        NpcRecord record = npc.Record;
        if (record.Id == AgesInteractionId.Rosa)
        {
            // rosa.s:@@state0 reads wEssencesObtained directly after the
            // linked-game check; the inventory view may not have refreshed yet.
            bool visible = _saveData.IsLinkedGame &&
                (_saveData.ReadWramByte(AgesWramAddress.wEssencesObtained) & 0x04) == 0;
            npc.SetActive(visible);
            return;
        }
        if (record.Id != AgesInteractionId.Tokay)
            return;

        if (record.SubId is 0x0f or 0x10)
        {
            byte dimitri = _saveData.ReadWramByte(
                Resources.TokayInteractions.DimitriStateAddress);
            npc.SetActive((dimitri & 0x02) == 0 && (_inventory.Essences & 0x04) != 0);
        }
        else if (record.SubId == 0x0b)
        {
            npc.SetActive(
                _saveData.IsLinkedGame &&
                !_inventory.HasTreasure(TreasureId.Shovel) &&
                !_saveData.HasRoomFlag(record.Group, record.Room, OracleSaveData.RoomFlag80));
        }
        else if (record.SubId == 0x07 && _saveData.IsLinkedGame)
        {
            npc.SetActive(false);
        }
        else if (Resources.TokaySeedlingPlot.MatchesNpc(record) &&
            _saveData.HasRoomFlag(record.Group, record.Room, OracleSaveData.RoomFlag80))
        {
            npc.SetStatePosition(npc.Position + new Vector2(
                Resources.TokaySeedlingPlot.Record.PlantedXOffset, 0));
        }

        if (record.SubId is >= 0x06 and <= 0x0a)
        {
            string animation = _saveData.HasRoomFlag(
                record.Group, record.Room, OracleSaveData.RoomFlag40)
                ? Resources.TokayInteractions.Animation(0x02)
                : Resources.TokayInteractions.Animation(0x06);
            npc.SetScriptAnimation(animation);
        }
    }

    private IRoomEntity CreateBlackTowerNpc(NpcRecord record)
    {
        RequireNpcImplementation(
            record,
            NpcImplementationClassification.SpecializedNative);
        NpcCharacter npc = NpcCharacter.CreateFromRecord(record, AgesGameContent.AssetRoot);

        return record switch
        {
            { Id: AgesInteractionId.MaleVillager, SubId: 0x02 } =>
                new BlackTowerBlockingVillagerRoomEntity(npc, Resources.BlackTower),
            { Id: AgesInteractionId.Soldier, SubId: 0x0c } =>
                new BlackTowerSoldierRoomEntity(npc, Resources.BlackTower, _random),
            { Id: AgesInteractionId.PickaxeWorker, SubId: 0x03 } =>
                new PickaxeWorkerRoomEntity(npc, Resources.PickaxeWorker.Record, owner, Resources.BlackTower),
            { Id: AgesInteractionId.HardhatWorker, SubId: 0x00 } =>
                new BlackTowerShovelWorkerRoomEntity(npc, Resources.BlackTower, owner),
            { Id: AgesInteractionId.HardhatWorker, SubId: 0x03 } =>
                new BlackTowerPatrollingWorkerRoomEntity(
                    npc, Resources.BlackTower),
            _ => throw new InvalidOperationException(
                $"Unsupported placed Black Tower interaction " +
                $"${record.Id:x2}:${record.SubId:x2} in room 4:${record.Room:x2}.")
        };
    }

    private void BindRoom149Family(AgesRoomPlacements placements, IReadOnlyList<NpcRecord> records)
    {
        var family = new Room149FamilyInteraction(_saveData, Resources.Room149, owner.RuntimeState);
        Bind(0x3c, 0x0e, family.UpdateBoy, CreateBall);
        Bind(0x3a, 0x0c, family.UpdateFather);
        Bind(0x43, 0x06, family.UpdateObserver);

        void Bind(int id, int subId, Action<NpcCharacter, RoomEntityFrame> update, Action? child = null)
        {
            var matches = records.Where(record => record.Id == id && record.SubId == subId).ToArray();
            if (matches.Length != 1 || records.Count != 3)
                throw new InvalidOperationException($"Room $1:$49 requires three family actors including ${id:x2}:${subId:x2}.");
            var record = matches[0];
            RequireNpcImplementation(record, NpcImplementationClassification.SpecializedNative);
            placements.BindNpc(record, () =>
            {
                var entity = new Room149NpcRoomEntity(NpcCharacter.CreateFromRecord(record, AssetRoot), family, update, child);
                entity.RefreshSaveState();
                return entity;
            });
        }

        void CreateBall()
        {
            if (!owner.InteractionSlotAvailable) return;
            var ball = new Room149Ball { Name = "Room149Ball", ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex };
            ball.Initialize(Resources.Room149.Visual("ball"));
            var entity = new Room149BallRoomEntity(ball, family);
            entity.RefreshSaveState();
            owner.AddEntity(entity);
        }
    }


    private IRoomEntity CreateCuccoAttacker(CuccoAttackerSpawn spawn)
    {
        var attacker = new CuccoAttackerCharacter
        {
            Name = "CuccoAttacker",
            ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex
        };
        attacker.Initialize(enemies.ImportedEnemy(EnemyId.Cucco), _random, spawn.HitCount, owner.ToScreen);
        return new CuccoAttackerRoomEntity(attacker);
    }

    private IRoomEntity CreateKeeseFire(KeeseFireSpawn spawn)
    {
        var fire = new KeeseFirePart { Name = "KeeseFire", ZIndex = ObjectDrawPriority.BehindLinkZIndex };
        fire.Initialize(AgesGameContent.AssetRoot, spawn.Position, spawn.ZHigh, owner.OnSoundRequested);
        return new KeeseFireRoomEntity(fire);
    }

    private IRoomEntity CreatePickaxeDirtChip(PickaxeDirtChipSpawn spawn)
    {
        var debris = new PickaxeDirtChip
        {
            Name = "PickaxeDirtChip"
        };
        debris.Initialize(_runtimeState, Resources.PickaxeWorker.Record, spawn);
        return new PickaxeDirtChipRoomEntity(debris);
    }

    private IRoomEntity CreateDungeonSwitch(DungeonMechanicDatabaseRecord record,OracleRoomData room) =>
        _common.CreateDungeonSwitch(record,room);

    private IRoomEntity CreateSwitchTileToggler(DungeonObjectRecord record,OracleRoomData room) =>
        _common.CreateSwitchTileToggler(record,room);




    private IRoomEntity CreateSubterrorDirt(SubterrorDirtSpawn spawn)
    {
        var dirt = new SubterrorDirtEffect
        {
            Name = "SubterrorDirt",
            ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex
        };
        dirt.Initialize(
            spawn.Position,
            Resources.DungeonVisuals.Visual("subterror-dirt"),
            Resources.DungeonBosses.SubterrorPalettes,
            owner.OnSoundRequested);
        return new DialogueFixedEffectRoomEntityAdapter<SubterrorDirtEffect>(
            dirt, NativeObjectPool.Part);
    }

    private IRoomEntity CreateCutsceneNpc(CutsceneNpcSpawn spawn)
    {
        RequireNpcImplementation(
            spawn.Record,
            NpcImplementationClassification.EventOwned);
        var npc = new NpcCharacter
        {
            Name = spawn.Name,
            ZIndex = ObjectDrawPriority.BehindLinkZIndex
        };
        npc.Initialize(spawn.Record, AgesGameContent.AssetRoot);
        return spawn.GraphicsHeader is { } header
            ? new DeferredCutsceneNpcRoomEntity(npc, _runtimeState, spawn.Talkable, spawn.Solid, header,
                spawn.InitialAnimation ?? throw new InvalidOperationException("Deferred NPC requires its initial animation."),
                fixedVisibleFlags: spawn.FixedVisibleFlags, logicalPosition: spawn.LogicalPosition)
            : new CutsceneNpcRoomEntity(npc, spawn.Talkable, spawn.Solid, spawn.Diagnostics);
    }

    private IRoomEntity? CreateRoom5b6Interaction()
    {
        Room5b6InteractionRecord record = Resources.Room5b6.Record;
        if (_saveData?.HasRoomFlag(
                record.Group,
                record.Room,
                checked((byte)record.ItemRoomFlag)) == true)
        {
            return null;
        }

        var request = new GroundTreasureGrantRequest(
            record.Group,
            record.Room,
            record.Order,
            record.Y,
            record.X,
            record.TreasureObject,
            record.Source)
        {
            VisualOverride = new GroundTreasureVisualOverride(
                record.Sprite,
                record.TileBase,
                record.Palette,
                record.Animation),
            ExpectedTreasureId = record.TreasureId,
            ExpectedSubId = record.TreasureSubId,
            ExpectedObjectParameter = record.TreasureParameter
        };
        return new MiscellaneousTreasureRoomEntity(request.Resolve(_treasures), record.Id,
            record.SubId, record.AnimationIndex, owner);
    }

    private IRoomEntity? CreateRoom2e3Interaction()
    {
        Room2e3InteractionRecord record = Resources.Room2e3.Record;
        if (_saveData?.HasRoomFlag(
                record.Group,
                record.Room,
                checked((byte)record.ItemRoomFlag)) == true)
        {
            return null;
        }

        var request = new GroundTreasureGrantRequest(
            record.Group,
            record.Room,
            record.Order,
            record.Y,
            record.X,
            record.TreasureObject,
            record.Source)
        {
            VisualOverride = new GroundTreasureVisualOverride(
                record.Sprite,
                record.TileBase,
                record.Palette,
                record.Animation),
            ExpectedTreasureId = record.TreasureId,
            ExpectedSubId = record.TreasureSubId,
            ExpectedObjectParameter = record.TreasureParameter
        };
        return new MiscellaneousTreasureRoomEntity(request.Resolve(_treasures), record.Id,
            record.SubId, record.AnimationIndex, owner);
    }

    private void BindRoom5bfInteractions(AgesRoomPlacements placements)
    {
        var state = new LeverState(_runtimeState, AgesWramAddress.wLever1PullDistance);
        var connection = Resources.Room5bf.Records.Single(record => record.Kind == Room5bfInteractionKind.LeverConnection);
        foreach (Room5bfInteractionRecord record in Resources.Room5bf.Records)
            if (record.Kind != Room5bfInteractionKind.LeverConnection)
                placements.Bind(record.Order, record.Id, record.SubId, () => Create(record) is { } actor ? [actor] : []);

        IRoomEntity? Create(Room5bfInteractionRecord record)
        {
            switch (record.Kind)
            {
                case Room5bfInteractionKind.Flippers:
                    if (_saveData?.HasRoomFlag(
                            Resources.Room5bf.Constants.Group,
                            Resources.Room5bf.Constants.Room,
                            checked((byte)Resources.Room5bf.Constants.ItemRoomFlag)) == true)
                    {
                        return null;
                    }
                    var request = new GroundTreasureGrantRequest(
                        Resources.Room5bf.Constants.Group,
                        Resources.Room5bf.Constants.Room,
                        record.Order,
                        record.Y,
                        record.X,
                        "TREASURE_OBJECT_FLIPPERS_00",
                        record.Source)
                    {
                        VisualOverride = new GroundTreasureVisualOverride(
                            record.Sprite,
                            record.TileBase,
                            record.Palette,
                            record.Animations[0]),
                        ExpectedTreasureId = Resources.Room5bf.Constants.TreasureId,
                        ExpectedSubId = Resources.Room5bf.Constants.TreasureSubId,
                        ExpectedObjectParameter =
                            Resources.Room5bf.Constants.TreasureParameter
                    };
                    return new MiscellaneousTreasureRoomEntity(request.Resolve(_treasures), record.Id,
                        record.SubId, record.AnimationIndex, owner);

                case Room5bfInteractionKind.SlidingBlock:
                    var block = Resources.Room5bf.Constants;
                    return new LeverSlidingBlockRoomEntity(record.ToNpcRecord(), _runtimeState, state,
                        new LeverSlidingBlockBehavior(block.BlockRadius, block.DistanceMask,
                            block.DistanceShift, new Vector2(block.SquishX, block.SquishY), block.SquishRange),
                        Resources.Room5bf.BlockPalette);

                case Room5bfInteractionKind.Lever:
                    return new LeverRoomEntity(
                        record.ToNpcRecord(),
                        state,
                        new LeverBehavior(Resources.Room5bf.Constants.LeverLength, Resources.Room5bf.Constants.PullSpeed,
                            Resources.Room5bf.Constants.LeverRadiusY, Resources.Room5bf.Constants.LeverRadiusX,
                            Resources.Room5bf.Constants.LinkYOffset, Resources.Room5bf.Constants.ConnectionStep,
                            Resources.Room5bf.Constants.MoveSound, Resources.Room5bf.Constants.FullSound),
                        owner.OnSoundRequested, parent => owner.TryCreateLeverConnection(parent,
                            () => new LeverConnectionRoomEntity(connection.ToNpcRecord(), connection.Animations,
                                parent, Resources.Room5bf.Constants.ConnectionStep)));

                default:
                    throw new InvalidOperationException(
                        $"Unsupported room 5:bf interaction kind " +
                        $"{record.Kind} from {record.Source}.");
            }
        }
    }

    public IEnumerable<IRoomEntity> CreateTimePortals(int group, OracleRoomData room)
    {
        foreach (var portal in SavedTimePortal(group, room)) yield return portal;
        foreach (PortalRecord record in timePortals.GetRoomPortals(group, room.Id))
            if (owner.InteractionSlotAvailable) yield return CreatePlacedPortal(record, room);
    }

    internal IRoomEntity CreateCutsceneTimePortal(NativeObjectInstruction source, int group, OracleRoomData room)
    {
        if (!source.IsInteraction || source.Id != 0xe1)
            throw new ArgumentException($"{source.Source}: expected a positioned time portal.", nameof(source));
        // Reuse the imported portal presentation for the same position,
        // but the cutscene's own object stream is authoritative for subid.
        var visual = timePortals.GetRoomPortals(group, room.Id).Single(record =>
            record.X == source.X && record.Y == source.Y);
        return CreatePlacedPortal(visual with { SubId = source.SubId }, room);
    }

    private IRoomEntity CreatePlacedPortal(PortalRecord record, OracleRoomData room)
    {
        var portal = new TimePortal { Name = $"TimePortal_{record.SubId:x2}", ZIndex = ObjectDrawPriority.BehindLinkZIndex };
        portal.InitializePlaced(record, room, _saveData,
            owner.ReadPlayingInstrument, owner.OnSoundRequested);
        return new TimePortalRoomEntity(portal, owner.OnTimePortalEntered, owner);
    }

    private IEnumerable<IRoomEntity> SavedTimePortal(int group, OracleRoomData room)
    {
        // checkSpawnTimeportalInteraction resets the room's watcher, even
        // when there is no matching saved portal or the pool is full.
        _runtimeState.SetWramByte(AgesWramAddress.wcddd, 0);
        if (_saveData is not null &&
            _saveData.TimePortalGroup == group &&
            _saveData.TimePortalRoom == room.Id)
        {
            timePortals.ApplyEntryTileReplacement(
                room, _saveData.TimePortalPosition, _animationTick());
            if (owner.InteractionSlotAvailable)
            {
                _runtimeState.SetWramByte(AgesWramAddress.wcddd, 1);
                yield return CreateTemporaryTimePortal(room, PointForPackedPosition(_saveData.TimePortalPosition));
            }
        }
    }

    internal IRoomEntity CreateTemporaryTimePortal(
        OracleRoomData room,
        Vector2 position)
    {
        var portal = new TimePortal
        {
            Name = "TemporaryTimePortal",
            ZIndex = ObjectDrawPriority.BehindLinkZIndex
        };
        portal.InitializeTemporary(timePortals.TemporaryVisual, room, position, _saveData,
            () => _runtimeState.ReadField("wMenuDisabled") != 0);
        return new TimePortalRoomEntity(portal, owner.OnTimePortalEntered, owner);
    }

    private static Vector2 PointForPackedPosition(int position) => new(
        (position & 0x0f) * OracleRoomData.MetatileSize + 8,
        (position >> 4) * OracleRoomData.MetatileSize + 8);

    private bool DungeonEnemyCountIsComplete(int group, OracleRoomData room)
    {
        foreach (RoomObjectRecord source in
            enemies.GetRoomObjects(group, room.Id))
        {
            if (!owner.RoomObjectConditionMet(source))
                continue;
            // objectData flags bit $02 calls decEnemyCounterIfApplicable
            // immediately after allocation, so an omitted count-exempt enemy
            // cannot make the shutter's live count incomplete.
            if ((source.Flags & 0x02) != 0)
                continue;
            EnemyObjectHandlerResolution resolution =
                enemies.EnemyHandlers.Resolve(source);
            switch (resolution.SlotPolicy)
            {
                case EnemyObjectSlotPolicy.RandomEnemy:
                case EnemyObjectSlotPolicy.FixedEnemy:
                case EnemyObjectSlotPolicy.ParameterEnemy:
                    if (!resolution
                        .RequireEnemyHandler(source)
                        .CompletesDungeonEnemyCount)
                    {
                        return false;
                    }
                    break;

            }
        }
        return true;
    }

    private bool DungeonEnemyMechanicsAreSupported(
        IReadOnlyList<DungeonMechanicDatabaseRecord> records,
        int group,
        OracleRoomData room)
    {
        bool hasSupportedNativeBossRecord = false;
        foreach (DungeonObjectRecord native in
            Resources.SpiritsGrave.GetRoomRecords(group, room.Id))
        {
            if (native.Kind is DungeonObjectKind.GiantGhini or
                DungeonObjectKind.PumpkinHead)
            {
                // a completed boss's BeforeEvent record is suppressed by
                // ROOMFLAG_80. That is still a complete zero-enemy stream:
                // the original shutter script sees wNumEnemies == 0 and
                // opens every enemy shutter while the room initializes.
                hasSupportedNativeBossRecord = true;
                break;
            }
        }
        foreach (DungeonObjectRecord native in
            Resources.WingDungeon.GetRoomRecords(group, room.Id))
        {
            if (native.Kind is DungeonObjectKind.HeadThwomp or DungeonObjectKind.Swoop)
            {
                hasSupportedNativeBossRecord = true;
                break;
            }
        }
        foreach (DungeonObjectRecord native in
            Resources.MoonlitGrotto.GetRoomRecords(group, room.Id))
        {
            if (native.Kind is DungeonObjectKind.Subterror or
                DungeonObjectKind.ShadowHag)
            {
                hasSupportedNativeBossRecord = true;
                break;
            }
        }
        foreach (DungeonObjectRecord native in Resources.SkullDungeon.GetRoomRecords(group, room.Id))
            if (native.Kind is DungeonObjectKind.ArmosWarrior or DungeonObjectKind.Eyesoar) hasSupportedNativeBossRecord = true;
        foreach (DungeonObjectRecord native in Resources.CrownDungeon.GetRoomRecords(group, room.Id))
            if (native.Kind is DungeonObjectKind.Smasher or DungeonObjectKind.SmogSentinel) hasSupportedNativeBossRecord = true;
        foreach (DungeonObjectRecord native in Resources.MermaidDungeon.GetRoomRecords(group,room.Id))
            if (native.Kind is DungeonObjectKind.Vire or DungeonObjectKind.Octogon) hasSupportedNativeBossRecord = true;
        foreach (DungeonObjectRecord native in Resources.AncientTomb.GetRoomRecords(group,room.Id))
            if (native.Kind is DungeonObjectKind.BlueStalfos or DungeonObjectKind.Ramrock) hasSupportedNativeBossRecord = true;
        bool hasEnemyCountConsumer = false;
        foreach (DungeonMechanicDatabaseRecord record in records)
        {
            if (record.Id == InteractionId.SnowDebris)
                continue;
            if (record.Id == InteractionId.DoorController || record.Id == InteractionId.PushBlockTrigger ||
                record is { Id: InteractionId.DungeonStuff, SubId: 0x01 })
            {
                hasEnemyCountConsumer = true;
            }
            if (record.Id == InteractionId.DoorController && record.SubId <= 0x07)
                continue;
            if (!record.CountSourceComplete && !hasSupportedNativeBossRecord)
                return false;
        }
        return hasEnemyCountConsumer && DungeonEnemyCountIsComplete(group, room);
    }

    public IRoomEntity CreatePlacedPart(RoomObjectRecord source, OracleRoomData room)
    {
        if (source.Kind!=RoomObjectKind.ReservingPart)
            throw new NotSupportedException($"{source.Source}: parameter PART ${source.Id:x2}:${source.SubId:x2} has no construction binding.");
        Vector2 position=PointForPackedPosition(source.PackedPosition);
        return source.Id switch
        {
            PartId.OwlStatue => _common.CreateOwlStatue(source, room),
            PartId.WallArrowShooter => new WallArrowShooterRoomEntity(source,owner.TryCreateWallArrow),
            0x45 => new FallingBoulderRoomEntity(new FallingBoulder(_runtimeState, source.SubId,position,
                Resources.FallingBoulders,_random,owner.OnSoundRequested,room,owner.ToScreen)),
            0x59 => new BlackTowerFlameRoomEntity(owner,Resources.BlackTowerFlames,source.SubId,position),
            PartId.FallingFire => new FallingFireRoomEntity(owner,Resources.PlacedParts,source.SubId,position),
            PartId.SmallFairy => new SmallFairyRoomEntity(owner,Resources.PlacedParts,position),
            PartId.TriforceStone => (ImpaIntro ?? throw new InvalidOperationException("Triforce stone requires its event owner."))
                .CreateStonePlacement(room, NativeObjectPool.Part, source.Id, source.SubId, position),
            _ => throw new NotSupportedException($"{source.Source}: unsupported placed PART ${source.Id:x2}:${source.SubId:x2}.")
        };
    }

    public IRoomEntity? CreatePlacedEnemy(RoomObjectRecord source, OracleRoomData room, Vector2 position,
        int instance, int killableIndex, EnemyPlacementContext placement)
    {
        return EnemyFactory.CreateOrderedEnemy(enemies.EnemyHandlers.ResolveHandler(source),
            source, room, position, instance, killableIndex, placement);
    }

}

internal sealed record GreenPoofSpawn(Vector2 Position, int Z) : RoomEntitySpawn;

internal sealed record CutsceneNpcSpawn(
    NpcRecord Record,
    string Name,
    bool Talkable = false,
    bool Solid = false,
    byte? GraphicsHeader = null,
    string? InitialAnimation = null,
    int? FixedVisibleFlags = null,
    Func<NpcCharacter, OracleObjectPosition>? LogicalPosition = null,
    Func<NpcCharacter, TasNpcSlotSnapshot>? Diagnostics = null)
    : RoomEntitySpawn;









internal sealed record CuccoAttackerSpawn(int HitCount)
    : RoomEntitySpawn(UpdateThisFrame: true);

internal sealed record SubterrorDirtSpawn(Vector2 Position)
    : RoomEntitySpawn(UpdateThisFrame: true);








internal sealed record PumpkinHeadProjectileSpawn(Vector2 Position, int Angle, int SubId = 0, int ZHigh = 0)
    : RoomEntitySpawn;

internal sealed record HeadThwompProjectileSpawn(
    Vector2 Position,
    HeadThwompProjectileKind Kind,
    int Angle,
    int Speed,
    bool RandomizeLaunch = false) : RoomEntitySpawn(UpdateThisFrame: true);

internal sealed record HeadThwompBoulderSpawn()
    : RoomEntitySpawn(UpdateThisFrame: true);

internal sealed record HeadThwompBombDropSpawn(Vector2 Position)
    : RoomEntitySpawn(UpdateThisFrame: true);

internal sealed record MoonlitGrottoOrbSpawn(int Group, int Room)
    : RoomEntitySpawn;

internal sealed record EnemyClearChestSpawn(
    int Group,
    int Room,
    int PackedPosition)
    : RoomEntitySpawn;

internal sealed record EnemySmallKeyRewardSpawn(
    GroundTreasureGrantRequest Request)
    : RoomEntitySpawn;


internal sealed record GroundTreasureSpawn(GroundTreasureDatabaseRecord Record)
    : RoomEntitySpawn;

internal sealed record GiantGhiniChildSpawn(GiantGhiniBoss Owner, int Index)
    : RoomEntitySpawn(UpdateThisFrame: true);
