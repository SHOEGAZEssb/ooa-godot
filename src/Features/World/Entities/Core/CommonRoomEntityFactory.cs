
namespace Oracles;

internal delegate void ScriptedCompanionUpdate<T>(T body, RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns);

// native content factories delegate common requests here. The manager retains
// allocation, slot order, updates and retirement for both games.
internal sealed class CommonRoomEntityFactory(RoomEntityManager owner, Func<SwordBeamDatabase>? swordBeamSource = null,
    RoomSession? rooms = null, ScriptedCompanionUpdate<RickyCompanionRoomEntity>? rickyScriptedState = null,
    ScriptedCompanionUpdate<DimitriCompanionRoomEntity>? dimitriScriptedState = null,
    ScriptedCompanionUpdate<MooshCompanionRoomEntity>? mooshScriptedState = null,
    Action? onMoldormDeath = null)
{
    private void OnMoldormDeath(MoldormCharacter head)
    {
        owner.KillMoldormRelatedParts(head);
        onMoldormDeath?.Invoke();
    }

    private string AssetRoot => owner.AssetRoot;
    private SwordBeamDatabase? _swordBeam;
    private BreakableTileDatabase? _breakables;
    private PincerBehaviorProfile? _pincer;
    private PiranhaBehaviorProfile? _piranha;
    private ZoraFireDatabase? _zoraFire;
    private DekuScrubEnemyData? _dekuScrub;
    private AnimatedPartDatabase? _beamosBeam;
    private AnimatedPartDatabase? _spikedBall;
    private VolcanoRockData? _volcanoRock;
    private DimitriDatabase? _dimitri;
    private MooshDatabase? _moosh;
    private ExclamationMarkDatabase? _exclamation;
    private RickyDatabase? _ricky;
    private LedgeJumpDatabase? _ledgeJumps;
    private DungeonSpinnerVisualDatabase? _spinner;
    private DungeonInteractionVisual? _roller;
    internal DungeonRollerRoomEntity CreateDungeonRoller(NativeObjectInstruction source, OracleRoomData room) =>
        new(source, room, owner, RequireActiveRoom(room),
            _roller ??= DungeonInteractionVisual.LoadStandalone(AssetRoot, "roller"));
    private DungeonInteractionVisual? _moblinFlag;
    private MovingPlatformDatabase? _platforms;
    private DisappearingPlatformData? _disappearingPlatforms;
    internal DisappearingPlatformRoomEntity CreateDisappearingPlatform(NativeObjectInstruction source) =>
        new(source, _disappearingPlatforms ??= new(AssetRoot), owner);
    private OwlStatueDatabase? _owls;
    internal IRoomEntity CreateOwlStatue(RoomObjectRecord source, OracleRoomData room) =>
        new OwlStatueRoomEntity(source, (_owls ??= new(AssetRoot)).Record(source.SubId), room,
            owner.OnOwlStatueMessageRequested, owner.TryCreateOwlSparkle, owner.AnimationTick);
    internal IRoomEntity CreateMovingPlatform(Vector2 position, int subId, int dungeon) =>
        (_platforms ??= new(AssetRoot)).Create(position, subId, dungeon, owner);
    private MapleEventDatabase? _maple;
    private DungeonEntranceInteractionDatabase? _dungeonEntrances;
    private DungeonEntranceInteractionDatabase DungeonEntrances => _dungeonEntrances ??= new(AssetRoot);
    private DungeonPuzzleDatabase Puzzles => DungeonPuzzleDatabase.For(AssetRoot);

    internal DecorationRoomEntity CreateMoblinFlag(Vector2 position, int subId, int priority,
        Func<bool> keepDestroyed, Action? loadPalette = null)
    {
        if (_moblinFlag is null)
        {
            var row = GeneratedTable.Load(AssetRoot + "objects/moblin_flag_decoration.tsv",
                new("Moblin flag (Ages $80:$01, Seasons $74:$0c)", GeneratedTableKeySemantics.Unique,
                    ["sprite", "tile-base", "palette", "source-grayscale-inverted", "animation", "source"],
                    ["sprite"], headerRequired: true)).SingleRow();
            _moblinFlag = new(AssetRoot, "moblin-flag", [row.RequiredString(0)], row.UnsignedDecimal(1),
                row.Decimal(2, 0, 7), row.Boolean01(3), [row.RequiredString(4)]);
        }
        // Ages decoration.s loads graphics before the destruction guard;
        // Seasons interaction $74:$0c checks the guard first.
        bool ages = OracleAssetPack.GameFor(AssetRoot) == OracleGame.Ages;
        int id = ages ? 0x80 : 0x74;
        byte header = InteractionGraphicsHeaders.For(AssetRoot).Get(id, subId);
        return new(position, subId, _moblinFlag.Value, priority, keepDestroyed, loadPalette,
            () => ages || !keepDestroyed() ? header : null, id);
    }

    internal IRoomEntity CreateMaple(OracleRoomData room)
    {
        if (owner.RuntimeState.SpecialObjectSlotState != (byte)MapleEncounterStage.Initializing)
            throw new NotSupportedException($"code/roomInitialization.s:checkAndSpawnMaple: room ${room.Group:x1}:${room.Id:x2} retains SPECIALOBJECT $0e state ${owner.RuntimeState.SpecialObjectSlotState:x2}; encounter reconstruction is unbound.");
        var maple = new MapleEncounter { Name = "Maple", ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex };
        var actor = new MapleEncounterRoomEntity(maple, owner);
        maple.Initialize(_maple ??= new(AssetRoot), room, owner, spawn => owner.TryCreateSpecialObjectPart(actor, spawn));
        return actor;
    }

    private IRoomEntity CreateMapleDroppedItem(MapleDroppedItemSpawn spawn, OracleRoomData room)
    {
        var item = new MapleDroppedItem
        {
            Name = $"MapleItem_{spawn.Slot}_{spawn.Record.Index:x2}",
            ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex // itemFromMaple.s: visiblec3.
        };
        item.Initialize(spawn.Record, spawn.Encounter, room, owner.Random, spawn.Slot,
            spawn.SourcePosition, spawn.SourceZFixed, owner.OnMapleItemCollected, owner.RuntimeState);
        spawn.Encounter.Register(item);
        return new MapleDroppedItemRoomEntity(item, owner);
    }

    private IRoomEntity CreateMapleTouchingBook(MapleTouchingBookSpawn spawn, OracleRoomData room) =>
        new MapleTouchingBookRoomEntity(spawn, owner.RuntimeState, owner.OnSoundRequested,
            position => owner.TryCreateGroundTreasure(new(room.Group, room.Id, 0,
                (int)position.Y, (int)position.X, "TREASURE_OBJECT_TRADEITEM_09",
                "touchingBook.s:@state7 createTreasure TREASURE_TRADEITEM,$09")
            {
                ExpectedTreasureId = TreasureId.TradeItem, ExpectedSubId = 0x09,
                ExpectedObjectParameter = 0x09
            }));

    internal DungeonSpinnerRoomEntity CreateSpinner(DungeonObjectRecord record) =>
        new(record, owner, (_spinner ??= new(AssetRoot)).Visual);

    internal DungeonSpinnerRoomEntity CreateSpinner(DungeonSpinnerPlacement placement) =>
        new(placement, owner, (_spinner ??= new(AssetRoot)).Visual);

    internal EnemyClearChestRoomEntity CreateEnemyClearChest(DungeonMechanicDatabaseRecord record)=>
        new(record,Puzzles,owner,rooms??throw new InvalidOperationException("INTERAC$12:$02 requires its active room session."));

    internal PushBlockTriggerRoomEntity CreatePushBlockTrigger(DungeonMechanicDatabaseRecord record, OracleRoomData room) =>
        new(record, room, Puzzles, () => owner.RoomEnemyCount, owner.AnimationTick,
            owner.ClearRoomEnemyCount, owner.IsOutgoingEntity);

    internal DungeonTriggerChestScriptRoomEntity CreateTriggerChest(NativeObjectInstruction source,OracleRoomData room)=>
        new(new(source.X,source.Y),owner.RuntimeState,1,Puzzles.ChestPuffWait,()=>owner.ActiveTriggers,
            ()=>owner.SaveData?.HasRoomFlag(room.Group,room.Id,OracleSaveData.RoomFlagItem)==true,
            owner.IsScriptTextActive,owner.OnSoundRequested,()=>SetPuzzleTile(room,(byte)room.GetPackedPosition(new(source.X,source.Y)),ChestDatabase.ClosedTile), subId: source.SubId);

    internal IRoomEntity? TryCreateStreamInteraction(NativeObjectInstruction source, OracleRoomData room, EnemyPlacementContext placement,LightableTorchState torches) =>
        source switch
        {
            { Id: InteractionId.Roller, SubId: <= 2 } => CreateDungeonRoller(source, room),
            {Id:InteractionId.SwitchTileToggler}=>CreateSwitchTileToggler(new(room.Group,room.Id,source.Address,
                DungeonObjectKind.SwitchTileToggler,source.Id,source.SubId,source.Y,source.X,DungeonObjectCondition.Always,source.Source),room),
            {Id:0x7e,SubId:0}=>CreateMinibossPortal(new(room.Group,room.Id,source.Address,
                DungeonEntranceInteractionDatabaseObjectKind.MinibossPortal,source.Id,source.SubId,source.Y,source.X,
                RequireActiveRoom(room).CurrentDungeonIndex,source.Source)),
            {Id:InteractionId.DungeonStuff,SubId:1}=>CreateEnemySmallKey(source,room),
            {Id:InteractionId.DungeonStuff,SubId:2}=>CreateEnemyClearChest(
                StreamMechanic(source,room,room.GetPackedPosition(new(source.X,source.Y)))),
            { Id:InteractionId.StatueEyeball, SubId:1 } =>
                new StatueEyeballSpawnerRoomEntity(room,DungeonEntrances,owner.TryCreateStatueEyeball),
            { Id:0x79 } => CreateMovingPlatform(new(source.X, source.Y), source.SubId, RequireActiveRoom(room).CurrentDungeonIndex),
            { Id:0x7d, SubId:0 or 1 } => CreateSpinner(new DungeonObjectRecord(room.Group, room.Id, 0, DungeonObjectKind.Spinner, source.Id, source.SubId,
                source.Y, source.X, DungeonObjectCondition.Always, source.Source, source.Var03)),
            { Id:0x9f, SubId:0 } => CreateExclamation(new(new(source.X,source.Y),Duration:0,PlaySound:false),room),
            { Id:0x05, SubId:0 } => CreatePuff(new(new(source.X,source.Y),SoundId.SndPoof)),
            { Id:0x08, SubId:0 } => CreateKillPuff(new(new(source.X,source.Y))),
            { Id:InteractionId.PushBlockTrigger, SubId:1 } => CreatePushBlockTrigger(
                StreamMechanic(source,room,room.GetPackedPosition(new(source.X,source.Y))),room),
            {Id:InteractionId.CreateObjectAtEachTileIndex,SubId:8}=>new LightableTorchScannerRoomEntity(
                StreamMechanic(source,room,source.Y),room,torches,LightableTorchDatabase.For(AssetRoot),owner.TryCreateLightableTorch),
            {Id:InteractionId.CreateObjectAtEachTileIndex,SubId:4,Y:0x0f} =>
                new RespawnableBushScannerRoomEntity(StreamMechanic(source,room,source.Y),room,owner.TryCreatePart),
            { Id:InteractionId.DoorController, SubId:0 or >=4 and <=0x0b or >=0x10 and <=0x17 } => new DungeonDoorRoomEntity(
                owner.RuntimeState, StreamMechanic(source,room,source.Y),room,Puzzles,()=>owner.RoomEnemyCount,owner.TriggerIsActive,
                owner.ToScreen,owner.AnimationTick,owner.OnSoundRequested,placement,true,
                (position,tile)=>SetPuzzleTile(room,position,tile),owner.UpdateBossShutterSignal,
                owner.IsScriptTextActive,owner.IsOutgoingEntity,()=>owner.DoorPaletteFadeActive,()=>torches.LitCount,
                () => owner.RuntimeState.SetWramByte(0xcfc0, (byte)(owner.RuntimeState.ReadWramByte(0xcfc0) ^ 1))),
            { Id:InteractionId.DungeonStuff, SubId:4 } => new EnemyClearStairsRoomEntity(
                StreamMechanic(source,room,0),room,Puzzles,owner.SaveData ?? throw new InvalidOperationException("Dungeon stairs require their save owner."),()=>owner.RoomEnemyCount,
                owner.AnimationTick,owner.OnSoundRequested,owner.TryCreatePuzzlePuff),
            _ => null
        };

    internal MinibossPortalRoomEntity CreateMinibossPortal(PlacementRecord placement)
    {
        var portal=new MinibossPortal();portal.Initialize(DungeonEntrances);
        return new(portal,placement,DungeonEntrances,owner.SaveData,owner.OnRoomWarpRequested,
            owner.OnSoundRequested,owner.IsOutgoingEntity,owner.RuntimeState);
    }

    internal RoomEntitySpawn? ReconstructAnimal(ActiveCompanion active, int group, int room)
    {
        bool riding = CompanionRuntimeState.ControlsLink(owner.RuntimeState);
        return active.Id switch
        {
            SpecialObjectId.Ricky or SpecialObjectId.Dimitri or SpecialObjectId.Moosh
                when owner.RuntimeState.SpecialObjectSlotState == AnimalCompanionState.Initializing =>
                new CompanionInitializationSpawn(active.Id, active.Position),
            SpecialObjectId.Ricky => new RickyCompanionSpawn(active.Position, active.Direction, group, room, Riding: riding),
            SpecialObjectId.Dimitri => new DimitriCompanionSpawn(active.Position, active.Direction, group, room, Riding: riding),
            SpecialObjectId.Moosh => new MooshCompanionSpawn(active.Position, active.Direction, group, room, Riding: riding),
            _ => null // Other users of $d100 have their own room bindings.
        };
    }

    internal IEnumerable<IRoomEntity> CreateStaticRoomEntities(OracleRoomData room)
    {
        if(!owner.ScreenTransitionActive && owner.SpecialObjectPresentationAvailable &&
            MinecartRuntimeState.TryGetRide(owner.RuntimeState,room.Id,out _))yield return CreateMinecartBody(room);
    }

    internal IRoomEntity CreateStaticObject(StaticObjectRecord source,OracleRoomData room)=>
        source.Type==3 && (source.Id&0x7f)==0x16
            ?CreateMinecartInteraction(new(new(source.X,source.Y),source.Slot,source.SubId,(source.Id&0x80)!=0?3:1),room)
            :throw new NotSupportedException($"{source.Source}: {AssetRoot} static type${source.Type:x2}, ID${source.Id:x2}:${source.SubId:x2} has no content binding.");

    private MinecartInteractionRoomEntity CreateMinecartInteraction(MinecartInteractionSpawn spawn,OracleRoomData room)=>
        new(spawn,room,owner.RuntimeState,MinecartData.For(AssetRoot).Visual,owner);

    private MinecartRoomEntity CreateMinecartBody(OracleRoomData room)
    {
        var active=CompanionRuntimeState.Read(owner.RuntimeState);
        return new(new(-1,room.Id,active.Y,active.X,active.Direction,true),room,owner.RuntimeState,
            MinecartData.For(AssetRoot).Visual,owner.OnSoundRequested,owner);
    }

    internal IEnumerable<IRoomEntity> CreateMinecartShutterControllers(OracleRoomData room,EnemyPlacementContext placement)
    {
        // The layout substitution and auto-close object share the caller gate.
        // commonTileSubstitutions.s additionally checks TILESETFLAG_DUNGEON
        // for the Ages auto-shutter interaction.
        if(!DungeonShutterEntry.AppliesToRoom(room, rooms?.GetDungeonIndex(room.Group,room.Id) ?? -1) ||
            owner.RuntimeState.Game==OracleGame.Ages && (room.TilesetFlags&(int)TilesetFlags.Dungeon)==0)yield break;
        for(int y=room.HeightInTiles-1;y>=0;y--)
        for(int x=room.WidthInTiles-1;x>=0;x--)
        {
            int packed=(y<<4)|x;
            if(packed==0)continue;
            int tile=room.GetOriginalMetatile(new(x*16+8,y*16+8));
            if(tile is <DungeonShutterEntry.FirstMinecartShutterTile or >DungeonShutterEntry.LastMinecartShutterTile)continue;
            if(placement.Kind==EnemyPlacementEntryKind.Scrolling &&
                !DungeonShutterEntry.FacesScrollingEntry(placement,tile-DungeonShutterEntry.FirstMinecartShutterTile))continue;
            if(owner.InteractionSlotAvailable)yield return CreateMinecartShutter(packed,tile,false,room);
        }
    }

    private MinecartShutterRoomEntity CreateMinecartShutter(int packed,int tile,bool opener,OracleRoomData room)=>
        new(packed,tile,opener,room,Puzzles,owner.ToScreen,owner.AnimationTick,owner.OnSoundRequested,
            (position,replacement)=>SetPuzzleTile(room,position,replacement),owner.UpdateBossShutterSignal,
            ()=>owner.DoorPaletteFadeActive,owner.IsScriptTextActive,owner.RuntimeState);

    private EnemySmallKeyRoomEntity CreateEnemySmallKey(NativeObjectInstruction source,OracleRoomData room)
    {
        var record=new DungeonObjectRecord(room.Group,room.Id,source.Address,DungeonObjectKind.EnemySmallKey,
            source.Id,source.SubId,source.Y,source.X,DungeonObjectCondition.ItemClear,source.Source);
        return new(owner, FallingSmallKey(record));
    }

    internal static GroundTreasureGrantRequest FallingSmallKey(DungeonObjectRecord record)=>
        new(record.Group,record.Room,record.Order,record.Y,record.X,"TREASURE_OBJECT_SMALL_KEY_01",record.Source)
        {
            SpawnMode=TreasureSpawnMode.FromScreenTop,GrabMode=TreasureGrabMode.NoChange,SpawnDelayFrames=40,
            BounceCount=2,Gravity=0x10,BounceSpeed=-0xaa,SpawnSound=SoundId.SndSolvePuzzle,
            LandingSound=SoundId.SndDropEssence,InitialZAboveScreen=true,
            ExpectedTreasureId=0x30,ExpectedSubId=1
        };

    private static DungeonMechanicDatabaseRecord StreamMechanic(NativeObjectInstruction source,OracleRoomData room,int position) =>
        new(room.Group,room.Id,source.Address,source.Id,source.SubId,position,source.X,TriggerPredicate.None,true);

    internal OverworldSwitchBridge CreateSwitchBridge(DungeonMechanicDatabaseRecord placement, OracleRoomData room)
    {
        string program = placement.SubId switch
        {
            OverworldSwitchBridge.Nuun => "nuun_bridge_commands",
            OverworldSwitchBridge.Natzu => "natzu_bridge_commands",
            _ => throw new NotSupportedException($"INTERAC $6b:${placement.SubId:x2} has no bridge script.")
        };
        return new(placement, owner.SaveData ?? throw new InvalidOperationException("Switch bridge requires live save state."),
            owner.RuntimeState, new SimpleScriptRunner(room, program, owner.AnimationTick, owner.OnRoomTileChanged,
                owner.OnSoundRequested, (position, tile) => RequireActiveRoom(room).TrySetTile(position, tile)));
    }

    internal DungeonSwitchRoomEntity CreateDungeonSwitch(DungeonMechanicDatabaseRecord record,OracleRoomData room)=>
        new(record,room,DungeonSwitchDatabase.For(AssetRoot),owner.RuntimeState,owner.AnimationTick,
            owner.OnRoomTileChanged,owner.OnSoundRequested,(position,tile)=>SetPuzzleTile(room,position,tile),owner.SaveData);

    internal SwitchTileTogglerRoomEntity CreateSwitchTileToggler(DungeonObjectRecord record,OracleRoomData room)=>
        new(record,DungeonSwitchDatabase.For(AssetRoot),owner.RuntimeState,owner.OnRoomTileChanged,
            (position,tile)=>SetPuzzleTile(room,position,tile));

    private RoomSession RequireActiveRoom(OracleRoomData room) => rooms is not null && ReferenceEquals(rooms.CurrentRoom,room)
        ?rooms:throw new InvalidOperationException($"{AssetRoot}: native tile mutation requires its active room session.");

    internal bool SetPuzzleTile(OracleRoomData room,byte position,byte tile) =>
        owner.TryWriteQueuedRoomTile(RequireActiveRoom(room), position, tile);

    internal IRoomEntity? TryCreatePlacedPart(RoomObjectRecord source,OracleRoomData room) => source.Id==PartId.OwlStatue
        ?CreateOwlStatue(source, room):source.Id==PartId.Orb
        ?new DungeonOrbRoomEntity(source.Group,source.Room,source.PackedPosition,
            1 << (source.SubId & PartOrbDatabase.For(AssetRoot).SubidMask),SoundId.SndSwitch,
            PartOrbDatabase.For(AssetRoot).Visual,room,owner.RuntimeState,()=>owner.FrameCounter,owner.OnSoundRequested, nativeSubId: source.SubId)
        :source.Id==PartId.SmallFairy
        ?new SmallFairyRoomEntity(owner,owner.FireParts,new((source.PackedPosition&15)*16+8,(source.PackedPosition>>4)*16+8))
        :source.Id==PartId.WallArrowShooter
        ?new WallArrowShooterRoomEntity(AssetRoot,source,owner.TryCreateWallArrow)
        :source.Id==PartId.MovingOrb
        ?new MovingOrbRoomEntity(new(source.Group, source.Room, source.Order, DungeonObjectKind.MovingOrb,
            source.Id, source.SubId, source.Y, source.X, DungeonObjectCondition.Always, source.Source, source.Var03),
            PartOrbDatabase.For(AssetRoot).Visual, owner.RuntimeState, owner.OnSoundRequested, SoundId.SndSwitch)
        :source.Id==PartId.Switch
        ?CreateDungeonSwitch(new(source.Group,source.Room,source.Order,source.Id,source.SubId,source.PackedPosition,
            0,TriggerPredicate.None,true),room):source.Id==PartId.Button
        ?new GroundButtonRoomEntity(new(source.Group,source.Room,source.Order,source.Id,source.SubId,source.PackedPosition,
            0,TriggerPredicate.None,true),room,Puzzles,owner.SetTrigger,
            (position,tile)=>SetPuzzleTile(room,position,tile),owner.OnSoundRequested, owner)
        :null;

    internal void ValidateDebugMinecarts(OracleRuntimeState memory)
    {
        for (int slot = 2; slot < 16; slot++)
        {
            int at = NativeObjectSlotBytes.AddressForPool(NativeObjectPool.Interaction, slot);
            if (memory.ReadWramByte(at) != 0 && memory.ReadWramByte(at + 1) == 0x16 &&
                !MinecartInteractionRoomEntity.CanReconstruct(memory, slot, MinecartData.For(owner.AssetRoot)))
                throw new NotSupportedException($"INTERAC $16 slot${at:x4} state${memory.ReadWramByte(at + 4):x2}: native debug reconstruction is unsupported.");
        }
    }

    internal bool CanReconstructDebugSpecialObject(OracleRuntimeState memory, int group, int room)
    {
        if (memory.ReadWramByte(0xd101) == SpecialObjectId.Minecart)
            return memory.ReadField("wLinkObjectIndex") == 0xd1 && (group >= 4 || rooms?.GetDungeonIndex(group, room) >= 0) &&
                MinecartRoomEntity.CanReconstruct(memory, MinecartData.For(owner.AssetRoot));
        return CanReconstructCompanion(memory);
    }

    private bool CanReconstructCompanion(OracleRuntimeState memory)
    {
        // shortcut: offscreen projection and rider $32 retain unsaved presentation history; admit them when that history is captured.
        int id=memory.ReadWramByte(0xd101),state=memory.SpecialObjectSlotState,link=memory.ReadField("wLinkObjectIndex");
        return id is >= SpecialObjectId.Ricky and <= SpecialObjectId.Moosh && state is AnimalCompanionState.WaitingForMount or AnimalCompanionState.Riding &&
            memory.ReadWramByte(0xd105)==0 && memory.ReadWramByte(0xd10e)==0 && memory.ReadWramByte(0xd10f)==0 &&
            memory.ReadWramByte(0xd10b)<248 && memory.ReadWramByte(0xd10d)<248 &&
            memory.ReadWramByte(0xd108)<4 && link is 0xd0 or 0xd1 && (state == AnimalCompanionState.Riding)==(link==0xd1) &&
            (state != AnimalCompanionState.Riding || (memory.ReadWramByte(0xd121)&0x3f)<0x32) &&
            CompanionNativeAnimationDatabase.For(AssetRoot).CanRestorePresentation(memory);
    }

    private IRoomEntity CreateStalfosBone(StalfosBoneSpawn spawn, OracleRoomData room)
    {
        var bone = new StalfosBoneProjectile(owner.RuntimeState) { Name = "StalfosBone", ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex };
        bone.Initialize(StalfosBoneRecord.Load(AssetRoot), room, spawn.Position, owner.ToScreen, spawn.ZHigh);
        return new StalfosBoneRoomEntity(bone);
    }

    private IRoomEntity CreateKeeseFire(KeeseFireSpawn spawn)
    {
        var fire = new KeeseFirePart { Name = "KeeseFire", ZIndex = ObjectDrawPriority.BehindLinkZIndex };
        fire.Initialize(AssetRoot, spawn.Position, spawn.ZHigh, owner.OnSoundRequested);
        return new KeeseFireRoomEntity(fire);
    }

    internal IRoomEntity? TryCreate(RoomEntitySpawn spawn, OracleRoomData room) => spawn switch
    {
        KeeseFireSpawn fire => CreateKeeseFire(fire),
        SpikedBallSpawn ball => new SpikedBallRoomEntity(ball.Part, ball.Sound),
        VireProjectileSpawn shot => new VireProjectileRoomEntity(new VireProjectile(VireData.For(AssetRoot).Visual,
            room, owner.RuntimeState, shot, owner.ReadNativeEnemyHealth, owner.TryCreateVireProjectile, owner.PartSlots.CanAllocate,
            owner.TryCreateTransformationPuff, owner.InteractionAnimationParameter, owner.TryCreatePuzzlePuff), owner.OnSoundRequested),
        StalfosBoneSpawn bone => CreateStalfosBone(bone, room),
        SwitchTileTogglerSpawn toggle => CreateSwitchTileToggler(new(room.Group, room.Id, toggle.PackedPosition,
            DungeonObjectKind.SwitchTileToggler, InteractionId.SwitchTileToggler, toggle.Mask,
            toggle.PackedPosition, toggle.TableIndex, DungeonObjectCondition.Always, toggle.Source), room),
        InteractionExplosionSpawn explosion => CreateInteractionExplosion(explosion),
        BridgeSpawnerSpawn bridge => new BridgeSpawnerRoomEntity(bridge, room, Puzzles,
            owner.OnRoomTileChanged, owner.OnSoundRequested, (position, tile) => RequireActiveRoom(room).TrySetTile(position, tile)),
        OwlStatueSparkleSpawn sparkle => CreateInteractionSparkle(sparkle.Position, 0, sparkle.Visual, sparkle.SubId),
        InteractionSparkleSpawn sparkle => CreateInteractionSparkle(sparkle.Position, sparkle.SourceAngle, sparkle.Visual, sparkle.Subid, sparkle.ZHigh, sparkle.SpeedX, sparkle.SpeedY),
        MovingPlatformSpawn platform => CreateMovingPlatform(platform.Position, platform.SubId, RequireActiveRoom(room).CurrentDungeonIndex),
        MapleDroppedItemSpawn item => CreateMapleDroppedItem(item, room),
        MapleTouchingBookSpawn book => CreateMapleTouchingBook(book, room),
        MapleLonLonEggSpawn egg => new MapleLonLonEggRoomEntity(egg, owner),
        BossDeathExplosionSpawn explosion => CreateBossDeathExplosion(explosion),
        VolcanoRockSpawn rock => new VolcanoRockRoomEntity(new VolcanoRock(rock.Position,
            _volcanoRock ??= new(AssetRoot), room, owner.Random, owner.OnSoundRequested, owner.ToScreen, rock.Kind, owner.RuntimeState)),
        BossShadowSpawn shadow => CreateBossShadow(shadow),
        MinibossPortalSpawn => CreateMinibossPortal(new(room.Group,room.Id,0,
            DungeonEntranceInteractionDatabaseObjectKind.MinibossPortal,0x7e,0,0,0,RequireActiveRoom(room).CurrentDungeonIndex,
            "dungeonScript_minibossDeath:spawninteraction INTERAC_MINIBOSS_PORTAL,$00,$00,$00")),
        MoblinBoomerangSpawn boomerang=>new MoblinBoomerangRoomEntity(new MoblinBoomerangProjectile(
            boomerang.Owner,room,boomerang.Position,boomerang.Angle,BoomerangMoblinDatabase.For(AssetRoot).Visual,owner.RuntimeState,NativeEnemyAddress(boomerang.Owner))
            {Name="MoblinBoomerang",ZIndex=ObjectDrawPriority.InFrontOfLinkZIndex}),
        MinecartBodySpawn=>CreateMinecartBody(room),
        DungeonSwitchSpawn button=>CreateDungeonSwitch(button.Record,room),
        MinecartInteractionSpawn cart=>CreateMinecartInteraction(cart,room),
        MinecartShutterOpenSpawn shutter=>CreateMinecartShutter(shutter.PackedPosition,shutter.ClosedTile,true,room),
        LightableTorchSpawn torch=>new LightableTorchRoomEntity(torch.State,torch.PackedPosition,
            LightableTorchDatabase.For(AssetRoot),owner.OnSoundRequested,(position,tile)=>SetPuzzleTile(room,position,tile),
            room.Group, torch.SubId, torch.Counter2),
        FireballShooterChildSpawn shooter => shooter.Parent.CreateChild(shooter.Position, shooter.TimingIndex),
        RespawnableBushSpawn bush => new RespawnableBushRoomEntity(bush.PackedPosition, bush.DropSubId,
            room, Puzzles, owner.Random, owner.AnimationTick, owner.OnRoomTileChanged),
        StatueEyeballSpawn { Puzzle:false } eye => CreateStatueEyeball(eye.Position),
        EraOrSeasonInfoSpawn => CreateRoomInfo(),
        DungeonKeyUseSpawn key => CreateDungeonKeyUse(key),
        OverworldKeyUseSpawn key => CreateOverworldKeyUse(key),
        EnemySwordSpawn sword => new EnemySwordRoomEntity(sword.Parent, sword.SoundRequested, sword.ParentCollisionAllowed, NativeEnemyAddress(sword.Parent)),
        WizzrobeProjectileSpawn shot => new WizzrobeProjectileRoomEntity(
            new WizzrobeProjectile(EnemyWeaponTables.For(AssetRoot).WizzrobeProjectile, room, owner.RuntimeState,
                shot.Position, shot.Angle, shot.ZHigh), () => -owner.ToScreen(Vector2.Zero), owner.OnSoundRequested),
        LynelBeamSpawn shot => new LynelBeamRoomEntity(EnemyWeaponTables.For(AssetRoot).LynelBeam, shot, owner),
        GhiniSpawn ghini => CreateNativeEnemy(new(AssetRoot,EnemyId.Ghini,ghini.SubId,
            ObjectCollisionDatabase.For(AssetRoot).EnemyMode(EnemyId.Ghini),0,0,ghini.Source),room,ghini.Position,ghini.Name),
        RickyCompanionSpawn ricky => CreateRicky(ricky,room),
        RickyPunchAttackSpawn punch => new RickyPunchAttackRoomEntity(punch,(_ricky??=new(AssetRoot)).Behavior,
            CreateCompanionTileBreaker(punch.Group,punch.Room,room)),
        RickyTornadoSpawn tornado => new RickyTornadoRoomEntity(tornado,(_ricky??=new(AssetRoot)).Behavior,room,
            CreateCompanionTileBreaker(tornado.Group,tornado.Room,room),owner.RuntimeState),
        RickyTileBreakSpawn tileBreak => new RickyTileBreakRoomEntity(tileBreak,CreateCompanionTileBreaker(tileBreak.Group,tileBreak.Room,room)),
        DimitriCompanionSpawn dimitri => CreateDimitri(dimitri,room),
        DimitriMouthSpawn mouth => new DimitriMouthRoomEntity(CreateCompanionTileBreaker(mouth.Group,room.Id,room),_dimitri??=new(AssetRoot),owner.RuntimeState),
        MooshCompanionSpawn moosh => CreateMoosh(moosh,room),
        MooshStompAttackSpawn stomp => CreateMooshStomp(stomp,room),
        ExclamationMarkSpawn mark => CreateExclamation(mark,room),
        MooshHoverExclamationSpawn mark => CreateMooshHoverExclamation(mark,room),
        GroundTreasureRecordSpawn treasure => CreateGroundTreasure(treasure,room),
        GroundTreasureGrantSpawn treasure => CreateGroundTreasure(new(treasure.Request.Resolve(TreasureDatabase.For(AssetRoot)),treasure.ZHigh),room,hideUntilFirstUpdate:true),
        GelSpawn gel => CreateNativeEnemy(new(AssetRoot,EnemyId.Gel,0,
            ObjectCollisionDatabase.For(AssetRoot).EnemyMode(EnemyId.Gel),0,gel.KillableEnemyIndex,"zol.s:split"),room,gel.Position,gel.Name),
        GrassDebrisSpawn grass => CreateGrass(grass),
        RockDebrisSpawn rock => CreateRock(rock),
        EnemySplashSpawn splash => CreateSplash(splash),
        SwordBeamSpawn beam => CreateBeam(beam,room),
        SwordBeamClinkSpawn clink => CreateClink(clink.Position,0,"SwordBeamClink",false,0x81),
        SwordWallClinkSpawn clink => CreateClink(clink.Position,clink.ZHigh,"SwordWallClink",clink.PlaySound,(clink.Flickers?1:0)|(clink.PlaySound?0:0x80)),
        MoldormChildSpawn child => child.Spawner.CreateChild(child.SubId),
        EnemyClinkSpawn clink => CreateEnemyClink(clink),
        ArmosSpawn armos => CreateArmos(armos, room),
        FlyingTileSpawn tile => CreateFlyingTile(tile, room),
        ArmosSpawnerSpawn spawner => new ArmosSpawnerRoomEntity(room, spawner.SourceTile, spawner.ReplacementTile,
            owner.Random, owner.CanAllocateEnemies, spawner.Blue),
        ItemDropSpawn drop => CreateDrop(drop, room),
        FallingDownHoleSpawn hole => CreateHole(hole),
        EnemyDeathPuffSpawn puff => CreateDeathPuff(puff),
        BombSpawn bomb => CreateBomb(bomb,room),
        BombchuSpawn bombchu => CreateBombchu(bombchu,room),
        BoomerangSpawn boomerang => new BoomerangRoomEntity(new BoomerangItem(owner.RuntimeState, room, boomerang.Position,
            boomerang.Angle, boomerang.ZHigh, () => RingEffects.BoomerangDamage(BoomerangDatabase.For(AssetRoot, boomerang.SubId).Damage,
                owner.Inventory ?? throw new InvalidOperationException("ITEM$06 requires the live inventory ring owner.")),
            owner.OnSoundRequested, owner.TryCreateItemCollisionClink, boomerang.SubId, boomerang.ParentSlot, boomerang.BreakTile)
            { Name = "Boomerang", ZIndex = ObjectDrawPriority.BehindLinkZIndex }),
        EmberSeedSpawn seed => CreateSeed(seed,room),
        BurningEnemySpawn burn => CreateBurningEnemy(burn),
        BeamosBeamSpawn beam => new BeamosBeamRoomEntity(new BeamosBeamPart(beam,
            _beamosBeam ??= AnimatedPartDatabase.Beam(AssetRoot), room, owner.RuntimeState)),
        OctorokRockSpawn rock => CreateRock(rock, room),
        DekuScrubShotSpawn shot => new DekuScrubProjectile(shot, room, owner),
        EnemyArrowSpawn arrow => CreateArrow(arrow, room),
        PuzzlePuffSpawn puff => CreatePuff(puff),
        FountainFairyHeartSpawn heart => heart.Owner.CreateHeart(),
        KillEnemyPuffSpawn puff => CreateKillPuff(puff),
        SnowDebrisSpawn snow => CreateSnow(snow),
        ShovelDebrisSpawn shovel => CreateShovelDebris(shovel),
        SideScrollBubbleSpawn bubble => new SideScrollBubbleRoomEntity(bubble.Position,room,owner.Random,owner.RuntimeState),
        DiggingEnemySpawn dug => CreateNativeEnemy(owner.DiggingEnemies.Enemy(dug.Roll,dug.SubId,room.TilesetFlags),
            room,dug.Position,$"DugEnemy_{dug.SubId:x2}"),
        ZoraFireSpawn fire => new ZoraFireRoomEntity(new ZoraFireProjectile(fire,_zoraFire ??= new(AssetRoot),
            owner.ToScreen,owner.RuntimeState) { Name = "ZoraFire", ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex }),
        _ => null
    };

    private IRoomEntity CreateStatueEyeball(Vector2 position)
    {
        var eye = new StatueEyeball();
        eye.Initialize(position,DungeonEntrances);
        return new StatueEyeballRoomEntity(eye, owner);
    }

    private static IRoomEntity CreateOverworldKeyUse(OverworldKeyUseSpawn spawn)
    {
        var effect = new OverworldKeyUseEffect
        {
            Name = "OverworldKeyUse",
            ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex // overworldKeySprite.s: visible80.
        };
        effect.Initialize(spawn.Position, spawn.Visual, spawn.Constants);
        // overworldKeySprite.s sets enabled bit 7 before the keyhole can freeze interactions.
        return new AlwaysUpdateFixedEffectRoomEntityAdapter<OverworldKeyUseEffect>(effect, NativeObjectPool.Interaction,
            () => effect.State == 0 ? InteractionGraphicsHeaders.For(spawn.Visual.AssetRoot)
                .Get(InteractionId.OverworldKeySprite, effect.SubId) : null);
    }

    private IRoomEntity CreateDimitri(DimitriCompanionSpawn spawn,OracleRoomData room)
    {
        if(owner.RuntimeState.SpecialObjectSlotState == AnimalCompanionState.Initializing)
            throw new InvalidOperationException($"dimitri.s: {owner.RuntimeState.Game} state$00 requires its game-native initialization owner.");
        return new DimitriCompanionRoomEntity(spawn,room,_dimitri??=new(AssetRoot),
            owner.SaveData??throw new InvalidOperationException("SPECIALOBJECT $0c requires the live save owner."),
            owner.RuntimeState,owner.OnSoundRequested,destination=>CreateCompanionTileBreaker(spawn.Group,destination.Id,destination),owner.ReinitializeCompanion,dimitriScriptedState);
    }

    internal RickyCompanionRoomEntity CreateRicky(RickyCompanionSpawn spawn,OracleRoomData room) => new(
        spawn,room,_ricky??=new(AssetRoot),owner.SaveData,owner.RuntimeState,owner.Random,
        _ledgeJumps??=new(AssetRoot),owner.OnSoundRequested,owner.ReinitializeCompanion,rickyScriptedState);

    private IRoomEntity CreateExclamation(ExclamationMarkSpawn spawn,OracleRoomData room)
    {
        var record=spawn.Record is { } custom?custom with {X=(int)spawn.Position.X,Y=(int)spawn.Position.Y}:
            (_exclamation??=new(AssetRoot)).CreateRecord(room,spawn.Position);
        var actor=NpcCharacter.CreateFromRecord(record,AssetRoot);
        actor.ZIndex=ObjectDrawPriority.FixedHighPriorityZIndex;
        if(spawn.PlaySound)owner.OnSoundRequested(SoundId.SndClink);
        return new ExclamationMarkRoomEntity(actor,spawn.Duration);
    }

    private IRoomEntity CreateMoosh(MooshCompanionSpawn spawn, OracleRoomData room)
    {
        if (MooshCompanionRoomEntity.RequiresScriptedBody(owner.RuntimeState.SpecialObjectSlotState))
            throw new NotSupportedException($"moosh.s: {owner.RuntimeState.Game} state${owner.RuntimeState.SpecialObjectSlotState:x2} requires its native initialization/story binding.");
        return new MooshCompanionRoomEntity(spawn, room, _moosh ??= new(AssetRoot), owner.SaveData,
            owner.RuntimeState, owner.OnSoundRequested, owner.SetVerticalScreenShake,
            destination => CreateCompanionTileBreaker(spawn.Group,destination.Id,destination), owner.ReinitializeCompanion, mooshScriptedState);
    }

    private IRoomEntity CreateMooshStomp(MooshStompAttackSpawn spawn, OracleRoomData room)
    {
        int? Neighbor(Vector2I direction) => rooms is not null &&
            rooms.TryGetNeighbor(spawn.Group, spawn.Room, direction, out int neighbor) ? neighbor : null;
        return new MooshStompAttackRoomEntity(spawn, room, _breakables ??= new(AssetRoot), owner.SaveData, owner.RuntimeState,
            Neighbor, owner.OnRoomTileChanged, owner.AnimationTick, owner.OnSoundRequested,
            drop => owner.ItemDrops.DecideBreakableDrop(drop, owner.Random, owner.Inventory, owner.SaveData));
    }

    private IRoomEntity CreateMooshHoverExclamation(MooshHoverExclamationSpawn spawn,OracleRoomData room)
    {
        var data=_moosh??=new(AssetRoot);
        var position=spawn.Position+new Vector2(0,(spawn.ZFixed>>8)+data.WaterExclamationZOffset);
        var actor=NpcCharacter.CreateFromRecord((_exclamation??=new(AssetRoot)).CreateRecord(room,position),AssetRoot);
        actor.Name="MooshHoverExclamation";actor.ZIndex=ObjectDrawPriority.InFrontOfLinkZIndex;
        // mooshState8Substate1 allocates directly, without objectCreateExclamationMark's cue.
        return new ExclamationMarkRoomEntity(actor,data.WaterHoverFrames);
    }

    private CompanionAttackTileBreaker CreateCompanionTileBreaker(int group,int roomId,OracleRoomData room)
    {
        int? Neighbor(Vector2I direction)=>rooms is not null && rooms.TryGetNeighbor(group,roomId,direction,out int neighbor)?neighbor:null;
        return new(group,room,_breakables??=new(AssetRoot),owner.SaveData,owner.RuntimeState,Neighbor,owner.OnRoomTileChanged,
            owner.AnimationTick,owner.OnSoundRequested,
            drop=>owner.ItemDrops.DecideBreakableDrop(drop,owner.Random,owner.Inventory,owner.SaveData));
    }

    internal IRoomEntity CreateGroundTreasure(GroundTreasureRecordSpawn spawn, OracleRoomData room, bool hideUntilFirstUpdate = false)
    {
        var treasure = new GroundTreasurePickup { Name = $"GroundTreasure_{spawn.Record.Order}" };
        treasure.Initialize(owner.RuntimeState, AssetRoot,spawn.Record,owner.OnSoundRequested,owner.ToScreen,room,owner.TryCreatePuzzlePuff);
        if(hideUntilFirstUpdate)treasure.Visible=false;
        var item = TreasureDatabase.For(AssetRoot).GetObject(spawn.Record.TreasureObject);
        return new GroundTreasureRoomEntity(treasure, owner.RuntimeState, item,
            spawn.ZHigh, owner.CanCollectGroundTreasure, owner.OnGroundTreasureCollected);
    }

    private IRoomEntity CreateDungeonKeyUse(DungeonKeyUseSpawn spawn)
    {
        var effect = new DungeonKeyUseEffect
        {
            Name = "DungeonKeyUse",
            ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex // dungeonKeySprite.s: visible80.
        };
        effect.Initialize(spawn.Position, spawn.Visual,
            () => owner.OnSoundRequested(SoundId.SndGetSeed), spawn.SourceTile);
        return new DungeonKeyUseRoomEntity(effect);
    }

    private IRoomEntity CreateBossDeathExplosion(BossDeathExplosionSpawn spawn)
    {
        var effect=new BossDeathExplosionEffect{Name="BossDeathExplosion",ZIndex=ObjectDrawPriority.FixedHighPriorityZIndex};
        effect.Initialize(AssetRoot,spawn.Position,spawn.BossId,owner.OnSoundRequested,spawn.ZHigh,spawn.NativeSubid);
        return new BossDeathExplosionRoomEntity(effect,owner.ItemDrops,owner.Random,owner.Inventory,owner.SaveData,()=>owner.RoomEnemyCount,spawn.AllocatedByGetFreePartSlot);
    }

    private IRoomEntity CreateBossShadow(BossShadowSpawn spawn)
    {
        var shadow=new BossShadowEffect{Name="BossShadow",ZIndex=ObjectDrawPriority.FixedLowPriorityZIndex};
        // A live bound parent supplies the actual identity consumed by
        // partCode07's lifetime guard. Never follow a replacement actor.
        var parent = spawn.Parent;
        int? parentAddress = NativeEnemyAddress(parent);
        Func<int?>? parentIdentity = null;
        if (parentAddress is int address)
        {
            int index = (address - 0xd080) / 0x100;
            if (owner.EnemySlots.At(index) is INativeEnemySlotIdentity { NativeObjectId: not null })
                parentIdentity = () => owner.EnemySlots.At(index) is INativeEnemySlotIdentity current &&
                    ReferenceEquals(current.PresentationNode, parent) ? current.NativeObjectId : null;
        }
        shadow.Initialize(AssetRoot,parent,spawn.ParentZ,spawn.ParentExists,spawn.Size,spawn.YOffset,
            parentAddress,parentIdentity);
        return new BossShadowRoomEntity(shadow);
    }

    // Resolve only the actual bound actor at child allocation, never the
    // current occupant of a previously used physical page.
    private int? NativeEnemyAddress(Node2D? parent)
    {
        if (parent is null) return null;
        foreach (var binding in owner.EnemySlots.OccupiedSlots())
            if (ReferenceEquals(binding.Entity?.PresentationNode, parent))
                return NativeObjectSlotBytes.AddressForPool(NativeObjectPool.Enemy, binding.Index);
        return null;
    }

    private IronMaskRoomEntity CreateIronMask(ImportedEnemyDefinition record,OracleRoomData room,Vector2 position,
        EnemyCombatSourceDescriptor source,int knockbackAngle=0)
    {
        bool magnetic = owner.RuntimeState.Game == OracleGame.Seasons;
        var actor=new IronMaskCharacter {Name=$"IronMask_1c_{record.SubId:x2}"};
        actor.Initialize(record,room,position,owner.Random,owner.OnSoundRequested,parent=>
            owner.TryAllocateEnemy(_=>CreateIronMask(EnemyDefinitionDatabase.For(AssetRoot).Get(0x1c,1),room,parent.Position.Floor(),
                source with
                {
                    SubId = 1, CollisionMode = magnetic ? IronMaskCharacter.DetachedMode : 0xd3,
                    ObjectFlags = magnetic ? EnemyCombatSourceDescriptor.Uncounted : source.ObjectFlags,
                    Source = source.Source + (magnetic ? " via ironMask_magnetGloveCheck" : " via ironMask_state_switchHook")
                },parent.KnockbackAngle),
                magnetic ? (byte)1 : owner.EnemySlots.ReadPublishedEnabled(parent)) is not null,knockbackAngle);
        return new(actor,source,owner.OnSoundRequested) {RandomSource=()=>owner.Random.Next().Value,PartSlotAvailable=()=>owner.PartSlotAvailable};
    }
    internal IRoomEntity CreateVire(OracleRoomData room, Vector2 position)
    {
        var enemies = EnemyDefinitionDatabase.For(AssetRoot);
        var data = VireData.For(AssetRoot);
        VireRoomEnvironment? world = null;
        world = new(
            _ => owner.InitializeBossRoom(),
            () => owner.OnSoundRequested(SoundId.MusMiniboss), owner.DisableLinkCollisionsAndMenu, owner.EnableLinkCollisionsAndMenu,
            () => owner.OnRoomMusicRequested(room.Group, room.Id), owner.OnSoundRequested,
            (id, point) => owner.OnRoomEntityDialogueRequested(id, data.Dialogue.Text(id), point),
            () => owner.SaveData?.IsLinkedGame == true, () => -owner.ToScreen(Vector2.Zero),
            owner.TryCreateVirePuff, owner.InteractionAnimationParameter, owner.TryCreateVireProjectile,
            owner.CanAllocateVireBats,
            (parent, index) => owner.TryAllocateEnemy(slot =>
            {
                var child = new VireCharacter { Name = $"VireBat_{index}" };
                child.Initialize(enemies.Get(EnemyId.Vire, 1), room, parent.Position, owner.Random, owner.RuntimeState,
                    world!, parent.Slot, index, parent.ZFixed >> 8);
                return new VireRoomEntity(child, world!);
            }) is not null,
            slot => owner.EnemySlots.Resolve(slot)?.Node as VireCharacter, owner.TryCreatePart);
        var actor = new VireCharacter { Name = "Vire_75_Main" };
        actor.Initialize(enemies.Get(EnemyId.Vire, 0), room, position, owner.Random, owner.RuntimeState, world);
        return new VireRoomEntity(actor, world);
    }

    internal IRoomEntity? TryCreateEnemy(EnemyHandlerDescriptor handler, RoomObjectRecord source,
        OracleRoomData room, Vector2 position, int instance, int killableEnemyIndex, EnemyPlacementContext placementContext,
        int replacementZHigh = 0)
    {
        if (!handler.SupportsOrderedConstruction) return null;
        if (handler.Handler == EnemyHandlerKind.Vire) return CreateVire(room, position);
        if (handler.Handler == EnemyHandlerKind.FlyingTile)
            return new FlyingTileSpawnerRoomEntity(source.SubId,
                EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id, source.SubId), position,
                handler.CombatSource(source, killableEnemyIndex).CountsAsEnemy, owner.Random);
        if (handler.Handler == EnemyHandlerKind.BabyCucco)
        {
            var record = EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id, source.SubId);
            var baby = new BabyCuccoCharacter { Name = $"BabyCucco_{source.Order}_{instance}", ZIndex = ObjectDrawPriority.BehindLinkZIndex };
            baby.Initialize(record, room, position, owner.Random, BraceletDatabase.For(AssetRoot).Data,
                BombDatabase.For(AssetRoot).Data, owner.OnSoundRequested, owner.ApplyThrownObjectHit, replacementZHigh);
            return new BabyCuccoRoomEntity(baby, owner.EnemySlots);
        }
        if (handler.Handler == EnemyHandlerKind.GreatFairy)
            return new FountainFairyRoomEntity(EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id, source.SubId),
                FountainFairyDatabase.For(AssetRoot), position, owner, source.Flags);
        if (handler.Handler is EnemyHandlerKind.Gibdo or EnemyHandlerKind.IronMask or EnemyHandlerKind.ArrowDarknut or
            EnemyHandlerKind.Bubble or EnemyHandlerKind.ArmMimic or EnemyHandlerKind.CheepCheep or
            EnemyHandlerKind.Whisp or EnemyHandlerKind.Peahat or EnemyHandlerKind.Moldorm or EnemyHandlerKind.SandCrab)
        {
            var record = EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id, source.SubId);
            var combatSource = handler.CombatSource(source, killableEnemyIndex);
            string name = $"{handler.Handler}_{source.Order}_{instance}";
            switch (handler.Handler)
            {
                case EnemyHandlerKind.Gibdo:
                    var gibdo = new GibdoCharacter { Name = name, ZIndex = ObjectDrawPriority.BehindLinkZIndex };
                    gibdo.Initialize(record, room, position, owner.Random);
                    return new GibdoRoomEntity(gibdo, source, combatSource, owner.OnSoundRequested, () => owner.PartSlotAvailable, () => owner.Random.Next().Value);
                case EnemyHandlerKind.IronMask:
                    return CreateIronMask(record, room, position, combatSource);
                case EnemyHandlerKind.ArrowDarknut:
                    var darknut = new ArrowDarknutCharacter { Name = name, ZIndex = ObjectDrawPriority.BehindLinkZIndex };
                    darknut.Initialize(record, room, position, owner.Random);
                    return new ArrowDarknutRoomEntity(darknut, combatSource, owner.OnSoundRequested);
                case EnemyHandlerKind.Bubble:
                    var bubble = new BubbleCharacter { Name = name };
                    bubble.Initialize(record, room, position, owner.Random, owner.RuntimeState);
                    return new BubbleRoomEntity(bubble, combatSource, owner.OnSoundRequested);
                case EnemyHandlerKind.SandCrab:
                    var crab = new SandCrabCharacter { Name = name, ZIndex = ObjectDrawPriority.BehindLinkZIndex };
                    crab.Initialize(record, room, position, owner.Random);
                    return new SandCrabRoomEntity(crab, combatSource, owner.OnSoundRequested);
                case EnemyHandlerKind.CheepCheep:
                    var cheepCheep = new CheepCheepCharacter
                    {
                        Name = name,
                        ZIndex = ObjectDrawPriority.BehindLinkZIndex
                    };
                    cheepCheep.Initialize(record, room, position, source.Var03, owner.Random);
                    return new CheepCheepRoomEntity(cheepCheep, combatSource, owner.OnSoundRequested);
                case EnemyHandlerKind.Whisp:
                    var whisp = new WhispCharacter
                    {
                        Name = name,
                        ZIndex = ObjectDrawPriority.BehindLinkZIndex
                    };
                    whisp.Initialize(record, room, position, owner.Random);
                    whisp.ConfigureTransformation(owner.TryCreateTransformationPuff, owner.InteractionAnimationParameter, owner.TryCreateSparkFairy);
                    return new WhispRoomEntity(
                        whisp, combatSource, owner.OnSoundRequested, () => owner.Random.Next().Value);
                case EnemyHandlerKind.Moldorm:
                    var moldorm = new MoldormSpawnerCharacter
                    {
                        Name = name,
                        ZIndex = ObjectDrawPriority.BehindLinkZIndex
                    };
                    moldorm.Initialize(record, room, position, owner.Random, combatSource,
                        owner.CanAllocateEnemies, OnMoldormDeath, owner.OnSoundRequested);
                    return new MoldormSpawnerRoomEntity(moldorm, owner);
                case EnemyHandlerKind.Peahat:
                    var peahat = new PeahatCharacter
                    {
                        Name = name,
                        ZIndex = ObjectDrawPriority.BehindLinkZIndex
                    };
                    peahat.Initialize(record, room, position, owner.Random);
                    return new PeahatRoomEntity(
                        peahat, combatSource, owner.OnSoundRequested);
                case EnemyHandlerKind.ArmMimic:
                    var armMimic = new ArmMimicCharacter
                    {
                        Name = name,
                        ZIndex = ObjectDrawPriority.BehindLinkZIndex
                    };
                    armMimic.Initialize(
                        record,
                        room,
                        position,
                        owner.Random,
                        placementContext.Kind is
                            EnemyPlacementEntryKind.Scrolling or
                            EnemyPlacementEntryKind.ScreenWarp
                                ? placementContext.ScrollDirection
                                : Vector2I.Zero);
                    return new ArmMimicRoomEntity(
                        armMimic, combatSource, owner.OnSoundRequested);
            }
        }
        if (handler.Handler == EnemyHandlerKind.Thwomp)
        {
            var actor = new ThwompCharacter(EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id,source.SubId), room, owner, position);
            return new ThwompRoomEntity(actor, handler.CombatSource(source,killableEnemyIndex), owner.OnSoundRequested, owner.PlatformRiding);
        }
        if (handler.Handler == EnemyHandlerKind.PolsVoice)
        {
            var pols = new PolsVoiceCharacter
            {
                Name = $"PolsVoice_{source.Order}_{instance}",
                ZIndex = ObjectDrawPriority.BehindLinkZIndex
            };
            pols.Initialize(EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id, source.SubId), room, position, owner.Random);
            return new PolsVoiceRoomEntity(pols, handler.CombatSource(source, killableEnemyIndex), owner.OnSoundRequested);
        }
        if (handler.Handler == EnemyHandlerKind.Spark)
        {
            var spark = new SparkCharacter
            {
                Name = $"Spark_{source.Order}_{instance}",
                ZIndex = ObjectDrawPriority.BehindLinkZIndex
            };
            spark.Initialize(EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id, source.SubId), room, position, owner.Random);
            spark.ConfigureTransformation(owner.TryCreateTransformationPuff, owner.InteractionAnimationParameter, owner.TryCreateSparkFairy);
            return new SparkRoomEntity(spark, handler.CombatSource(source, killableEnemyIndex), owner.OnSoundRequested);
        }
        if (handler.Handler == EnemyHandlerKind.GiantBladeTrap)
        {
            var trap = new GiantBladeTrapCharacter { Name = $"GiantBladeTrap_{source.Order}_{instance}" };
            trap.Initialize(EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id, source.SubId), room, position, owner.Random);
            return new GiantBladeTrapRoomEntity(trap, handler.CombatSource(source, killableEnemyIndex), owner.OnSoundRequested);
        }
        if (handler.Handler == EnemyHandlerKind.DekuScrub)
        {
            var record = EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id, source.SubId);
            var actor = new DekuScrubEnemy(record, room, position, source.Var03, handler.CollisionMode,
                _dekuScrub ??= new(AssetRoot), owner, parent => CreateCover(parent, room))
                { Name = $"DekuScrub_{source.Order}_{instance}" };
            return new DekuScrubEnemyRoomEntity(actor, source.Flags);
        }
        if (handler.Handler == EnemyHandlerKind.SpinyBeetle)
            return CreateSpinyBeetle(source, room, position, instance, handler.CombatSource(source, killableEnemyIndex));
        if (handler.Handler==EnemyHandlerKind.HardhatBeetle && source.Id==EnemyId.HardhatBeetle)
        {
            var beetle=new HardhatBeetleCharacter {Name=$"HardhatBeetle_{source.Order}_{instance}",ZIndex=ObjectDrawPriority.BehindLinkZIndex};
            beetle.Initialize(EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id,source.SubId),room,position,owner.Random);
            return new HardhatBeetleRoomEntity(beetle,handler.CombatSource(source,killableEnemyIndex),owner.OnSoundRequested);
        }
        if (handler.Handler == EnemyHandlerKind.FireballShooter)
            return new FireballShooterRoomEntity(room, position, source.SubId, source.Var03,
                owner.Random, owner.CanAllocateEnemies, () => owner.PartSlotAvailable, () => owner.RoomEnemyCount);
        if(handler.Handler==EnemyHandlerKind.Floormaster)
        {
            FloormasterRoomEntity? adapter=null;
            var floor=new FloormasterCharacter{Name=$"Floormaster_{source.Order}_{instance}"};
            floor.Initialize(EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id,source.SubId),room,position,owner.Random,
                spawn:()=>owner.TryAllocateEnemy(_=>CreateFloormasterChild(adapter!,room), nativeEnabled: 1) is not null);
            adapter=new(floor,handler.CombatSource(source,killableEnemyIndex),owner.OnSoundRequested,
                ()=>owner.Random.Next().Value,()=>owner.PartSlotAvailable);
            return adapter;
        }
        if(handler.Handler==EnemyHandlerKind.BoomerangMoblin)
        {
            var moblin=new BoomerangMoblinCharacter{Name=$"BoomerangMoblin_{source.Order}_{instance}",ZIndex=ObjectDrawPriority.BehindLinkZIndex};
            moblin.Initialize(EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id,source.SubId),room,position,owner.Random);
            return new BoomerangMoblinRoomEntity(moblin,handler.CombatSource(source,killableEnemyIndex),owner,owner.OnSoundRequested);
        }
        if(handler.Handler==EnemyHandlerKind.BladeTrap)
        {
            var trap=new BladeTrapCharacter{Name=$"BladeTrap_{source.Order}_{instance}",ZIndex=ObjectDrawPriority.BehindLinkZIndex};
            trap.Initialize(EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id,source.SubId),room,position,owner.Random,owner.OnSoundRequested);
            return new BladeTrapRoomEntity(trap,handler.CombatSource(source,killableEnemyIndex),owner.OnSoundRequested);
        }
        if (handler.Handler == EnemyHandlerKind.Stalfos)
        {
            var stalfos=new StalfosCharacter{Name=$"Stalfos_{source.SubId:x2}_{source.Order}_{instance}",ZIndex=ObjectDrawPriority.BehindLinkZIndex};
            stalfos.Initialize(StalfosDatabase.For(AssetRoot).Get(source.SubId),room,position,owner.Random,owner.OnSoundRequested);
            return new StalfosRoomEntity(stalfos,handler.CombatSource(source,killableEnemyIndex),owner.OnSoundRequested,owner);
        }
        if (handler.Handler == EnemyHandlerKind.BallChainSoldier)
        {
            var soldier = new BallChainSoldierCharacter { Name = $"BallChain_{source.Order}_{instance}" };
            soldier.Initialize(EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id, source.SubId), room, position, owner.Random);
            return new BallChainSoldierRoomEntity(soldier, handler.CombatSource(source, killableEnemyIndex),
                owner.OnSoundRequested, owner.CanAllocateEnemies, _spikedBall ??= AnimatedPartDatabase.SpikedBall(AssetRoot));
        }
        if (handler.Handler is EnemyHandlerKind.ArrowMoblin or EnemyHandlerKind.SwordEnemy or EnemyHandlerKind.Lynel or EnemyHandlerKind.Wizzrobe)
            return CreateNativeEnemy(handler.CombatSource(source, killableEnemyIndex), room, position,
                $"{handler.Handler}_{source.Id:x2}_{source.Order}_{instance}");
        if (handler.Handler == EnemyHandlerKind.Crow)
        {
            if (!CrowDatabase.For(AssetRoot).TryGet(source.Id, source.SubId, out var record))
                throw new InvalidOperationException($"{source.Source}: {handler.Source} requires a native Crow definition.");
            var crow = new CrowCharacter
            {
                Name = $"Crow_{source.Id:x2}_{source.SubId:x2}_{source.Order}_{instance}",
                ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex
            };
            crow.Initialize(record, room, position, owner.Random,
                // crow_subid1_state8 counts only ID $41 even when called by a blue crow.
                () => owner.Entities<CrowCharacter>().Count(actor => actor.Record.Id == EnemyId.Crow && actor.OccupiesAttackLane));
            return new CrowRoomEntity(crow, handler.CombatSource(source, killableEnemyIndex), owner.OnSoundRequested, owner);
        }
        if (handler.Handler == EnemyHandlerKind.Octorok)
        {
            if (!OctorokDatabase.For(AssetRoot).TryGetDefinition(source, out var octorokRecord))
                throw new InvalidOperationException($"{source.Source}: {handler.Source} requires a native Octorok definition.");
            var octorok = new OctorokCharacter { Name = $"Octorok_{source.SubId:x2}_{source.Order}_{instance}", ZIndex = ObjectDrawPriority.BehindLinkZIndex };
            octorok.Initialize(octorokRecord, room, position, owner.Random);
            return new OctorokRoomEntity(octorok, handler.CombatSource(source,killableEnemyIndex), owner.OnSoundRequested, owner);
        }
        if (handler.Handler == EnemyHandlerKind.Butterfly)
        {
            var actor = new ButterflyCharacter(EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id, source.SubId),
                room, position, owner.Random) { Name = $"Butterfly_{source.Order}_{instance}" };
            return new ButterflyRoomEntity(actor, owner, source.Flags);
        }
        if (handler.Handler == EnemyHandlerKind.Beamos)
        {
            var beamos = new BeamosCharacter { Name = $"Beamos_16_{source.Order}_{instance}", ZIndex = ObjectDrawPriority.BehindLinkZIndex };
            beamos.Initialize(EnemyDefinitionDatabase.For(AssetRoot).Get(EnemyId.Beamos), room, position, owner.Random,
                owner.OnSoundRequested, () => owner.PartSlotAvailable, owner.AnimationTick);
            return new BeamosRoomEntity(beamos, (source.Flags & 2) == 0, source.SubId);
        }
        if (handler.Handler == EnemyHandlerKind.Pincer)
            return CreatePincer(room, position, handler.CombatSource(source, killableEnemyIndex));
        if (handler.Handler is EnemyHandlerKind.Tektite or EnemyHandlerKind.WaterTektite or EnemyHandlerKind.Piranha or
            EnemyHandlerKind.GopongaFlower or EnemyHandlerKind.SpikedBeetle or EnemyHandlerKind.LikeLike or EnemyHandlerKind.Leever or EnemyHandlerKind.FireKeese)
            return CreateNativeEnemy(handler.CombatSource(source, killableEnemyIndex), room, position,
                $"{handler.Handler}_{source.Order}_{instance}");
        if (handler.Handler == EnemyHandlerKind.BuzzBlob)
            return CreateNativeEnemy(handler.CombatSource(source, killableEnemyIndex), room, position,
                $"BuzzBlob_{source.Order}_{instance}");
        if (handler.Handler == EnemyHandlerKind.Ghini)
            return CreateNativeEnemy(handler.CombatSource(source,killableEnemyIndex),room,position,
                source.SubId==2?$"Ghini_{source.SubId:x2}_{source.Order}_{instance}":$"Ghini_{source.Order}_{instance}");
        if (handler.Handler is EnemyHandlerKind.Rope or EnemyHandlerKind.Beetle or EnemyHandlerKind.PodobooTower or EnemyHandlerKind.Gel or EnemyHandlerKind.Zol or EnemyHandlerKind.RiverZora)
            return CreateNativeEnemy(handler.CombatSource(source,killableEnemyIndex),room,position,
                $"Enemy_{source.Id:x2}_{source.SubId:x2}_{source.Order}_{instance}");
        if (handler.Handler != EnemyHandlerKind.Keese) return null;
        if (!KeeseDatabase.For(AssetRoot).TryGetDefinition(source,out var keeseRecord))
            throw new InvalidOperationException($"{source.Source}: {handler.Source} requires a native Keese definition.");
        var character = new KeeseCharacter
        {
            Name = $"Keese_{source.SubId:x2}_{source.Order}_{instance}",
            ZIndex = ObjectDrawPriority.BehindLinkZIndex
        };
        character.Initialize(keeseRecord,room,position,owner.Random);
        return new KeeseRoomEntity(character,handler.CombatSource(source,killableEnemyIndex),owner,owner.OnSoundRequested);
    }

    internal static IRoomEntity CreateInteractionSparkle(Vector2 position, int angle, InteractionSparkleVisual visual,
        int subId = 0, int zHigh = 0, int speedX = 0, int speedY = 0, int? nativeVar03 = null)
    {
        var effect = new InteractionSparkleEffect
        {
            Name = $"InteractionSparkle_84_{subId:x2}",
            // Seasons $84:$01 always selects visible81. In Ages the
            // common handler uses var03, separately from Interaction.angle.
            ZIndex = subId is 1 or 2 && OracleAssetPack.GameFor(visual.AssetRoot) == OracleGame.Seasons ||
                subId == 5 || subId != 2 && (nativeVar03 ?? angle) != 0
                ? ObjectDrawPriority.InFrontOfLinkZIndex : ObjectDrawPriority.BehindLinkZIndex
        };
        effect.Initialize(position, angle, visual, subId, speedY: speedY, zHigh: zHigh, speedX: speedX, nativeVar03: nativeVar03);
        return new InteractionSparkleRoomEntity(effect);
    }

    private IRoomEntity CreateRock(OctorokRockSpawn spawn, OracleRoomData room)
    {
        var rock = new OctorokRockProjectile { Name = "OctorokRock", ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex };
        rock.Initialize(room, owner.RuntimeState, spawn.Position, spawn.Angle);
        return new PostObjectHostileProjectileRoomEntity<OctorokRockProjectile>(rock, PartId.OctorokProjectile);
    }

    private IRoomEntity CreateArrow(EnemyArrowSpawn spawn, OracleRoomData room)
    {
        var arrow = new EnemyArrowProjectile { Name = "EnemyArrow", ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex };
        arrow.Initialize(EnemyArrowDatabase.For(AssetRoot).Record, room, owner.RuntimeState, spawn.Position, spawn.Angle, spawn.SubId);
        return new EnemyArrowRoomEntity(arrow);
    }

    internal IRoomEntity CreateNativeEnemy(EnemyCombatSourceDescriptor source, OracleRoomData room, Vector2 position, string name)
    {
        var record = EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id,
            source.Id == EnemyId.PodobooTower ? 0 : source.SubId) with { SubId = source.SubId };
        switch (source.Id)
        {
            case EnemyId.FireKeese:
                var fireKeese = new FireKeeseCharacter { Name = name, ZIndex = ObjectDrawPriority.BehindLinkZIndex };
                fireKeese.Initialize(record, room, position, owner.Random);
                return new FireKeeseRoomEntity(fireKeese, source, owner.OnSoundRequested, () => owner.PartSlotAvailable, () => owner.Random.Next().Value);
            case EnemyId.Leever:
                var leever = new LeeverCharacter { Name = name, ZIndex = ObjectDrawPriority.BehindLinkZIndex };
                leever.Initialize(record, room, position, owner.Random);
                return new LeeverRoomEntity(leever, source, owner.OnSoundRequested);
            case EnemyId.SpikedBeetle:
                var spikedBeetle = new SpikedBeetleCharacter { Name = name, ZIndex = ObjectDrawPriority.BehindLinkZIndex };
                spikedBeetle.Initialize(record, room, position, owner.Random, owner.OnSoundRequested);
                return new SpikedBeetleRoomEntity(spikedBeetle, source, owner.OnSoundRequested);
            case EnemyId.Tektite:
                var tektite = new TektiteCharacter { Name = name, ZIndex = ObjectDrawPriority.BehindLinkZIndex };
                tektite.Initialize(record, room, position, owner.Random, owner.OnSoundRequested);
                return new TektiteRoomEntity(tektite, source, owner.OnSoundRequested);
            case EnemyId.Piranha:
                var fish = new PiranhaCharacter { Name = name };
                fish.Initialize(record, room, position, owner.Random, _piranha ??= PiranhaBehaviorProfile.For(AssetRoot));
                return new PiranhaRoomEntity(fish, source, owner);
            case EnemyId.WaterTektite:
                var swimmer = new WaterTektiteCharacter { Name = name };
                swimmer.Initialize(record, room, position, owner.Random);
                return new WaterTektiteRoomEntity(swimmer, source, owner.OnSoundRequested, owner.ActiveScentSeedTarget);
            case EnemyId.GopongaFlower:
                var flower = new GopongaFlowerCharacter { Name = name, ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex };
                flower.Initialize(record, position, owner.Random);
                return new GopongaFlowerRoomEntity(flower, source, owner.OnSoundRequested);
            case EnemyId.LikeLike:
                var likeLike = new LikeLikeCharacter { Name = name };
                likeLike.Initialize(record, room, position, owner.Random);
                likeLike.BindSpawner(owner,(sub,at,parent)=>owner.TryAllocateEnemy(_=>
                {
                    var child=(LikeLikeRoomEntity)CreateNativeEnemy(source with {SubId=sub,ObjectFlags=0,KillableEnemyIndex=0},
                        room,at,$"LikeLike_{sub:x2}");
                    ((LikeLikeCharacter)child.Node).BindParent(parent);
                    return child;
                },nativeEnabled:1));
                return new LikeLikeRoomEntity(likeLike, source, owner.OnSoundRequested, () => owner.PartSlotAvailable,
                    () => owner.Random.Next().Value, () => owner.OnRoomEntityDialogueRequested(
                        likeLike.Behavior.ShieldLostText, likeLike.Behavior.ShieldText, likeLike.Position));
            case EnemyId.Buzzblob:
                var blob = new BuzzBlobCharacter { Name = name, ZIndex = ObjectDrawPriority.BehindLinkZIndex };
                blob.Initialize(record, room, position, owner.Random);
                return new BuzzBlobRoomEntity(blob, source, owner, owner.OnSoundRequested, owner.OnRoomEntityDialogueRequested);
            case EnemyId.RiverZora:
                var zora=new RiverZoraCharacter {Name=name,ZIndex=ObjectDrawPriority.FixedLowPriorityZIndex};
                zora.Initialize(record,room,position,owner.Random);
                return new RiverZoraRoomEntity(zora,source,owner.OnSoundRequested,()=>-owner.ToScreen(Vector2.Zero));
            case EnemyId.Gel:
                if(record.Sprites.Length!=1 || record.Animations.Length!=3 || !record.SourceGrayscaleInverted)
                    throw new InvalidOperationException($"{source.Source}: ENEMY_GEL requires one graphic and three native animations.");
                var gel=new GelCharacter {Name=name,ZIndex=ObjectDrawPriority.BehindLinkZIndex};
                gel.Initialize(record,room,position,owner.Random);
                return new GelRoomEntity(gel,source,owner.OnSoundRequested,owner.RuntimeState);
            case EnemyId.Zol:
                if(record.Sprites.Length!=1 || record.Animations.Length!=6 || !record.SourceGrayscaleInverted)
                    throw new InvalidOperationException($"{source.Source}: ENEMY_ZOL requires one graphic and six native animations.");
                var zol=new ZolCharacter {Name=name,ZIndex=ObjectDrawPriority.BehindLinkZIndex};
                zol.Initialize(record,room,position,owner.Random,owner.OnSoundRequested);
                return new ZolRoomEntity(zol,source,owner.OnSoundRequested,owner);
            case EnemyId.Ghini:
                if(source.SubId==2)
                {
                    var target=new TargetGhiniCharacter {Name=name};
                    target.Initialize(record,room,position,owner.Random,owner.RuntimeState,KillSpawnedGhinis);
                    return new TargetGhiniRoomEntity(target,source,owner.OnSoundRequested,
                        ()=>owner.Random.Next().Value,()=>owner.PartSlotAvailable);
                }
                var ghini=new GhiniCharacter {Name=name,ZIndex=ObjectDrawPriority.InFrontOfLinkZIndex};
                ghini.Initialize(record,room,position,owner.Random,KillSpawnedGhinis);
                return new GhiniRoomEntity(ghini,source,owner.OnSoundRequested,()=>owner.Random.Next().Value,()=>owner.PartSlotAvailable);
            case EnemyId.ArrowMoblin:
            case EnemyId.MaskedMoblin:
            case EnemyId.ArrowShroudedStalfos:
                var moblin = new ArrowMoblinCharacter { Name = name, ZIndex = ObjectDrawPriority.BehindLinkZIndex };
                moblin.Initialize(record, room, position, owner.Random);
                return new ArrowMoblinRoomEntity(moblin, source, owner.OnSoundRequested, owner);
            case EnemyId.Lynel:
                var lynel = new LynelCharacter { Name = name, ZIndex = ObjectDrawPriority.BehindLinkZIndex };
                lynel.Initialize(record, room, position, owner.Random);
                return new LynelRoomEntity(lynel, source, owner);
            case EnemyId.Wizzrobe:
                var wizzrobe = new WizzrobeCharacter { Name = name };
                wizzrobe.Initialize(record, room, position, owner.Random, owner.RuntimeState, () => -owner.ToScreen(Vector2.Zero));
                return new WizzrobeRoomEntity(wizzrobe, source, owner.OnSoundRequested,
                    () => owner.Random.Next().Value, () => owner.PartSlotAvailable);
            case EnemyId.SwordMoblin:
            case EnemyId.SwordDarknut:
            case EnemyId.SwordShroudedStalfos:
            case EnemyId.SwordMaskedMoblin:
                var swordsman = new SwordEnemyCharacter { Name = name, ZIndex = ObjectDrawPriority.BehindLinkZIndex };
                swordsman.Initialize(record, room, position, owner.Random);
                return new SwordEnemyRoomEntity(swordsman, source, owner.OnSoundRequested,
                    () => owner.PartSlotAvailable, () => owner.Random.Next().Value);
            case EnemyId.Rope:
                var rope = new RopeCharacter { Name = name, ZIndex = ObjectDrawPriority.BehindLinkZIndex };
                rope.Initialize(record,room,position,owner.Random,owner.OnSoundRequested,
                    () => -(int)owner.ToScreen(Vector2.Zero).Y);
                return new RopeRoomEntity(rope,source,owner.OnSoundRequested,owner);
            case EnemyId.Beetle:
                return CreateBeetle(source, room, position, name);
            case EnemyId.PodobooTower:
                var tower = new PodobooTowerCharacter { Name = name, ZIndex = ObjectDrawPriority.BehindLinkZIndex };
                tower.Initialize(record,position,owner.Random);
                return new PodobooTowerRoomEntity(tower,source,owner.OnSoundRequested);
            default: throw new NotSupportedException($"{source.Source}: native enemy ${source.Id:x2}:${source.SubId:x2} has no shared constructor.");
        }
    }

    internal BeetleRoomEntity CreateBeetle(EnemyCombatSourceDescriptor source, OracleRoomData room,
        Vector2 position, string name, Action? finished = null)
    {
        var record = EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id, source.SubId);
        var beetle = new BeetleCharacter { Name = name, ZIndex = ObjectDrawPriority.BehindLinkZIndex };
        beetle.Initialize(record, room, position, owner.Random, owner.DiggingEnemies.BeetleCounters,
            owner.OnSoundRequested, () => -Mathf.FloorToInt(owner.ToScreen(Vector2.Zero).Y));
        return new BeetleRoomEntity(beetle, source, owner.OnSoundRequested, finished);
    }

    private void KillSpawnedGhinis()
    {
        foreach(var ghini in owner.Entities<GhiniCharacter>())
            if(ghini.Record.SubId==1)ghini.KillFromParentDeath();
    }

    private PincerRoomEntity CreatePincer(OracleRoomData room, Vector2 position, EnemyCombatSourceDescriptor source,
        Func<PincerCharacter?>? parent = null)
    {
        var profile = _pincer ??= PincerBehaviorProfile.For(AssetRoot);
        var actor = new PincerCharacter { Name = $"Pincer_{source.Id:x2}_{source.SubId:x2}" };
        var record = EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id, source.SubId);
        actor.Initialize(record, profile, position, owner.Random, SpawnParts, Emerge, parent);
        return new(actor, source, owner.OnSoundRequested) { PartSlotAvailable = () => owner.PartSlotAvailable };

        bool SpawnParts()
        {
            // pincer_state1 keeps the spawner occupied until all four children are bound.
            if (!owner.CanAllocateEnemies(profile.Slots)) return false;
            var head = owner.TryAllocateEnemy(_ => CreatePincer(room, actor.Position.Floor(),
                source with { SubId = PincerCharacter.Head }))!;
            int headSlot = ((PincerCharacter)head.Node).NativeSlot;
            for (int subId = PincerCharacter.FirstBody; subId <= profile.Slots; subId++)
            {
                var body = source with { SubId = subId, ObjectFlags = EnemyCombatSourceDescriptor.Uncounted, KillableEnemyIndex = 0 };
                owner.TryAllocateEnemy(_ => CreatePincer(room, Vector2.Zero, body,
                    () => owner.EnemySlots.Resolve(headSlot)?.Node as PincerCharacter));
            }
            return true;
        }

        void Emerge(Vector2 point, ICollection<RoomEntitySpawn> spawns)
        {
            var breakables = _breakables ??= BreakableTileDatabase.For(AssetRoot);
            if (breakables.TryBreak(room, BreakableTileDatabase.SourceShovel, point, owner.SaveData, room.Group,
                owner.AnimationTick, null, out var tile) == BreakableTileBreakStatus.Broken)
            {
                tile.ApplyCommonEffects(owner.OnSoundRequested, owner.SpawnBreakableDrop, owner.RuntimeState);
                if (BreakableTileEffectSpawn.Create(room, point, tile.Record.Effect) is { } effect) spawns.Add(effect);
                owner.OnRoomTileChanged();
            }
            if (profile.SplashYOffset != 0 && room.GetTerrainInfo(point).Hazard == HazardType.Water && owner.InteractionSlotAvailable)
                spawns.Add(new EnemySplashSpawn(point + Vector2.Down * profile.SplashYOffset, HazardType.Water));
        }
    }

    private IRoomEntity CreateFloormasterChild(FloormasterRoomEntity parent,OracleRoomData room)
    {
        var spawner=(FloormasterCharacter)parent.Node;
        var child=new FloormasterCharacter{Name="FloormasterHand"};
        child.Initialize(EnemyDefinitionDatabase.For(AssetRoot).Get(EnemyId.Floormaster,spawner.ChildSubId),room,Vector2.Zero,owner.Random,
            parent:()=>parent.ResolveSlot(parent.Slot)?.Node as FloormasterCharacter ??
                throw new InvalidOperationException($"floorMaster.s: relatedObj1 slot ${parent.Slot:x2} lost its spawner."));
        var source=new EnemyCombatSourceDescriptor(AssetRoot,EnemyId.Floormaster,spawner.ChildSubId,
            ObjectCollisionDatabase.For(AssetRoot).EnemyMode(EnemyId.Floormaster),2,0,
            "object_code/common/enemies/floorMaster.s:ecom_spawnUncountedEnemyWithSubid01");
        return new FloormasterRoomEntity(child,source,owner.OnSoundRequested,()=>owner.Random.Next().Value,()=>owner.PartSlotAvailable);
    }

    private IRoomEntity CreateRoomInfo()
    {
        var display = new EraOrSeasonInfoDisplay();
        display.Initialize(EraOrSeasonInfoDatabase.For(AssetRoot),() => owner.ActiveRoom,owner.RuntimeState);
        return new EraOrSeasonInfoRoomEntity(display);
    }

    private IRoomEntity CreateDeathPuff(EnemyDeathPuffSpawn spawn)
    {
        var puff = new EnemyDeathPuffEffect { Name = "EnemyDeathPuff", ZIndex = ObjectDrawPriority.BehindLinkZIndex };
        puff.Initialize(AssetRoot,spawn.Position,spawn.HighKnockback,spawn.EnemyId,spawn.ZHigh);
        owner.OnSoundRequested(SoundId.SndKillEnemy);
        // enemyCreateDeathPuff copies the source ENEMY enabled low bits
        // before enemyDelete. Debug or untracked sources remain unknown.
        byte? enabled = spawn.SourceEnemy is { } source && owner.EnemySlots.ReadPublishedEnabled(source) is byte parentEnabled
            ? (byte)(parentEnabled & 3) : null;
        return new DeathPuffRoomEntity(puff,owner.ItemDrops,owner.Random,owner.Inventory,owner.SaveData,
            spawn.DecrementsRoomCount,spawn.DropsItem,enabled);
    }

    private IRoomEntity CreateGrass(GrassDebrisSpawn spawn)
    {
        var effect = new GrassDebrisEffect
        {
            Name = spawn.InteractionId == InteractionId.RedGrassDebris ? "RedGrassDebris" : "GrassDebris",
            ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex
        };
        effect.Initialize(AssetRoot,spawn.Position,spawn.InteractionId,spawn.Flickers,spawn.Underwater,
            owner.OnSoundRequested,() => owner.RuntimeState.ReadField("wGrassAnimationModifier"));
        return new StationaryDebrisRoomEntity(effect);
    }

    private IRoomEntity CreateRock(RockDebrisSpawn spawn)
    {
        var effect = new RockDebrisEffect
        {
            Name = spawn.InteractionId == InteractionId.RockDebris2 ? "RockDebris2" : "RockDebris",
            ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex
        };
        effect.Initialize(AssetRoot,spawn.Position,spawn.InteractionId,owner.OnSoundRequested);
        return new StationaryDebrisRoomEntity(effect);
    }

    private IRoomEntity CreateSplash(EnemySplashSpawn spawn)
    {
        if (spawn.Hazard is not (HazardType.Water or HazardType.Lava))
            throw new InvalidOperationException($"Native splash cannot represent {spawn.Hazard}.");
        var effect = new SplashEffect
        {
            Name = spawn.Hazard == HazardType.Lava ? "EnemyLavaSplash" : "EnemyWaterSplash",
            ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex
        };
        effect.InitializeNative(AssetRoot, spawn.Position, spawn.Hazard, owner.OnSoundRequested, spawn.ZHigh,spawn.SubId);
        effect.SetPhysicsProcess(false);
        return new NativeSplashRoomEntity(effect);
    }

    private IRoomEntity CreateShovelDebris(ShovelDebrisSpawn spawn)
    {
        var debris = new ShovelDebrisEffect { Name = "ShovelDebris", ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex };
        debris.Initialize(owner.RuntimeState, AssetRoot, spawn.Position, spawn.Direction);
        return new ShovelDebrisRoomEntity(debris);
    }

    private IRoomEntity CreateSnow(SnowDebrisSpawn spawn)
    {
        var snow = new StationaryDebrisEffect { Name = "SnowDebris", ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex };
        snow.Initialize(AssetRoot, spawn.Position, SoundId.MusNone, spawn.Flickers, owner.OnSoundRequested,
            interactionId: InteractionId.SnowDebris);
        return new StationaryDebrisRoomEntity(snow);
    }

    private IRoomEntity CreateKillPuff(KillEnemyPuffSpawn spawn)
    {
        var puff=new KillEnemyPuffEffect {Name="KillEnemyPuff",ZIndex=ObjectDrawPriority.FixedHighPriorityZIndex};
        puff.Initialize(AssetRoot,spawn.Position,()=>owner.OnSoundRequested(SoundId.SndKillEnemy),spawn.ZHigh);
        return new KillPuffRoomEntity(puff);
    }

    internal IRoomEntity CreateInteractionExplosion(InteractionExplosionSpawn spawn)
    {
        var explosion = new InteractionExplosionEffect
        {
            Name = "InteractionExplosion"
        };
        explosion.Initialize(spawn.Position, spawn.ZOffset, spawn.Visual, owner.OnSoundRequested, spawn.Var03);
        return new FixedEffectRoomEntityAdapter<InteractionExplosionEffect>(explosion, NativeObjectPool.Interaction);
    }

    private IRoomEntity CreatePuff(PuzzlePuffSpawn spawn)
    {
        var puff = new StationaryDebrisEffect { Name = "PuzzlePuff", ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex };
        puff.Initialize(AssetRoot, spawn.Position, spawn.Sound, spawn.Flickers, owner.OnSoundRequested,
            spawn.ZHigh, spawn.AlwaysUpdates);
        return new StationaryDebrisRoomEntity(puff);
    }

    private SpinyBeetleRoomEntity CreateSpinyBeetle(RoomObjectRecord source, OracleRoomData room,
        Vector2 position, int instance, EnemyCombatSourceDescriptor combatSource)
    {
        var record = EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id, source.SubId);
        var beetle = new SpinyBeetleCharacter
        {
            Name = $"SpinyBeetle_{source.SubId:x2}_{source.Order}_{instance}",
            ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex
        };
        beetle.Initialize(record, room, position, owner.Random, parent => CreateCover(parent, room) is not null);
        return new SpinyBeetleRoomEntity(beetle, combatSource, owner.OnSoundRequested);
    }

    private SpinyBeetleCoverCharacter? CreateCover(CoveredEnemyCharacter parent, OracleRoomData room) =>
        owner.TryAllocateEnemy(_ => new SpinyBeetleCoverRoomEntity(
            new SpinyBeetleCoverCharacter(parent, parent.CoverData, owner.Random, room, BraceletDatabase.For(AssetRoot).Data,
                BombDatabase.For(AssetRoot).Data, owner.ApplyThrownObjectHit),
            owner.OnSoundRequested, () => owner.PartSlotAvailable, owner.EnemySlots), nativeEnabled: 1)?.PresentationNode as SpinyBeetleCoverCharacter;

    private IRoomEntity CreateBomb(BombSpawn spawn, OracleRoomData room)
    {
        var inventory = owner.Inventory ?? throw new InvalidOperationException("ITEM_BOMB allocation requires live inventory.");
        if (spawn.Record.AssetRoot != AssetRoot || room.AssetRoot != AssetRoot || !ReferenceEquals(inventory,spawn.Player.Inventory))
            throw new InvalidOperationException("ITEM_BOMB allocation requires the selected pack and authoritative inventory.");
        var bomb = new BombEffect { Name = "Bomb", ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex };
        bomb.Initialize(spawn.Record,room,_breakables ??= new(AssetRoot),spawn.Player,spawn.Group,spawn.HeldExplosion,
            owner.OnSoundRequested,(position,hazard,kind) =>
            {
                if (owner.ActiveRoom.Group == spawn.Record.HazardGroup && owner.ActiveRoom.Id == spawn.Record.HazardRoom)
                    owner.RuntimeState.SetWramByte(spawn.Record.HazardSignal,1);
                if (hazard is HazardType.Water or HazardType.Lava) owner.OnItemDropEnteredHazard(position,hazard);

            },owner.OnRoomTileChanged,owner.AnimationTick,
            drop => owner.ItemDrops.DecideBreakableDrop(drop,owner.Random,inventory,owner.SaveData),owner.SaveData,
            rooms is null ? null : direction => rooms.TryGetNeighbor(owner.ActiveRoom.Group,owner.ActiveRoom.Id,direction,out int neighbor) ? neighbor : null);
        return new BombRoomEntity(bomb);
    }

    private IRoomEntity CreateBombchu(BombchuSpawn spawn, OracleRoomData room)
    {
        var inventory = owner.Inventory ?? throw new InvalidOperationException("ITEM$0d allocation requires live inventory.");
        if (!ReferenceEquals(inventory,spawn.Player.Inventory) || room.AssetRoot != AssetRoot)
            throw new InvalidOperationException("ITEM$0d allocation requires the selected pack and authoritative inventory.");
        var item = new BombchuItem(AssetRoot) { Name = "Bombchu", ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex };
        item.Initialize(item.ExplosionRecord,room,_breakables ??= new(AssetRoot),spawn.Player,spawn.Group,
            _ => throw new InvalidOperationException("ITEM$0d cannot enter a held-Bomb explosion path."),
            owner.OnSoundRequested,(_,_,_) => throw new InvalidOperationException("ITEM$0d uses its common item-hazard caller."),
            owner.OnRoomTileChanged,owner.AnimationTick,
            drop => owner.ItemDrops.DecideBreakableDrop(drop,owner.Random,inventory,owner.SaveData),owner.SaveData,
            rooms is null ? null : direction => rooms.TryGetNeighbor(spawn.Group,room.Id,direction,out int neighbor) ? neighbor : null);
        item.Configure(room,spawn.Player,owner,spawn.Group,spawn.Position,spawn.ZFixed);
        return new BombchuRoomEntity(item);
    }

    private IRoomEntity CreateSeed(EmberSeedSpawn spawn, OracleRoomData room)
    {
        var inventory = owner.Inventory ?? throw new InvalidOperationException("Native seed allocation requires live inventory.");
        if (spawn.Record.AssetRoot != AssetRoot || room.AssetRoot != AssetRoot)
            throw new InvalidOperationException($"ITEM ${spawn.Record.SeedItem:x2} requires its selected native room/seed pack.");
        var seed = new EmberSeedEffect
        {
            Name = spawn.Record.SeedItem switch
            {
                ItemId.EmberSeed => "EmberSeed",
                ItemId.ScentSeed => "ScentSeed",
                ItemId.MysterySeed => "MysterySeed",
                _ => $"Seed_{spawn.Record.SeedItem:x2}"
            },
            ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex
        };
        seed.Initialize(owner.RuntimeState, spawn.Record,room,_breakables ??= new(AssetRoot),spawn.LinkPosition,spawn.Direction,
            owner.OnSoundRequested,owner.OnItemDropEnteredHazard,owner.OnRoomTileChanged,owner.AnimationTick,
            drop => owner.ItemDrops.DecideBreakableDrop(drop,owner.Random,inventory,owner.SaveData),owner.SaveData,
            spawn.Group,rooms is null ? null : direction => rooms.TryGetNeighbor(spawn.Group,room.Id,direction,out int neighbor) ? neighbor : null,
            objectFellInHole: (position, kind) => owner.SpawnItemHazardEffect(position, HazardType.Hole, kind),
            launchKind:spawn.LaunchKind,angle:spawn.Angle,linkZFixed:spawn.LinkZFixed,
            mysteryEffectSource:() => owner.Random.Next().Value, toScreen: owner.ToScreen);
        return new EmberSeedRoomEntity(seed);
    }

    private IRoomEntity CreateBurningEnemy(BurningEnemySpawn spawn)
    {
        var part = new BurningEnemyPart { Name = "BurningEnemy", ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex };
        part.Initialize(AssetRoot,spawn.Target);
        return new BurningEnemyRoomEntity(part);
    }

    private IRoomEntity CreateBeam(SwordBeamSpawn spawn, OracleRoomData room)
    {
        var effect = new SwordBeamEffect { Name = "SwordBeam", ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex };
        effect.Initialize(owner.RuntimeState, _swordBeam ??= swordBeamSource?.Invoke() ?? new SwordBeamDatabase(AssetRoot + "metadata/sword_beam.tsv"),
            room,spawn.LinkPosition,spawn.Direction,owner.ToScreen,owner.OnSoundRequested);
        return new SwordBeamRoomEntity(effect);
    }

    private IRoomEntity CreateClink(Vector2 position, int z, string name, bool playOnUpdate, int nativeSubId)
    {
        var effect = new ClinkEffect { Name = name, ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex };
        effect.Initialize(AssetRoot,position,nativeSubId,z);
        effect.SetPhysicsProcess(false);
        return new SwordBeamClinkRoomEntity(effect,playOnUpdate ? () => owner.OnSoundRequested(SoundId.SndClink) : null);
    }

    private IRoomEntity CreateEnemyClink(EnemyClinkSpawn spawn)
    {
        var entity = CreateClink(spawn.Position,spawn.ZHigh,"EnemyClink",spawn.InitializeOnUpdate,0);
        if (!spawn.InitializeOnUpdate) owner.OnSoundRequested(SoundId.SndClink);
        else entity.Node.Visible = false;
        return entity;
    }

    private IRoomEntity CreateFlyingTile(FlyingTileSpawn spawn, OracleRoomData room)
    {
        var tile = new FlyingTileCharacter { Name = "FlyingTile", ZIndex = ObjectDrawPriority.BehindLinkZIndex };
        tile.Initialize(spawn.Definition with { SubId = spawn.ChildSubId }, room, spawn.Position,
            owner.OnRoomTileChanged, () => owner.FrameCounter, owner.Random);
        var source = new EnemyCombatSourceDescriptor(AssetRoot, EnemyId.FlyingTile, spawn.ChildSubId,
            ObjectCollisionDatabase.For(AssetRoot).EnemyMode(EnemyId.FlyingTile),
            spawn.CountsAsEnemy ? 0 : EnemyCombatSourceDescriptor.Uncounted, 0,
            "object_code/common/enemies/flyingTile.s:flyingTile_state8");
        return new FlyingTileRoomEntity(tile, source);
    }

    private IRoomEntity CreateArmos(ArmosSpawn spawn, OracleRoomData room)
    {
        var actor = new ArmosCharacter { Name = spawn.Blue ? "BlueArmos" : "RedArmos", ZIndex = ObjectDrawPriority.BehindLinkZIndex };
        actor.Initialize(EnemyDefinitionDatabase.For(AssetRoot).Get(EnemyId.Armos), room, spawn.Position,
            spawn.ReplacementTile, owner.RuntimeState, owner.Random, owner.OnRoomTileChanged, spawn.Blue);
        return new ArmosRoomEntity(actor, owner.OnSoundRequested);
    }

    private IRoomEntity CreateDrop(ItemDropSpawn spawn, OracleRoomData room)
    {
        var data = owner.ItemDrops;
        var rule = data.Rule(spawn.SubId);
        var drop = new ItemDropEffect { Name = $"ItemDrop_{spawn.SubId:x2}", ZIndex = ObjectDrawPriority.InFrontOfLinkZIndex };
        int sound = rule.Treasure == 0 ? SoundId.MusNone : owner.Treasures.GetBehaviour(rule.Treasure).Sound;
        drop.Initialize(owner.RuntimeState, spawn.SubId,spawn.Position,room,data.GetVisual(spawn.SubId),spawn.Angle,spawn.DugUp,
            owner.OnSoundRequested,sound,data,owner.Random,owner.MaplePresent,owner.SpawnDiggingEnemy,spawn.ZHigh);
        drop.InvincibilityCounter = spawn.InvincibilityCounter;
        drop.OreFiftyCollected = () => (owner.SaveData ?? throw new InvalidOperationException("PART_ITEM_DROP:$0e requires its save owner."))
            .SetRoomFlag(room.Group,room.Id,0x20);
        return new ItemDropRoomEntity(drop,owner.OnItemDropEnteredHazard,spawn.AllocatedByGetFreePartSlot);
    }

    private IRoomEntity CreateHole(FallingDownHoleSpawn spawn)
    {
        var effect = new FallingDownHoleEffect { Name = "FallingDownHole", ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex };
        effect.Initialize(owner.RuntimeState, AssetRoot, spawn.Position, owner.OnSoundRequested, spawn.Silent,
            spawn.ObjectKind is { } kind ? () => owner.OnObjectFellInHole(kind) : null);
        return new FallingDownHoleRoomEntity(effect);
    }
}

internal sealed record SwordBeamClinkSpawn(Vector2 Position) : RoomEntitySpawn;
internal sealed record SwordWallClinkSpawn(Vector2 Position, bool Flickers, int ZHigh = 0, bool PlaySound = false) : RoomEntitySpawn;
internal sealed record EnemyClinkSpawn(Vector2 Position, bool InitializeOnUpdate = false, int ZHigh = 0) : RoomEntitySpawn;
internal sealed record GrassDebrisSpawn(Vector2 Position, int InteractionId = InteractionId.GrassDebris,
    bool Flickers = false, bool Underwater = false) : RoomEntitySpawn(UpdateThisFrame: true);
internal sealed record RockDebrisSpawn(Vector2 Position, int InteractionId = InteractionId.RockDebris)
    : RoomEntitySpawn(UpdateThisFrame: true);
internal sealed record DiggingEnemySpawn(int Roll, int SubId, Vector2 Position) : RoomEntitySpawn;
