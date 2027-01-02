
namespace Oracles;

internal sealed record SeasonsScriptInteractionSpawn(string Symbol, int SubId, int Y, int X, CutsceneCommandSource Source)
    : RoomEntitySpawn;

internal sealed class SeasonsRoomEntityFactory(SeasonsGameplaySession session, RoomEntityManager owner, RoomSession rooms) : IRoomEntityFactory
{
    public string AssetRoot => SeasonsGameContent.AssetRoot;
    // fallDownHole.s compiles the room-event writer only for ROM_AGES.
    public void PublishFallingHoleEvent(OracleRoomData activeRoom, ObjectFellInHoleKind kind) { }
    public IRoomEntity CreateMaple(OracleRoomData room) => _common.CreateMaple(room);
    public bool CanReconstructDebugSpecialObject(OracleRuntimeState memory,int group,int room)=>
        _common.CanReconstructDebugSpecialObject(memory, group, room);
    private CommonRoomEntityFactory? _commonFactory;
    private CommonRoomEntityFactory _common => _commonFactory ??= new(owner, rooms: rooms,
        onMoldormDeath: () => SeasonsJewelMoldorm.OnHeadDeath(session),
        rickyScriptedState: (body, frame, spawns) =>
        {
            if (session.Memory.ReadWramByte(0xd103) >= SeasonsSunkenCityDeparture.StartRicky)
                SeasonsSunkenCityDeparture.UpdateRicky(body, session, TalkNpcs, spawns);
            else SeasonsRickyDeparture.Update(body, frame.Player, session);
        },
        mooshScriptedState: (body, frame, spawns) => SeasonsSunkenCityDeparture.UpdateMoosh(body, session, TalkNpcs, spawns));
    private LightableTorchState _torches=new();
    private Lazy<Texture2D[]>? _shopDigits;
    private BrotherGoriyaDatabase? _brotherGoriyas;
    private MoblinCannonData? _cannons;
    private MoblinCannonData Cannons => _cannons ??= new(AssetRoot);
    private FacadeData? _facade;
    private FacadeData Facade => _facade ??= new(AssetRoot);
    private PoisonMothData? _poisonMoth;
    private PoisonMothData PoisonMoth => _poisonMoth ??= new(AssetRoot);
    private BossBraceletData? _bossBracelet;
    private BossBraceletData BossBracelet => _bossBracelet ??= new(AssetRoot);
    private DodongoData? _dodongo;
    private DodongoData Dodongo => _dodongo ??= new(AssetRoot);
    private SeasonsDungeonScriptDispatch? _dungeonScripts;
    private DancingDragonData? _dancingDragon;
    private DancingDragonData DancingDragon => _dancingDragon ??= new(AssetRoot);
    private Dictionary<int, MovingSideScrollPlatformRecord>? _sidePlatforms;
    private Dictionary<int, MovingSideScrollPlatformRecord>? _conveyors;
    private DungeonInteractionVisual? _conveyorVisual;
    private DungeonInteractionVisual? _sideVisual, _trampoline;
    private EnemyHandlerRegistry? _enemyCatalog;
    private BusinessScrubDatabase? _businessScrubs;
    private IRoomEntity CreateBusinessScrub(NativeObjectInstruction source, OracleRoomData room)
    {
        var data = _businessScrubs ??= new(AssetRoot);
        var actor = data.CreateActor(source, room);
        SeasonsNpcPresentation.ApplySpritePalettes(actor, session.World.SpritePalettes);
        if (source.SubId == MtCuccoBusinessScrub.Shield)
            return new MtCuccoBusinessScrub(actor, data, room, session);
        return new BusinessScrubRoomEntity(actor, data, room, owner, () => session.Inventory.ShieldLevel);
    }
    private CompanionVisualDatabase? _dimitriVisual;
    private CompanionVisualDatabase? _mooshVisual;
    private RickyDatabase? _ricky;
    private SeasonsHerosCaveDatabase? _herosCave;
    private SeasonsDungeonEssenceDatabase? _essences;
    private SeasonsDungeonEssenceDatabase Essences=>_essences??=new();
    private DungeonEntranceInteractionDatabase? _dungeonEntrances;
    private DungeonEntranceInteractionDatabase DungeonEntrances => _dungeonEntrances ??= new(AssetRoot);
    private SeasonsTalkNpcDatabase? _talkNpcs;
    private RodOfSeasonsDatabase? _rod;
    private RodOfSeasonsDatabase Rod => _rod ??= new();
    private SeasonsTalkNpcDatabase TalkNpcs => _talkNpcs ??= new();
    private NativeNpcRoomEntity CreateTalkNpc(NativeObjectInstruction source, OracleRoomData room)
    {
        var data = TalkNpcs;
        if (source.Id == SeasonsInteractionId.Biggoron) return new SeasonsBiggoronRoomEntity(session, data, source, room);
        if (source.Id == 0x27) return new SeasonsSokraRoomEntity(session, data, source, room);
        if (!SeasonsTalkNpcDatabase.UsesMiscNpcHandler(source.Id)) return new SeasonsTalkNpcRoomEntity(session, data, source, room);
        var actor = new NativeNpcRoomEntity(data.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            index => data.Animation(source.Id, index), data.Text, (owner, player) =>
            {
                // miscNpcs.s:miscNPC_state0. State selection is sampled only on this slot visit.
                owner.WriteByte(0x44, 1);
                var selected = data.Select(owner.Npc.Record, session.Save, session.Memory);
                if (!selected.Visible) { owner.Delete(); return; }
                int subid = source.SubId & 0x7f;
                owner.WriteByte(0x43, (source.SubId & 0x80) != 0 ? source.SubId : source.Var03);
                owner.WriteByte(0x42, source.Id is SeasonsInteractionId.FickleLady or 0x37 or SeasonsInteractionId.OldLadyFarmer or 0x3d
                    ? source.Id == 0x37 && subid == 6 ? 11 : SeasonsNpcStoryState.HoronStage(session.Save, session.Memory) : subid);
                owner.Npc.SetCollisionRadii(0, 0);
                owner.Npc.SetScriptVisible(true);
                owner.Script = source is { Id: SeasonsInteractionId.MayorsHouseNpc, SubId: 3 }
                    ? new SeasonsUpgradeSecretScriptHost(owner, session, data, selected.Script)
                    : new SeasonsTalkNpcScriptHost(owner, session, data, selected.Script, _torches);
                if (source.Id == SeasonsInteractionId.MrWrite)
                {
                    // mrWrite_spawnLightableTorch makes one optional allocation on the state-zero visit.
                    var torch = data.NativeTable("mr-write-torch");
                    if (!session.Save.HasRoomFlag(room.Group, room.Id, torch[0]))
                        session.Entities.TryCreateLightableTorch(_torches, torch[1]);
                }
                if (source.Id == 0x38)
                {
                    int dungeon = Math.Max(0, session.Rooms.CurrentDungeonIndex - 1);
                    int text = dungeon == 3 ? 0x3301 : dungeon == 10 ? 0x3302 : 0x3300;
                    owner.Npc.SetDialogue(text, data.Text(text), owner.Npc.Record.CanFace);
                }
                if (source.Id is 0x33 or 0x36)
                { owner.Script.AdvanceObjectUpdate(player); owner.Script.AdvanceObjectUpdate(player); }
                owner.Npc.AnimateAsNpcOneUpdate(player);
            });
        // miscNpcs.s selects the Horon or Sunken City story subtype before requesting graphics.
        if (source.Id is SeasonsInteractionId.FickleLady or 0x37 or SeasonsInteractionId.OldLadyFarmer or 0x3d or 0x36 or 0x39)
            actor.InitializationGraphics = () => data.ShouldShow(actor.Npc.Record, session.Save, session.Memory)
                ? InteractionGraphicsHeaders.For(AssetRoot).Get(source.Id,
                    source.Id is 0x36 or 0x39 ? SeasonsNpcStoryState.SunkenStage(session.Save) :
                    source.Id == 0x37 && (source.SubId & 0x7f) == 6 ? 11 :
                        SeasonsNpcStoryState.HoronStage(session.Save, session.Memory)) : null;
        return actor;
    }
    private SeasonsHerosCaveDatabase HerosCave=>_herosCave??=new();
    public IRoomEntity? CreateStandaloneEnemy(int id, int subId, OracleRoomData room, Vector2 position,
        string source, out string error)
    {
        _enemyCatalog ??= new(AssetRoot);
        EnemyHandlerDescriptor? record = _enemyCatalog.FindHandler(id, subId);
        if (record is { SupportsStandaloneConstruction: true } && TryCreateEnemy(record,record.StandaloneSource(session.Rooms.ActiveGroup,room,position,source),room,position,0,0) is { } entity)
        {
            error = string.Empty;
            return entity;
        }
        error = $"{source}: Seasons enemy ${id:x2}:${subId:x2} has no imported standalone handler. " +
            (record?.Source ?? "No imported native ID/subid classification.");
        return null;
    }
    public int OpenShutterTile => 0xa0; // constants/common/tileIndices.s:TILEINDEX_STANDARD_FLOOR
    public int GetDungeonIndex(OracleRoomData room) => rooms.GetDungeonIndex(room.Group,room.Id);
    private readonly SeedTreeDatabase _seedTrees = new(SeasonsGameContent.AssetRoot);
    private readonly HashSet<(int Group, int Room)> _objectRooms = GeneratedTable.Load(SeasonsGameContent.AssetRoot + "opening/supported_object_rooms.tsv",
        new("Seasons room object bindings", GeneratedTableKeySemantics.Unique,
            ["group", "room", "source"], ["group","room"], headerRequired: true)).Rows.Select(row =>
            {
                _ = row.RequiredString(2);
                return (row.Decimal(0, 0, 7), row.HexByte(1));
            }).ToHashSet();

    public IEnumerable<bool> PrepareResources() => [];
    public IEnumerable<IRoomEntity> CreateRoomLoadEntities(int group, OracleRoomData room, EnemyPlacementContext placement)
    {
        // seasons/tileSubstitutions.s: group 2 has its own chain, other small rooms use the minimap.
        const int indoorGroup = 2, subrosia = 1, smallGroupCount = 4;
        const byte indoorGraphics = 0x04, subrosiaGraphics = 0x07;
        if (group == indoorGroup) owner.ObjectGraphics.LoadRoomGraphicsAtSlotFour(indoorGraphics);
        else if (group < smallGroupCount && rooms.MinimapGroup == subrosia)
            owner.ObjectGraphics.LoadRoomGraphicsAtSlotFour(subrosiaGraphics);
        return _common.CreateMinecartShutterControllers(room, placement);
    }
    public IEnumerable<IRoomEntity> CreatePrePlacementEntities(int group, OracleRoomData room)
    {
        if (session.Save.HasGlobalFlag(SeasonsGlobalFlag.DatingRosa) &&
            RosaDate.RestoreFollower(session, TalkNpcs, room) is { } follower)
            yield return follower;
    }
    public IEnumerable<IRoomEntity> CreateStaticRoomEntities(int group, OracleRoomData room) =>
        _common.CreateStaticRoomEntities(room);
    public IRoomEntity CreateStaticObject(StaticObjectRecord source,OracleRoomData room) =>
        source is { Type: 3, Id: InteractionId.DungeonStuff, SubId: 5 } or { Type: 3, Id: SeasonsInteractionId.FallingMagnetBall, SubId: 0 }
            ? new MagnetBallSource(session, source) : _common.CreateStaticObject(source, room);
    public void RefreshState(IEnumerable<IRoomEntity> entities)
    {
        foreach (var entity in entities)
            if (entity is IRoomSaveStateEntity state) state.RefreshSaveState();
    }
    public IRoomEntity Create(RoomEntitySpawn spawn, OracleRoomData room) => spawn is CompanionInitializationSpawn initialization
        ?CreateCompanionInitializer(initialization.Id,initialization.Position,room):
        spawn is SeasonsNpcBubbleSpawn bubble
        ?new SeasonsNpcBubbleRoomEntity(session,TalkNpcs,bubble):spawn is RickyCompanionSpawn ricky
        ?CreateRicky(ricky,room):
        spawn is DimitriCompanionSpawn dimitri
        ?CreateDimitri(dimitri,room):spawn is MooshCompanionSpawn moosh
        ?CreateMoosh(moosh,room):_common.TryCreate(spawn,room) ?? (spawn switch
    {
        SeasonsScriptInteractionSpawn interaction => CreateScriptInteraction(interaction, room),
        PositionedInteractionSpawn interaction => CreatePositionedInteraction(interaction, room),
        CannonBombSpawn bomb => new CannonBombRoomEntity(bomb, Cannons, owner),
        KeepBombSpawn bomb => new SeasonsKeepBomb(bomb.King, Cannons, owner, room, BossBracelet),
        AquamentusSpawn child=>CreateAquamentus(new(AssetRoot,SeasonsEnemyId.Aquamentus,child.SubId,0xc8,2,0,
            "object_code/seasons/enemies/aquamentus.s:aquamentus_state_spawner"),room,child.Parent.Position.Floor(),child.Parent),
        AquamentusProjectileSpawn projectile=>new AquamentusProjectileRoomEntity(projectile,AquamentusDatabase.For(AssetRoot).Projectile,owner),
        FacadeBeetleSpawn beetle => CreateFacadeBeetle(beetle.Parent, room),
        FacadeHoleSpawn hole => new FacadeHoleRoomEntity(hole.Target, room, owner, Facade),
        MothulaChildSpawn moth => new MothulaChildRoomEntity(new(moth, owner, PoisonMoth, room), owner),
        MothulaFlameSpawn flame => new MothulaFlameRoomEntity(flame, PoisonMoth, owner, room),
        PoeSwordPartSpawn sword => new PoeSwordPartRoomEntity(sword.Parent, owner),
        PoeFlameSpawn flame => new PoeFlameRoomEntity(flame, owner),
        GleeokFlameSpawn flame => new GleeokFlameRoomEntity(flame, owner, room),
        MedusaHeadPartSpawn medusaPart => new MedusaHeadPart(medusaPart, owner, room),
        FrypolarFireSpawn fire => new FrypolarFirePart(fire, owner, room),
        FrypolarIceSpawn ice => new FrypolarIcePart(ice, owner, room, BossBracelet),
        PoeDarkRoomSpawn dark => CreatePoeDarkPart(dark, room),
        AgunimaProjectileSpawn shot => new AgunimaProjectileRoomEntity(shot, DancingDragon.Projectile, owner, room),
        DodongoFireballSpawn fire => new DodongoFireballRoomEntity(fire, Dodongo, owner),
        BrotherGoriyaSpawn brother => CreateBrotherGoriya(
            new(AssetRoot,SeasonsEnemyId.BrotherGoriyas,1,ObjectCollisionDatabase.For(AssetRoot).EnemyMode(SeasonsEnemyId.BrotherGoriyas),1,0,
                "brotherGoriyas.s:@state0 ecom_spawnEnemyWithSubid01"),room,brother.Parent.Position.Floor(),brother.Parent),
        BrotherGoriyaBoomerangSpawn boomerang => new BrotherGoriyaBoomerangRoomEntity(boomerang,
            (_brotherGoriyas??=new(AssetRoot)).Boomerang,owner),
        SeasonsMakuLeafSparkleSpawn sparkle=>CreateLeafSparkle(sparkle),
        BlueEnergyBeadSpawn bead=>new BlueEnergyBeadRoomEntity(bead.Index,bead.Center,bead.Duration,
            Essences.Visual("energy-bead"),owner.Random,owner.RuntimeState,bead.Outgoing),
        _ => throw new NotSupportedException($"Seasons room ${room.Group:x1}:{room.Id:x2}: unbound spawn {spawn.GetType().Name}.")
    });

    private sealed record PositionedInteractionSpawn(int Id, int SubId, Vector2 Position, string Source) : RoomEntitySpawn;

    private bool TrySpawnVire(Vector2 position) =>
        owner.TryCreateInteractionEntity(new PositionedInteractionSpawn(
            SeasonsInteractionId.Vire, 0, position, "jewelHelper.s:$06")) is not null;

    private bool TrySpawnPyramidJewelHelper(Vector2 position) =>
        owner.TryCreateInteractionEntity(new PositionedInteractionSpawn(
            SeasonsInteractionId.JewelHelper, SeasonsPyramidJewelHelper.Jewel, position, "vire.s:@substate3")) is not null;

    private SeasonsPyramidJewelHelper CreateJewelHelper(NativeObjectInstruction source, OracleRoomData room) =>
        new(session, source, room, TrySpawnVire);

    private SeasonsJewelBridge CreateJewelBridge(NativeObjectInstruction source, OracleRoomData room) =>
        new(session, source, room, _torches, TalkNpcs.NativeTable("jewel-bridge-torch"),
            CutsceneCommandCatalog.Load(AssetRoot + "cutscenes/jewel_bridge.tsv"));

    private IRoomEntity CreateScriptInteraction(SeasonsScriptInteractionSpawn spawn, OracleRoomData room)
    {
        int id = spawn.Symbol switch
        {
            "INTERAC_MISC_STATIC_OBJECTS" => SeasonsInteractionId.MiscStaticObjects,
            "INTERAC_TRADE_ITEM" => SeasonsInteractionId.TradeItem,
            "INTERAC_BOMB_FLOWER" => SeasonsInteractionId.BombFlower,
            "INTERAC_SUBROSIAN" => SeasonsInteractionId.Subrosian,
            "INTERAC_MISCELLANEOUS_1" => SeasonsInteractionId.Miscellaneous1,
            "INTERAC_STEALING_FEATHER" => SeasonsInteractionId.StealingFeather,
            _ => throw new NotSupportedException($"{spawn.Source}: unsupported {spawn.Symbol}:${spawn.SubId:x2}.")
        };
        return CreatePositionedInteraction(new(id, spawn.SubId, new(spawn.X, spawn.Y), spawn.Source.ToString()), room);
    }

    private IRoomEntity CreatePositionedInteraction(PositionedInteractionSpawn spawn, OracleRoomData room)
    {
        const int positionedInteraction = 2;
        var source = new NativeObjectInstruction(0, 0, positionedInteraction, false, 0,
            spawn.Id, spawn.SubId, (int)spawn.Position.Y, (int)spawn.Position.X, 0, 0, 0, 0, spawn.Source);
        return (spawn.Id, spawn.SubId) switch
        {
            (SeasonsInteractionId.Vire, 0) => new SeasonsJewelVire(session, TalkNpcs, room, source, TrySpawnPyramidJewelHelper),
            (SeasonsInteractionId.JewelHelper, SeasonsPyramidJewelHelper.Jewel) => CreateJewelHelper(source, room),
            (SeasonsInteractionId.MiscStaticObjects, SeasonsStaticDecoration.Vase or SeasonsStaticDecoration.RedOre or SeasonsStaticDecoration.BlueOre) =>
                new SeasonsStaticDecoration(session, TalkNpcs, source, room),
            (SeasonsInteractionId.TradeItem, SeasonsTradeItemRoomEntity.Fish or SeasonsTradeItemRoomEntity.Megaphone or SeasonsTradeItemRoomEntity.Mushroom) =>
                new SeasonsTradeItemRoomEntity(session, TalkNpcs, source, room),
            (SeasonsInteractionId.BombFlower, 1) => new SeasonsBombFlowerRoomEntity(session, TalkNpcs, source, room),
            (SeasonsInteractionId.Miscellaneous1, SeasonsBuriedPrize.FeatherGate) =>
                new SeasonsBuriedPrize(session, room, source),
            (SeasonsInteractionId.Subrosian, SeasonsStrangeBrothers.FirstBrother or SeasonsStrangeBrothers.SecondBrother) or
            (SeasonsInteractionId.StealingFeather, SeasonsStrangeBrothers.Feather) =>
                new SeasonsStrangeBrothers(session, TalkNpcs, source, room),
            _ => throw new NotSupportedException($"{spawn.Source}: unsupported interaction ${spawn.Id:x2}:${spawn.SubId:x2}.")
        };
    }

    private static IRoomEntity CreateLeafSparkle(SeasonsMakuLeafSparkleSpawn spawn)
    {
        var effect=new InteractionSparkleEffect {ZIndex=ObjectDrawPriority.InFrontOfLinkZIndex};
        effect.Initialize(spawn.Position,0,spawn.Visual,subid:2);
        return new InteractionSparkleRoomEntity(effect);
    }

    private ScriptedCompanionRoomEntity CreateCompanionInitializer(int id,Vector2 position,OracleRoomData room) => id switch
    {
        SpecialObjectId.Ricky => CreateRickyInitializer(position,room),
        SpecialObjectId.Dimitri => CreateDimitriInitializer(position,room),
        SpecialObjectId.Moosh => CreateMooshInitializer(position,room),
        _ => throw new NotSupportedException($"companionCheckCanSpawn: Seasons SPECIALOBJECT ${id:x2} initialization has no native content binding.")
    };

    private IRoomEntity CreateRicky(RickyCompanionSpawn spawn,OracleRoomData room)
    {
        if(session.Memory.SpecialObjectSlotState == AnimalCompanionState.Initializing ||
            session.Memory.SpecialObjectSlotState == AnimalCompanionState.Scripted && session.Memory.ReadWramByte(0xd103) < 2)
            return CreateRickyInitializer(spawn.Position,room);
        return _common.CreateRicky(spawn,room);
    }

    private ScriptedCompanionRoomEntity CreateRickyInitializer(Vector2 position,OracleRoomData room)
    {
        var data=_ricky??=new(AssetRoot);
        var npc=NpcCharacter.CreateFromRecord(data.Visual.CreateNativePresenter(session.Rooms.ActiveGroup,room.Id,position,0),AssetRoot);
        npc.SetActive(false);
        return new RickyScriptedCompanionRoomEntity(npc,session.Memory,session.Rooms.SaveData,
            ()=>session.Rooms.CurrentRoom,data.Visual,data.IdleHopSpeedZ,data.IdleGravity,TransferRicky,
            value=>session.Memory.SetField("wMenuDisabled",value));
    }

    private IRoomEntity CreateCompanionTutorial(NativeObjectInstruction source, OracleRoomData room)
    {
        // interactionCoded0 selects the species by subid / 2 and clamps to Moosh.
        int companion = Math.Min(SpecialObjectId.Ricky + (source.SubId >> 1), SpecialObjectId.Moosh);
        var completion = source.SubId switch
        {
            0 or 4 => CompanionTutorialCompletion.CompanionBelow,
            1 or 6 => CompanionTutorialCompletion.CompanionAbove,
            2 or 5 => CompanionTutorialCompletion.RetireAfterEntryCheck,
            3 => CompanionTutorialCompletion.CompanionAboveInWater,
            _ => throw new NotSupportedException($"{source.Source}: unknown companion tutorial subid ${source.SubId:x2}.")
        };
        var texts = TalkNpcs.NativeTable("companion-tutorial-texts");
        var flags = TalkNpcs.NativeTable("companion-tutorial-flags");
        int textId = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(texts.AsSpan(source.SubId * sizeof(ushort)));
        return new CompanionTutorialRoomEntity(new(rooms.ActiveGroup, room.Id, source.Address, source.Id, source.SubId,
            source.Y, source.X, companion, textId, session.Memory.FieldAddress("wCompanionTutorialTextShown"),
            flags[source.SubId], completion, 0, 0, TalkNpcs.Text(textId), source.Source), session.Memory, session.Save,
            owner.OnRoomEntityDialogueRequested);
    }

    private const int RickyPreset = 1, SunkenCityPreset = 4, MtCuccoPreset = 5;
    private IRoomEntity CreateAnimalPreset(NativeObjectInstruction source, OracleRoomData room) =>
        new CompanionPresetSpawnerRoomEntity(source.Id, source.SubId, () =>
        {
            if (!owner.SpecialObjectSlotAvailable) return;
            const int secondEssence = 2, thirdEssence = 4, presetSize = 4;
            int essences = session.Save.ReadField("wEssencesObtained");
            if (source.SubId == MtCuccoPreset)
            {
                int flags = session.Save.ReadField("wMooshState");
                if ((essences & MtCuccoBusinessScrub.FourthEssence) != 0)
                {
                    session.Save.WriteField("wMooshState", (byte)(flags | SeasonsCompanionInteraction.HasLeft));
                    return;
                }
                if ((flags & SeasonsCompanionInteraction.HasLeft) != 0) return;
            }
            else if (source.SubId == SunkenCityPreset)
            {
                int flags = session.Save.ReadField("wDimitriState");
                if ((essences & thirdEssence) == 0 || (flags & SeasonsCompanionInteraction.RestHouseVisited) == 0 ||
                    session.Inventory.AnimalCompanion == SpecialObjectId.Dimitri) return;
                if (session.Save.HasTreasure(TreasureId.Flippers))
                {
                    session.Save.WriteField("wDimitriState", (byte)(flags | SeasonsCompanionInteraction.HasLeft));
                    return;
                }
                if ((flags & SeasonsCompanionInteraction.HasLeft) != 0) return;
            }
            else
            {
                int flags = session.Save.ReadField("wRickyState");
                if ((essences & secondEssence) == 0 || (flags & SeasonsCompanionInteraction.HasLeft) != 0 ||
                    (session.Inventory.AnimalCompanion == SpecialObjectId.Ricky && (flags & SeasonsCompanionInteraction.GlovesReturned) != 0))
                    return;
            }

            var presets = TalkNpcs.NativeTable("companion-presets");
            int offset = source.SubId * presetSize;
            Vector2 position = new(presets[offset + 2], presets[offset + 1]);
            CompanionRuntimeState.InstallPreset(session.Memory, session.Save, position);
            owner.AddEntity(CreateCompanionInitializer(presets[offset], position, room));
        });

    private void TransferRicky(ScriptedCompanionRoomEntity previous,Player player,bool mounting)
    {
        previous.CompleteNativeUpdate();
        int frame=previous.Npc.CurrentAnimationFrame,counter=previous.Npc.CurrentAnimationCounter;
        previous.Npc.SetScriptButtonSensitive(false);previous.Npc.SetActive(false);
        var next=(RickyCompanionRoomEntity)owner.ReplaceSpecialObjectPresentation(previous,
            new RickyCompanionSpawn(previous.NativeSpecialObjectPosition,2,session.Rooms.ActiveGroup,session.Rooms.CurrentRoom.Id,ForceMount:mounting));
        next.ContinueNativePresentation(player,frame,counter,mounting);
    }

    private IRoomEntity CreateMoosh(MooshCompanionSpawn spawn,OracleRoomData room)
    {
        if(MooshCompanionRoomEntity.RequiresScriptedBody(session.Memory.SpecialObjectSlotState))
            return CreateMooshInitializer(spawn.Position,room);
        return _common.TryCreate(spawn,room)??throw new InvalidOperationException("Common SPECIALOBJECT $0d binding is missing.");
    }

    private ScriptedCompanionRoomEntity CreateMooshInitializer(Vector2 position,OracleRoomData room)
    {
        var visual=_mooshVisual??=new(AssetRoot,SpecialObjectId.Moosh);
        var npc=NpcCharacter.CreateFromRecord(visual.CreateNativePresenter(session.Rooms.ActiveGroup,room.Id,position,0),AssetRoot);
        npc.SetActive(false);
        return new SeasonsMooshScriptedCompanionRoomEntity(npc,session.Memory,session.Rooms.SaveData,
            ()=>session.Rooms.CurrentRoom,visual,TransferMoosh);
    }

    private void TransferMoosh(ScriptedCompanionRoomEntity previous,Player player,bool mounting)
    {
        previous.CompleteNativeUpdate();
        int frame=previous.Npc.CurrentAnimationFrame,counter=previous.Npc.CurrentAnimationCounter;
        previous.Npc.SetScriptButtonSensitive(false);previous.Npc.SetActive(false);
        var next=(MooshCompanionRoomEntity)owner.ReplaceSpecialObjectPresentation(previous,
            new MooshCompanionSpawn(previous.NativeSpecialObjectPosition,2,session.Rooms.ActiveGroup,session.Rooms.CurrentRoom.Id));
        next.ContinueNativePresentation(player,frame,counter,mounting);
    }

    private IRoomEntity CreateDimitri(DimitriCompanionSpawn spawn,OracleRoomData room)
    {
        if(session.Memory.SpecialObjectSlotState is AnimalCompanionState.Initializing or AnimalCompanionState.Scripted)
            return CreateDimitriInitializer(spawn.Position,room);
        return _common.TryCreate(spawn,room)??throw new InvalidOperationException("Common SPECIALOBJECT $0c binding is missing.");
    }

    private ScriptedCompanionRoomEntity CreateDimitriInitializer(Vector2 position,OracleRoomData room)
    {
        var visual=_dimitriVisual??=new(AssetRoot,SpecialObjectId.Dimitri);
        var npc=NpcCharacter.CreateFromRecord(visual.CreateNativePresenter(session.Rooms.ActiveGroup,room.Id,position,0x24),AssetRoot);
        npc.SetActive(false);
        return new SeasonsDimitriScriptedCompanionRoomEntity(npc,session.Memory,session.Rooms.SaveData,
            ()=>session.Rooms.CurrentRoom,visual,TransferDimitri);
    }

    private void TransferDimitri(ScriptedCompanionRoomEntity previous,Player player,bool mounting)
    {
        previous.CompleteNativeUpdate();
        int frame=previous.Npc.CurrentAnimationFrame,counter=previous.Npc.CurrentAnimationCounter;
        previous.Npc.SetScriptButtonSensitive(false);previous.Npc.SetActive(false);
        var next=(DimitriCompanionRoomEntity)owner.ReplaceSpecialObjectPresentation(previous,
            new DimitriCompanionSpawn(previous.NativeSpecialObjectPosition,2,session.Rooms.ActiveGroup,session.Rooms.CurrentRoom.Id));
        next.ContinueNativePresentation(player,frame,counter,mounting);
    }

    public IRoomEntity CreateRememberedCompanion(RememberedCompanionAdmission source,OracleRoomData room)
    {
        if(source.IsInteraction || source.SpecialObjectId is not (SpecialObjectId.Ricky or SpecialObjectId.Dimitri or SpecialObjectId.Moosh))
            throw new NotSupportedException($"{source.Source}: Seasons remembered companion content is unbound.");
        if(session.Memory.SpecialObjectSlotState != AnimalCompanionState.Initializing)
            throw new NotSupportedException($"{source.Source}: retained state ${session.Memory.SpecialObjectSlotState:x2} has no fresh remembered-body binding.");
        return CreateCompanionInitializer(source.SpecialObjectId,source.Position,room);
    }

    public IEnumerable<IRoomEntity> CreateRoomEntities(int group, OracleRoomData room, EnemyPlacementContext placement)
    {
        using var diagnostics = OracleRoomLoadDiagnostics.Begin("factory", group, room.Id);
        int dungeon = rooms.GetDungeonIndex(group, room.Id);
        bool darkRoom = dungeon >= 0 && rooms.DungeonMaps.GetDungeon(dungeon).TryGetRoom(room.Id, out var cell) &&
            (cell.Properties & 0x80) != 0;
        _torches = darkRoom ? new DarkRoomState(room, LightableTorchDatabase.For(AssetRoot), owner.RoomTransitionOwnsPalette) : new LightableTorchState();
        _shopDigits = null;
        if (owner.GetCompanionForReconstruction() is { } active &&
            _common.ReconstructAnimal(active, group, room.Id) is { } companion)
            yield return Create(companion, room);
        diagnostics?.Mark("before-npcs");
        var data = NativeObjectStreamDatabase.For(AssetRoot);
        bool declared = _objectRooms.Contains((group, room.Id));
        bool exteriorLayout = !declared && rooms.GetDungeonIndex(group, room.Id) < 0;
        int layoutOrder = 0;
        foreach (var entity in owner.CreateNativeObjectStream(group, room, data.Root(group, room.Id), placement,
            () => session.Save.GetRoomFlags(group, room.Id), declared ? null : BoundLayoutOrder,
            exteriorLayout ? BindLayoutPart : null))
            yield return entity;

        NativePlacementBinding? BindLayoutPart(NativeObjectInstruction source)
        {
            if (source.Opcode != 8 || BoundExteriorPart(source.Id)) return null;
            // even a PART without a presenter reserves its tile before the next random enemy.
            GD.Print($"{source.Source}: reserving tile for unbound PART ${source.Id:x2}:${source.SubId:x2}.");
            return new(layoutOrder++, static (_, _) => []);
        }

        int? BoundLayoutOrder(NativeObjectInstruction source)
        {
            if (exteriorLayout && (source.Opcode is 6 or 7 or 10 || source is { Opcode: 9, Flags: 1 } ||
                source is { Opcode: 9, Flags: 2, Id: SeasonsBuriedMoldorm.PartId, SubId: 0 } ||
                source.Opcode == 8 && BoundExteriorPart(source.Id)))
                return layoutOrder++;
            if (source is { Opcode: 7, Id: 0x5a }) return 0;
            if (source.IsInteraction && BindNavigationInteraction(source, group) is not null) return 0;
            GD.Print($"{source.Source}: layout navigation; unbound object ${source.Id:x2}:${source.SubId:x2} opcode ${source.Opcode:x2} remains unsupported.");
            return null;
        }
    }

    private delegate IRoomEntity? NavigationInteraction(SeasonsRoomEntityFactory factory, NativeObjectInstruction source, OracleRoomData room);
    private SeasonsGameplaySession Session => session;

    private const int MoblinFlagSubId = 0x0c;
    private readonly IReadOnlyList<VolcanoStep>[] _volcanoSteps =
    [
        VolcanoStep.Load(SeasonsGameContent.AssetRoot + "effects/volcano_script_00.tsv", 6),
        VolcanoStep.Load(SeasonsGameContent.AssetRoot + "effects/volcano_script_01.tsv", 7)
    ];
    private DecorationRoomEntity CreateMoblinFlag(NativeObjectInstruction source, OracleRoomData room) =>
        _common.CreateMoblinFlag(new(source.X, source.Y), source.SubId, ObjectDrawPriority.FixedHighPriorityZIndex,
            () => session.Save.HasGlobalFlag(SeasonsGlobalFlag.MoblinsKeepDestroyed), () =>
            {
                // PALH_57 copies w2TilesetBgPalettes[4] ($dea0) to OBJ6, even though the flag uses OBJ5.
                const int background = 4, sprite = 6;
                var palettes = session.World.SpritePalettes;
                for (int shade = 0; shade < palettes.GetLength(1); shade++)
                    palettes[sprite, shade] = room.TilesetPaletteColor(background, shade);
            });

    // layout-only rooms admit exactly these interactions before allocating a native slot.
    private static NavigationInteraction? BindNavigationInteraction(NativeObjectInstruction source, int group) => source switch
    {
        { Id: 0x59, SubId: 0 } =>
            static (factory,row,room) => new SeasonsLostWoodsSwordRoomEntity(factory.Session,factory.TalkNpcs,row,room),
        { Opcode: 1 or 2, Id: SeasonsInteractionId.Conveyor or InteractionId.MovingSideScrollPlatform } =>
            static (factory, row, _) => factory.CreateSidePlatform(row),
        { Opcode: 1 or 2, Id: InteractionId.DisappearingPlatform } =>
            static (factory, row, _) => factory._common.CreateDisappearingPlatform(row),
        { Opcode: 2, Id: SeasonsInteractionId.SmallVolcano, SubId: 0 or 1 } =>
            static (factory, row, _) => new VolcanoEruptionRoomEntity(new(row.X, row.Y),
                factory._volcanoSteps[row.SubId], (VolcanoRockKind)row.SubId, repeat: false, factory.Session.Entities),
        { Id: SeasonsInteractionId.FlyingRooster, SubId: 0 or 1 } =>
            static (factory, row, room) => new SeasonsFlyingRooster(factory.Session, factory.TalkNpcs, row, room),
        { Id: SeasonsInteractionId.ShipAndFlag, SubId: MoblinFlagSubId } =>
            static (factory, row, room) => factory.CreateMoblinFlag(row, room),
        { Id: InteractionId.Shopkeeper, SubId: 0 } =>
            static (factory, row, room) => new HoronShopkeeper(factory.Session, factory.TalkNpcs, row, room),
        { Id: InteractionId.ShopItem, SubId: ShopRules.Hearts or ShopRules.Shield or ShopRules.Bombs } =>
            static (factory, row, room) => new HoronShopItem(factory.Session, factory.TalkNpcs, row, room,
                factory._shopDigits ??= new(() => ShopItem.BuildPriceDigitTextures(room))),
        { Id: SeasonsInteractionId.Miscellaneous1, SubId: SeasonsTarmRuinsPuzzle.Stairs or SeasonsTarmRuinsPuzzle.SeasonalWall or
            SeasonsTarmRuinsPuzzle.EscapedLostWoods or SeasonsTarmRuinsPuzzle.FlowerPath } =>
            static (factory, row, room) => new SeasonsTarmRuinsPuzzle(factory.Session, row, room),
        { Id: SeasonsInteractionId.Miscellaneous1, SubId: 0x13 } =>
            static (factory, row, room) => new NativeStateZeroInteractionRoomEntity(NpcCharacter.CreateLogicOnly(room, row),
                factory.Session.Memory, factory.Session.Link, () =>
                {
                    var session = factory.Session;
                    if (!session.Save.HasGlobalFlag(SeasonsGlobalFlag.ImpaAskedToSaveZelda) ||
                        session.Save.HasGlobalFlag(SeasonsGlobalFlag.ZeldaSavedFromVire)) return false;
                    session.Memory.SetField("wcc85", 0x80);
                    return true;
                }),
        { Id: SeasonsInteractionId.Miscellaneous1, SubId: SeasonsFloodgateKeyholeRoomEntity.Keyhole } =>
            static (factory, row, _) => new SeasonsFloodgateKeyholeRoomEntity(factory.Session, factory.TalkNpcs, row),
        { Id: SeasonsInteractionId.Miscellaneous1, SubId: SeasonsDragonKeyholeRoomEntity.Keyhole } =>
            static (factory, row, _) => new SeasonsDragonKeyholeRoomEntity(factory.Session, factory.TalkNpcs, row),
        { Id: SeasonsInteractionId.Miscellaneous1, SubId: SeasonsFloodgateRoomEntity.Keeper or SeasonsFloodgateRoomEntity.Drain or SeasonsFloodgateRoomEntity.Key } =>
            static (factory, row, room) => new SeasonsFloodgateRoomEntity(factory.Session, factory.TalkNpcs, row, room),
        { Id: SeasonsInteractionId.Miscellaneous1, SubId: SeasonsMasterDiverPuzzle.SubId } =>
            static (factory, row, room) => new SeasonsMasterDiverPuzzle(factory.Session, row, room,
                factory.TalkNpcs.Program(row.Id, row.SubId, 0)),
        { Id: SeasonsInteractionId.JewelHelper, SubId: SeasonsJewelGate.SubId } =>
            static (factory, row, room) => new SeasonsJewelGate(factory.Session, factory.TalkNpcs, row, room),
        { Id: SeasonsInteractionId.JewelHelper, SubId: SeasonsUnderwaterJewel.SubId } =>
            static (factory, row, room) => new SeasonsUnderwaterJewel(factory.Session, row, room,
                CutsceneCommandCatalog.Load(factory.AssetRoot + "cutscenes/jewel_underwater.tsv")),
        { Id: SeasonsInteractionId.JewelHelper, SubId: SeasonsJewelBridge.SubId } =>
            static (factory, row, room) => factory.CreateJewelBridge(row, room),
        { Id: SeasonsInteractionId.JewelHelper, SubId: SeasonsJewelMoldorm.SubId } =>
            static (factory, row, room) => new SeasonsJewelMoldorm(factory.Session, row, room,
                factory.TalkNpcs.NativeTable("jewel-puffs"), factory.TalkNpcs.NativeTable("jewel-moldorm"),
                CutsceneCommandCatalog.Load(factory.AssetRoot + "cutscenes/jewel_moldorm.tsv")),
        { Id: SeasonsInteractionId.JewelHelper, SubId: SeasonsJewelChestScript.First or SeasonsJewelChestScript.Second } =>
            static (factory, row, room) => new SeasonsJewelChestScript(factory.Session, row, room,
                CutsceneCommandCatalog.LoadPrograms(factory.AssetRoot + "cutscenes/jewel_chests.tsv")[
                    SeasonsJewelChestScript.Program(row.SubId)]),
        { Id: SeasonsInteractionId.JewelHelper, SubId: SeasonsPyramidJewelHelper.Chest or SeasonsPyramidJewelHelper.Jewel } =>
            static (factory, row, room) => factory.CreateJewelHelper(row, room),
        { Id: SeasonsInteractionId.DatingRosa, SubId: 2 } =>
            static (factory, row, room) => new StarOreSearch(factory.Session, factory.TalkNpcs, row, room),
        { Id: SeasonsInteractionId.DatingRosa, SubId: 0 } =>
            static (factory, row, room) => new RosaDate(factory.Session, factory.TalkNpcs, row, room),
        { Id: SeasonsInteractionId.SubrosianShop } =>
            static (factory, row, room) => new SubrosianMarketItem(factory.Session, factory.TalkNpcs, row, room),
        { Id: SeasonsInteractionId.SpecialWarp, SubId: 0 } =>
            static (factory, row, room) => new SeasonsChimneyRoomEntity(factory.Session.Memory, room, row),
        { Id: SeasonsInteractionId.SpecialWarp } when SeasonsWaterfallRoutes.BySubId.ContainsKey(source.SubId) =>
            static (factory, row, _) => new SeasonsWaterfallWarpRoomEntity(factory.Session.Memory, row,
                SeasonsWaterfallRoutes.BySubId[row.SubId], factory.Session.Entities.SetNativeActiveMusic),
        { Id: SeasonsInteractionId.SpecialWarp } when SeasonsInteractionWarps.HasDestination(source) =>
            static (factory, row, room) => new DiveWarpRoomEntity(factory.Session.Memory, row.Id, row.SubId,
                new(row.X, row.Y), radiusPixels: SeasonsInteractionWarps.DiveRadius(row), unpackedPosition: null,
                position => SeasonsInteractionWarps.Create(row, room, position),
                warp => factory.Session.Transitions.RequestNativeFadeOutWarp(warp)),
        { Id: SeasonsInteractionId.Miscellaneous2, SubId: SeasonsToggleBlocksResetRoomEntity.SubId } =>
            static (factory, _, _) => new SeasonsToggleBlocksResetRoomEntity(factory.Session.Memory),
        { Id: SeasonsInteractionId.Miscellaneous1,
            SubId: SeasonsStaticTreasureRoomEntity.DragonKey or SeasonsStaticTreasureRoomEntity.HeartPiece
                or SeasonsStaticTreasureRoomEntity.GashaSeed or SeasonsStaticTreasureRoomEntity.UnderwaterGashaSeed
                or SeasonsStaticTreasureRoomEntity.BananaTree or SeasonsStaticTreasureRoomEntity.HardOre } =>
            static (factory, row, room) => new SeasonsStaticTreasureRoomEntity(row, room, factory.Session.Entities),
        { Opcode: 2, Id: SeasonsInteractionId.Miscellaneous1, SubId: OverworldSwitchBridge.Natzu } =>
            static (factory, row, room) => factory._common.CreateSwitchBridge(
                new(room.Group, room.Id, row.Address, row.Id, row.SubId, room.GetPackedPosition(new(row.X, row.Y)),
                    OverworldSwitchBridge.SwitchMask, TriggerPredicate.None, true), room),
        { Id: SeasonsInteractionId.Miscellaneous1, SubId: SeasonsHoronPortalBridge.SubId } =>
            static (factory, _, room) => new SeasonsHoronPortalBridge(factory.Session, room),
        { Id: SeasonsInteractionId.Miscellaneous1, SubId: SeasonsRemovableObject.SubId } =>
            static (factory, row, room) => new SeasonsRemovableObject(factory.Session, room, row),
        { Id: SeasonsInteractionId.Miscellaneous1, SubId: SeasonsBuriedPrize.Ore } =>
            static (factory, row, room) => new SeasonsBuriedPrize(factory.Session, room, row),
        { Id: SeasonsInteractionId.Miscellaneous1, SubId: SeasonsTickTockEntrance.SubId } =>
            static (factory, row, room) => new SeasonsTickTockEntrance(factory.Session, room, row),
        { Id: SeasonsInteractionId.StrangeBrothersHiding, SubId: 0 } =>
            static (factory, row, room) => new SeasonsBrothersChase(factory.Session, factory.TalkNpcs, row, room),
        { Id: SeasonsInteractionId.StealingFeather, SubId: SeasonsStrangeBrothers.Trigger or SeasonsStrangeBrothers.Reset } or
        { Id: SeasonsInteractionId.Subrosian, SubId: SeasonsStrangeBrothers.FirstInHouse or SeasonsStrangeBrothers.SecondInHouse } =>
            static (factory, row, room) => new SeasonsStrangeBrothers(factory.Session, factory.TalkNpcs, row, room),
        { Id: SeasonsInteractionId.PortalSpawner, SubId: 0 } =>
            static (factory, row, room) => new SeasonsPortalSpawnerRoomEntity(factory.Session, factory.TalkNpcs, row, room),
        { Id: SeasonsInteractionId.BlainoScript, SubId: 0 } =>
            static (factory, row, room) => new SeasonsBoxingRoomEntity(factory.Session, factory.TalkNpcs, row, room),
        { Id: InteractionId.BusinessScrub, SubId: 0 or 3 or MtCuccoBusinessScrub.Shield or 9 or 0x0a } =>
            static (factory, row, room) => factory.CreateBusinessScrub(row, room),
        { Id: SeasonsInteractionId.Miscellaneous1, SubId: SeasonsTriggeredRingRoomEntity.GreenJoy or SeasonsTriggeredRingRoomEntity.RandomDig } =>
            static (factory, row, room) => new SeasonsTriggeredRingRoomEntity(factory.Session.Entities, room, row),
        { Id: SeasonsInteractionId.CompanionSpawner, SubId: RickyPreset or SunkenCityPreset or MtCuccoPreset } =>
            static (factory, row, room) => factory.CreateAnimalPreset(row, room),
        { Id: SeasonsInteractionId.CompanionSpawner, SubId: 6 } =>
            static (factory, row, _) => new CompanionPresetSpawnerRoomEntity(row.Id, row.SubId, () =>
            {
                var session = factory.Session;
                if (session.Inventory.AnimalCompanion != SpecialObjectId.Ricky && session.Inventory.FluteIcon != 0)
                    session.Save.WriteField("wRickyState", (byte)(session.Save.ReadField("wRickyState") | SeasonsCompanionInteraction.HasLeft));
            }),
        { Id: SeasonsInteractionId.CompanionScripts, SubId: SeasonsCompanionInteraction.RickyFarewell or
            SeasonsCompanionInteraction.SunkenCityEntrance or SeasonsCompanionInteraction.RickyGloves or
            SeasonsCompanionInteraction.DimitriRescue or SeasonsCompanionInteraction.MtCuccoMoosh or
            SeasonsCompanionInteraction.MoblinRestHouse or
            SeasonsCompanionInteraction.DimitriBoundary or SeasonsCompanionInteraction.NorthHoronEntry } =>
            static (factory, row, room) => new SeasonsCompanionInteraction(factory.Session, factory.TalkNpcs, row, room),
        { Id: SeasonsInteractionId.SunkenCityBullies, SubId: >= 0 and <= 2 } =>
            static (factory, row, room) => new SeasonsSunkenCityBully(factory.Session, factory.TalkNpcs, row, room),
        { Id: InteractionId.CompanionTutorial, SubId: <= CompanionTutorialRoomEntity.SeasonsMooshFloat } =>
            static (factory, row, room) => factory.CreateCompanionTutorial(row, room),
        { Id: SeasonsInteractionId.Troy, SubId: 0 } =>
            static (factory, row, room) => new SeasonsTroyRoomEntity(factory.Session, factory.TalkNpcs, row, room, factory._common),
        { Id: SeasonsInteractionId.LinkedMasterDiver, SubId: 0 } =>
            static (factory, row, room) => new SeasonsLinkedMasterDiver(factory.Session, factory.TalkNpcs, row, room),
        { Id: SeasonsInteractionId.DekuScrub, SubId: <= 2 } =>
            static (factory, row, room) => new SeasonsDekuScrubRoomEntity(factory.Session, factory.TalkNpcs, row, room),
        { Id: InteractionId.GashaSpot } =>
            static (factory, row, room) => factory.CreateGashaSpot(row, room),
        { Id: SeasonsInteractionId.BombFlower, SubId: 0 } =>
            static (factory, row, room) => new SeasonsBombFlowerRoomEntity(factory.Session, factory.TalkNpcs, row, room),
        { Id: SeasonsInteractionId.Holly, SubId: 1 } =>
            static (factory, row, room) => new SeasonsHollySnowRoomEntity(factory.Session, room, row),
        { Id: SeasonsInteractionId.HeadSmelter, SubId: SeasonsHeadSmelter.Temple or SeasonsHeadSmelter.Furnace } =>
            static (factory, row, room) => new SeasonsHeadSmelter(factory.Session, factory.TalkNpcs, row, room),
        { Id: SeasonsInteractionId.SeasonSpiritsScripts } =>
            static (factory, row, room) => new SeasonsTempleScriptRoomEntity(factory.Session, factory.TalkNpcs, factory.Rod, row, room),
        { Id: SeasonsInteractionId.GetRodOfSeasons, SubId: >= 0 and <= 3 } =>
            static (factory, row, room) => new SeasonsRodAcquisitionRoomEntity(factory.Session, factory.TalkNpcs, factory.Rod, row, room),
        { Id: SeasonsInteractionId.GetRodOfSeasons } =>
            static (factory, row, _) => factory.CreateOpeningActor(row),
        { Id: InteractionId.BipinBlossomFamilySpawner, SubId: 0 or 1 } =>
            static (factory, row, room) => new SeasonsFamilySpawner(factory.Session, factory.TalkNpcs, row, room),
        { Id: SeasonsInteractionId.Ingo, SubId: 0 } =>
            static (factory, row, room) => new SeasonsIngoRoomEntity(factory.Session, factory.TalkNpcs, row, room),
        { Id: SeasonsInteractionId.GuruGuru, SubId: 0 } =>
            static (factory, row, room) => new SeasonsGuruGuruRoomEntity(factory.Session, factory.TalkNpcs, row, room),
        { Id: SeasonsInteractionId.MiscStaticObjects, SubId: SeasonsStaticDecoration.Windmill or SeasonsStaticDecoration.FamilyHouse or
            SeasonsStaticDecoration.FountainBase or SeasonsStaticDecoration.FountainSpray or SeasonsStaticDecoration.Vase or >= 0x0a and <= 0x0d } =>
            static (factory, row, room) => new SeasonsStaticDecoration(factory.Session, factory.TalkNpcs, row, room),
        { Id: SeasonsInteractionId.GnarledKeyhole } =>
            static (factory, row, _) => new SeasonsGnarledKeyholeRoomEntity(factory.Session, factory.TalkNpcs, row),
        { Id: 0xb3, SubId: 0 } => static (factory, row, _) => new SeasonsWitchesCutscene(factory.Session, row),
        { Id: SeasonsInteractionId.MakuCutscenes, SubId: >= 0 and <= 8 } =>
            static (factory, row, _) => new SeasonsRemoteMakuRoomEntity(factory.Session, factory.Essences, factory.TalkNpcs, row),
        { Id: SeasonsInteractionId.MakuCutscenes, SubId: 0x0a } => CreateMakuTree,
        { Id: SeasonsInteractionId.MakuTree, SubId: 0 } when group == 2 => CreateMakuTree,
        { Id: SeasonsInteractionId.KingMoblin or SeasonsInteractionId.Moblin, SubId: 0 } =>
            static (factory, row, room) => new SeasonsHouseMoblin(factory.Session, factory.TalkNpcs, room, row),
        { Id: SeasonsInteractionId.MoblinHouseExplosion, SubId: 2 } or
        { Id: SeasonsInteractionId.MoblinHouseInterior, SubId: 0 } =>
            static (factory, row, room) => new SeasonsMoblinHouse(factory.Session, factory.TalkNpcs, room, row,
                (position, tile) => factory._common.SetPuzzleTile(room, position, tile)),
        { Id: SeasonsInteractionId.MoblinKeepScenes, SubId: <= 2 } =>
            static (factory, row, room) => new SeasonsMoblinKeepEntrance(factory.Session, factory.TalkNpcs, room, row),
        { Id: SeasonsInteractionId.ZeldaKidnappedRoom, SubId: 0 } =>
            static (factory, row, room) => new SeasonsZeldaRescueRoom(factory.Session, factory.TalkNpcs, room, row),
        { Id: SeasonsInteractionId.ZeldaVillagersRoom, SubId: 0 } =>
            static (factory, row, room) => new SeasonsZeldaVillagersRoom(factory.Session, factory.TalkNpcs, room, row),
        { Id: SeasonsInteractionId.Impa, SubId: 3 } or { Id: SeasonsInteractionId.Zelda, SubId: 8 } when group == 2 =>
            static (factory, row, room) => factory.Session.Memory.ReadField("wIsLinkedGame") != 0
                ? new SeasonsMakuVisitor(factory.Session, factory.TalkNpcs, row, room) : new SeasonsUnlinkedInteractionRoomEntity(factory.Session.Memory, row),
        { Id: SeasonsInteractionId.WoodenTunnel, SubId: >= 0 and <= 3 } =>
            static (factory, row, room) => new SeasonsWoodenTunnelRoomEntity(factory.Session, factory.TalkNpcs, row, room),
        { Id: SeasonsInteractionId.SpringbloomFlower, Opcode: 1 or 2 } =>
            static (factory, row, room) => new SeasonsNpcSpringBloomRoomEntity(factory.Session, factory.TalkNpcs, row, room),
        _ when SeasonsTalkNpcDatabase.Supports(source.Id, source.SubId) =>
            static (factory, row, room) => factory.CreateTalkNpc(row, room),
        _ => null
    };

    private MovingSideScrollPlatformRoomEntity CreateSidePlatform(NativeObjectInstruction source)
    {
        if (source.Id == SeasonsInteractionId.Conveyor)
        {
            _conveyors ??= DungeonInteractionDatabase.LoadPlatforms(AssetRoot, conveyor: true);
            return new(new(source.X, source.Y), _conveyors[source.SubId],
                _conveyorVisual ??= DungeonInteractionVisual.LoadStandalone(AssetRoot, "conveyor"),
                session.Memory, owner.PlatformRiding, UnicornsCaveData.Shared.Values("interactionCodea2@directions", 16));
        }
        _sidePlatforms ??= DungeonInteractionDatabase.LoadPlatforms(AssetRoot);
        if (!_sidePlatforms.TryGetValue(source.SubId, out var script))
            throw new NotSupportedException($"{source.Source}: missing Seasons INTERAC $a1:${source.SubId:x2} movement script.");
        return new(new(source.X, source.Y), script,
            _sideVisual ??= DungeonInteractionVisual.LoadStandalone(AssetRoot, "side_platform"), session.Memory, owner.PlatformRiding);
    }

    private static IRoomEntity CreateMakuTree(SeasonsRoomEntityFactory factory, NativeObjectInstruction source, OracleRoomData room) =>
        new SeasonsMakuTreeRoomEntity(factory.Session, factory.TalkNpcs, factory.Essences, source, room);

    private SeasonsOpeningActor CreateOpeningActor(NativeObjectInstruction source) =>
        new(session, source.Id, source.SubId, new(source.X, source.Y), source.Var03);

    public IRoomEntity? CreateStreamInteraction(NativeObjectInstruction source, OracleRoomData room, EnemyPlacementContext placement)
    {
        if (_common.TryCreateStreamInteraction(source, room, placement, _torches) is { } common) return common;
        if (room.Group == 3 && room.Id == 0x91 && source.Id is InteractionId.Vasu or InteractionId.RingHelpBook)
            return CreateVasuActor(source, room);
        if (BindNavigationInteraction(source, room.Group) is { } create) return create(this, source, room);
        return source switch
        {
            { Id: SeasonsInteractionId.MagnetSpinner, SubId: 0 or >= 0x80 and <= 0x87 } => new MagnetSpinner(session, new(source.X, source.Y), source.SubId),
            { Id: SeasonsInteractionId.ReverseArmos } => new ReverseArmos(session, (byte)room.GetPackedPosition(new(source.X, source.Y))),
            { Id: SeasonsInteractionId.FourChests } => new ArmosChests(session, (position, tile) => _common.SetPuzzleTile(room, position, tile)),
            { Id: 0x1d } => new SeasonsRupeeRoomEntity(session,SeasonsRupeeRooms.Shared.Get(room,source.SubId)),
            { Id: 0x50, SubId: >= 0 and <= 3 } => new SeasonsSpiritRoomEntity(session, TalkNpcs, source, room, Rod),
            {Id:0x6c,SubId:0 or 1}=>new SeasonsRosaChaseRoomEntity(session,TalkNpcs,source,room),
            {Id:0x6a,SubId:>=0 and <=3}=>new SeasonsDanceRoomEntity(session,TalkNpcs,source,room),
            { Id: 0x68, SubId: 0 } => new SeasonsGrabbableIce(session, TalkNpcs, source, room, BossBracelet),
            { Id: 0x69, SubId: 0 } => new SeasonsFreezingLavaEvent(session, TalkNpcs, source, room),
            { Id: 0x66, SubId: 0 or 1 } => new SeasonsArmosButtonPuzzle(session, source, room),
            { Id: 0x67, SubId: 0 } => new SeasonsArmosPatternPuzzle(session, TalkNpcs, source, room),
            { Id: SeasonsInteractionId.Miscellaneous1, SubId: 0x23 or 0x24 } =>
                new SeasonsDungeonOrderedTrigger(session, source, room),
            { Id: 0x7c, SubId: 0 or 1 } => new TrampolineRoomEntity(source, room, session,
                _trampoline ??= DungeonInteractionVisual.LoadStandalone(AssetRoot, "trampoline")),
            {Id:InteractionId.Essence,SubId:0} when session.Rooms.CurrentDungeonIndex is >= 1 and <= 8 => new DungeonEssence(
                owner, new(room.Group,room.Id,source.Address,DungeonObjectKind.Essence,source.Id,source.SubId,source.Y,source.X,DungeonObjectCondition.Always,source.Source),
                Essences.Visual($"essence-{session.Rooms.CurrentDungeonIndex-1}"),Essences.Visual("pedestal"),Essences.Visual("glow"),room,
                session.Save.HasRoomFlag(room.Group,room.Id,OracleSaveData.RoomFlagItem),owner.AnimationTick,owner.OnDungeonEssenceTriggered,Essences.Essence(session.Rooms.CurrentDungeonIndex-1,room)),
            {Id:SeasonsInteractionId.Miscellaneous1,SubId:0x1f or 0x20}=>new SeasonsStaticTreasureRoomEntity(source,room,owner),
            {Id:SeasonsInteractionId.Miscellaneous1,SubId:0x26}=>new SeasonsTempleFallenTextRoomEntity(session,TalkNpcs,source,room),
            {Id:0xc6,SubId:0}=>new SeasonsHerosCaveSwordRoomEntity(session,HerosCave,
                HerosCave.CreateSword(new(source.X,source.Y),session.World.SpritePalettes)),
            { Id: SeasonsInteractionId.DancingDragonFloorTrap, SubId: 0 } =>
                new DancingDragonFloorTrap(owner, rooms, _common, room, source, DancingDragon.FloorTiles),
            { Id: SeasonsInteractionId.Miscellaneous2, SubId: 0 } => new SeasonsTimedBridgeRoomEntity(
                owner, (position, tile) => _common.SetPuzzleTile(room, position, tile)),
            { Id: SeasonsInteractionId.Miscellaneous2, SubId: 1 or 2 } => new SeasonsUnlinkedInteractionRoomEntity(session.Memory,source),
            { Id: SeasonsInteractionId.Miscellaneous2, SubId: 0x0c } => new SeasonsDungeonWarpTitleRoomEntity(session.Memory, room.GetPackedPosition(new(source.X,source.Y)),
                () => owner.DoorPaletteFadeActive, DungeonEntrances.Entry(2), (id,message) => session.ShowText(id,message)),
            {Id:SeasonsInteractionId.Miscellaneous1,SubId:0x1d} => new SeasonsTorchPuzzleRoomEntity(session.Rooms, room, source, () =>
            {
                var state = _torches as DarkRoomState ?? new DarkRoomState(room, LightableTorchDatabase.For(AssetRoot), owner.RoomTransitionOwnsPalette);
                _torches = state;
                owner.ParseNativeObjectStream("objectData7e96", placement);
                return state;
            }),
            {Id:InteractionId.DungeonStuff,SubId:0} when session.Rooms.CurrentDungeonIndex >= 0 =>
                new DungeonEntranceRoomEntity(new(source.X,source.Y),DungeonEntrances.Entry(session.Rooms.CurrentDungeonIndex),
                    DungeonEntrances.EntryMinimumY,DungeonEntrances.EntryRadius,session.Memory,
                    dungeon=>StaticObjectState.LoadDungeon(session.Memory,dungeon),
                    (id,message)=>{session.ShowText(id,message);session.Checkpoints.RecordCurrentPoint();}),
            { Id: InteractionId.DungeonScript } => CreateDungeonScript(source, room),
            _ => CreateOpeningActor(source)
        };
    }

    private IRoomEntity CreateDungeonScript(NativeObjectInstruction source, OracleRoomData room)
    {
        var scripts = _dungeonScripts ??= new(AssetRoot);
        var entry = scripts.Resolve(session.Rooms.CurrentDungeonIndex, source);
        return entry.Kind switch
        {
            SeasonsDungeonScriptDispatch.Handler.Program =>
                new SeasonsDungeonScriptRoomEntity(owner, rooms, source, room, scripts, entry, _common, _torches, session,
                    instruction => CreateStreamInteraction(instruction, room, default) ?? throw new InvalidOperationException("Missing native trampoline binding."),
                    (id,sub,position) => CreatePoeSister(new(AssetRoot,id,sub,
                        ObjectCollisionDatabase.For(AssetRoot).EnemyMode(id),0,0,"scripts2.explorersCrypt_PoeSister"),room,position)),
            SeasonsDungeonScriptDispatch.Handler.TriggerChest => _common.CreateTriggerChest(source, room),
            _ => throw new NotSupportedException($"{source.Source}: INTERAC $20:${source.SubId:x2} script {entry.Script} is unbound.")
        };
    }

    private IRoomEntity CreatePoeSister(EnemyCombatSourceDescriptor source,OracleRoomData room,Vector2 position)
    {
        if(source.SubId==1&&_torches is not DarkRoomState)
            _torches=new DarkRoomState(room,LightableTorchDatabase.For(AssetRoot),transitionOwnsPalette:true,initialParameter:0);
        return new PoeSisterRoomEntity(new PoeSisterCharacter(session,room,_torches,position,source.Id,source.SubId),source,session);
    }

    private IRoomEntity CreatePoeDarkPart(PoeDarkRoomSpawn spawn,OracleRoomData room)
    {
        if(spawn.State is not DarkRoomState dark)throw new InvalidOperationException("Paired Poe room requires its shared darkness owner.");
        dark.InitializeNativeCounts(4,4);
        return new DarkRoomHandlerRoomEntity(new(room.Group,room.Id,0,DarkRoomDatabaseObjectKind.Handler,
            PartId.DarkRoomHandler,0,0,0,0,0,"-","poeSister2.s:@state0"),room,
            LightableTorchDatabase.For(AssetRoot),dark,owner,initialLitCount:4);
    }

    private IRoomEntity CreateGashaSpot(NativeObjectInstruction source, OracleRoomData room)
    {
        var database = GashaSpotDatabase.For(AssetRoot);
        if (!database.TryGetSpot(room.Group, room.Id, out var spot) || spot.SubId != source.SubId ||
            spot.X != source.X || spot.Y != source.Y)
            throw new InvalidOperationException($"{source.Source}: INTERAC $b6 disagrees with its imported spot.");
        return GashaSpotInteraction.Create(database, spot, room, session.Save, owner);
    }

    private IRoomEntity CreateVasuActor(NativeObjectInstruction source, OracleRoomData room)
    {
        var npc = TalkNpcs.Create(source, room, session.World.SpritePalettes);
        npc.SetScriptVisible(true);
        if (source.Id == InteractionId.RingHelpBook) npc.SetBasePalette(npc.Record.Palette + source.SubId);
        return new VasuShopNpcRoomEntity(npc, session.Vasu);
    }

    private static bool BoundExteriorPart(int id) => id is PartId.Switch or PartId.OwlStatue or MoblinCannonRoomEntity.PartId;

    public IRoomEntity CreatePlacedPart(RoomObjectRecord source,OracleRoomData room)
    {
        if (source.Id == 0x0d)
        {
            var collisions = ObjectCollisionDatabase.For(AssetRoot);
            var radii = collisions.PartRadii(source.Id);
            var eye = new SeedShooterEyeStatueRecord(source.Order, (byte)source.SubId, (byte)source.PackedPosition,
                0x2d, 0x72, 0x82, (byte)radii.RadiusY, (byte)radii.RadiusX, source.Source);
            return new SeedShooterEyeStatueRoomEntity(eye,
                collision => collisions.PartEnabled(source.Id, collision) && collisions.Effect(0x82, collision) == CollisionEffect.Effect20 ? 0 : null,
                DungeonInteractionVisual.LoadStandalone(AssetRoot, "slingshot_eye_statue"), owner.SetTrigger, consumesSeed:true);
        }

        if (source.Id == CannonArrowShooterRoomEntity.PartId)
            return new CannonArrowShooterRoomEntity(owner, room, source);
        if (source.Id is PartId.FallingFire or DungeonFire.DragonHead)
        {
            Vector2 origin = new((source.PackedPosition & 15) * 16 + 8, (source.PackedPosition & 0xf0) + 8);
            return source.Id == PartId.FallingFire
                ? new FallingFireRoomEntity(owner, owner.FireParts, source.SubId, origin)
                : new DungeonFire(owner, origin, source.Id, source.SubId);
        }
        if (source is { Kind: RoomObjectKind.ParameterPart, Id: SeasonsBuriedMoldorm.PartId, SubId: 0 })
            return new SeasonsBuriedMoldorm(session.Memory, source, TalkNpcs.NativeTable("buried-moldorm"));
        if (source is { Id: SeasonsMoblinHouseBomb.PartId, SubId: 0 })
            return new SeasonsMoblinHouseBomb(session, source);
        if (source is { Kind: RoomObjectKind.ReservingPart, Id: MoblinCannonRoomEntity.PartId })
            return new MoblinCannonRoomEntity(source, Cannons, owner, session.Save,
                (position, tile) => _common.SetPuzzleTile(room, position, tile));
        if (source is { Id: PartId.LightableTorch, SubId: 0 })
            return new LightableTorchRoomEntity(_torches, source.PackedPosition, LightableTorchDatabase.For(AssetRoot),
                owner.OnSoundRequested, (position, tile) => _common.SetPuzzleTile(room, position, tile), room.Group);
        if (source is { Id: PartId.DarkRoomHandler, SubId: 0 or 1 } && _torches is not DarkRoomState)
            _torches = new DarkRoomState(room, LightableTorchDatabase.For(AssetRoot), owner.RoomTransitionOwnsPalette);
        if (source is { Id: PartId.DarkRoomHandler, SubId: 0 or 1 } && _torches is DarkRoomState dark)
            return new DarkRoomHandlerRoomEntity(new(source.Group, source.Room, source.Order,
                DarkRoomDatabaseObjectKind.Handler, source.Id, source.SubId, -1, -1, source.PackedPosition, 0, "-", source.Source),
                room, LightableTorchDatabase.For(AssetRoot), dark, owner);
        return _common.TryCreatePlacedPart(source,room)??
            throw new NotSupportedException($"{source.Source}: Seasons PART${source.Id:x2}:${source.SubId:x2} has no native construction binding.");
    }

    public void ValidateDebugNativeInteractions(OracleRuntimeState memory)
    {
        _common.ValidateDebugMinecarts(memory);
        for(int slot=2;slot<16;slot++)
        {
            int address=NativeObjectSlotBytes.AddressForPool(NativeObjectPool.Interaction, slot);
            if(memory.ReadWramByte(address)==0)continue;
            int id=memory.ReadWramByte(address+1),subid=memory.ReadWramByte(address+2);
            if (id == SeasonsInteractionId.FlyingRooster && (subid == 0x80 || memory.ReadWramByte(address + 4) >= 2))
                throw new NotSupportedException($"flyingRooster.s: INTERAC $8c:${subid:x2} slot ${slot:x2} cannot reconstruct an active flight.");
            if (id is InteractionId.BipinBlossomFamilySpawner or InteractionId.Bipin or InteractionId.Blossom or InteractionId.Child)
                throw new NotSupportedException($"bipinBlossomFamilySpawner.s: INTERAC${id:x2}:${subid:x2} slot${slot:x2} family script and movement cursors cannot be reconstructed.");
            if (id is InteractionId.Shopkeeper or InteractionId.ShopItem)
                throw new NotSupportedException($"shopkeeper.s: INTERAC${id:x2}:${subid:x2} slot${slot:x2} held stock and script cursor cannot be reconstructed.");
            if(id==0x6a)throw new NotSupportedException($"danceHallMinigame.s: INTERAC$6a:${subid:x2} slot${slot:x2} has no transient script/dance reconstruction.");
            if (id is 0x6c or SeasonsInteractionId.StrangeBrothersHiding)
                throw new NotSupportedException($"subrosiansHiding.s: INTERAC${id:x2}:${subid:x2} slot${slot:x2} chase cursors and detection rays cannot be reconstructed.");
            // shortcut: restore the script cursor and entrance graphics before admitting active captures.
            if (id == SeasonsInteractionId.Miscellaneous1 && subid is SeasonsFloodgateKeyholeRoomEntity.Keyhole
                or SeasonsDragonKeyholeRoomEntity.Keyhole or SeasonsDamRoomEntity.Dam)
                throw new NotSupportedException($"miscellaneous1.s: INTERAC$6b:${subid:x2} slot${slot:x2} has no transient keyhole script reconstruction.");
            if(id is SeasonsInteractionId.GnarledKeyhole or 0x4b)
                throw new NotSupportedException($"gnarledKeyhole.s: INTERAC${id:x2}:${subid:x2} slot${slot:x2} has no transient debug reconstruction.");
            // shortcut: Maku's scripts and bubble need transient reconstruction before admitting active captures.
            if(id==0x87 || id==0x22&&subid==0x0a)
                throw new NotSupportedException($"Seasons INTERAC${id:x2}:${subid:x2} slot${slot:x2}: Maku sequence has no transient debug reconstruction.");
            // shortcut: native dialogue/flower lanes need transient reconstruction before admitting debug captures.
            if (id is SeasonsInteractionId.SpringbloomFlower or SeasonsInteractionId.LinkedMasterDiver ||
                id == SeasonsInteractionId.Miscellaneous1 && subid is SeasonsFloodgateRoomEntity.Keeper or SeasonsFloodgateRoomEntity.Drain or SeasonsFloodgateRoomEntity.Key ||
                SeasonsTalkNpcDatabase.Supports(id, subid))
                throw new NotSupportedException($"Seasons INTERAC${id:x2}:${subid:x2} slot${slot:x2}: native dialogue/flower state has no transient debug reconstruction.");
            // shortcut: the first-sword sequence has no event snapshot; add one before admitting active captures.
            if(id==0xc6 && memory.ReadWramByte(address+4)>=2)
                throw new NotSupportedException($"herosCaveSwordChest.s: INTERAC$c6 slot${slot:x2} sequence has no transient debug reconstruction.");
        }
    }

    public void UpdateSeedTreeRefillState(int group, int room)
    {
        if (group == 0) _seedTrees.UpdateRefillState(session.Memory, group, room);
    }
    private AquamentusRoomEntity CreateAquamentus(EnemyCombatSourceDescriptor source,OracleRoomData room,Vector2 position,AquamentusCharacter? parent=null)
    {
        if(source.SubId!=0&&parent is null)throw new NotSupportedException($"{source.Source}: Aquamentus $78:${source.SubId:x2} requires its linked physical spawner.");
        var actor=new AquamentusCharacter(parent){Name=$"Aquamentus_{source.SubId:x2}"};
        actor.Initialize(EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id,source.SubId),position,owner,source.CountsAsEnemy);
        return new(actor,source,owner);
    }

    private IRoomEntity CreateFacadeBeetle(FacadeCharacter parent, OracleRoomData room)
    {
        int roll = owner.Random.Next().Value;
        var position = new Vector2(((roll & 7) << 4) + 0x40, (roll & 0x70) + 0x20);
        var source = new EnemyCombatSourceDescriptor(AssetRoot, EnemyId.Beetle, 1,
            ObjectCollisionDatabase.For(AssetRoot).EnemyMode(EnemyId.Beetle), 0, 0,
            "facade.s:facade_spawnBeetle");
        return _common.CreateBeetle(source, room, position, "FallingBeetle", parent.OnBeetleDeath);
    }

    private BrotherGoriyaRoomEntity CreateBrotherGoriya(EnemyCombatSourceDescriptor source,OracleRoomData room,Vector2 position,
        BrotherGoriyaCharacter? parent=null)
    {
        var actor=new BrotherGoriyaCharacter(parent){Name=$"BrotherGoriya_{source.SubId:x2}",ZIndex=ObjectDrawPriority.BehindLinkZIndex};
        actor.Initialize(EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id,source.SubId),room,position,owner,_brotherGoriyas??=new(AssetRoot));
        return new(actor,source,owner.OnSoundRequested);
    }

    private WallmasterRoomEntity CreateWallmaster(EnemyHandlerDescriptor handler,RoomObjectRecord source,OracleRoomData room,
        Vector2 position,int instance,int killableIndex)
    {
        var dungeon = rooms.DungeonMaps.GetDungeon(rooms.GetDungeonIndex(source.Group,source.Room));
        return WallmasterRoomEntity.Create(EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id,source.SubId),
            source,room,position,instance,handler.CombatSource(source,killableIndex),owner,dungeon.Group,dungeon.WallmasterDestinationRoom);
    }

    private IRoomEntity? TryCreateEnemy(EnemyHandlerDescriptor handler, RoomObjectRecord source, OracleRoomData room,
        Vector2 position, int instance, int killableIndex, EnemyPlacementContext placement = default)
    {
        if (!handler.SupportsOrderedConstruction) return null;
        return handler.Handler switch
        {
            EnemyHandlerKind.Podoboo => new PodobooRoomEntity(new PodobooCharacter(owner,position,handler.CombatSource(source,killableIndex)),handler.CombatSource(source,killableIndex),owner),
            EnemyHandlerKind.Wallmaster => CreateWallmaster(handler,source,room,position,instance,killableIndex),
            EnemyHandlerKind.WallFlameShooter => new WallFlameShooter(owner, position, source.SubId),
            EnemyHandlerKind.KingMoblin => new SeasonsKingMoblinRoomEntity(
                new SeasonsKingMoblin(owner, rooms, TalkNpcs, Cannons, position), handler.CombatSource(source, killableIndex), owner),
            EnemyHandlerKind.Dragonfly => new SeasonsDragonflyRoomEntity(
                new DragonflyCharacter(EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id, source.SubId),
                    room, position, owner.Random) { Name = $"Dragonfly_{source.Order}_{instance}" },
                owner, source.Flags),
            EnemyHandlerKind.Facade => new FacadeRoomEntity(new FacadeCharacter(
                EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id, source.SubId), position, owner, Facade),
                handler.CombatSource(source, killableIndex), owner.OnSoundRequested),
            EnemyHandlerKind.Aquamentus => CreateAquamentus(handler.CombatSource(source,killableIndex),room,position),
            EnemyHandlerKind.RollingSpikeTrap => new RollingSpikeRoomEntity(
                new(source, owner, room, DancingDragon.Rollers[source.SubId]), source, handler.CombatSource(source, killableIndex), owner),
            EnemyHandlerKind.Agunima => AgunimaCharacter.Spawner(session, owner, DancingDragon, () => _torches,
                handler.CombatSource(source, killableIndex)),
            EnemyHandlerKind.ArmosPuzzle => new ArmosSpawnerRoomEntity(room, source.Y, source.X, owner.Random, owner.CanAllocateEnemies, blue: source.SubId == 1),
            EnemyHandlerKind.Magunesu => MagunesuCharacter.Create(owner, room, position, handler.CombatSource(source, killableIndex)),
            EnemyHandlerKind.Syger => SygerCharacter.Spawner(position, owner, room, handler.CombatSource(source, killableIndex)),
            EnemyHandlerKind.Digdogger => DigdoggerCharacter.Spawner(position, owner, room, handler.CombatSource(source, killableIndex)),
            EnemyHandlerKind.Gleeok => GleeokCharacter.Spawner(position,owner,room,handler.CombatSource(source,killableIndex)),
            EnemyHandlerKind.MedusaHead => MedusaHeadCharacter.Spawner(position,owner,room,handler.CombatSource(source,killableIndex)),
            EnemyHandlerKind.Frypolar => new FrypolarRoomEntity(new FrypolarCharacter(owner, room, position, source.SubId), handler.CombatSource(source, killableIndex), owner),
            EnemyHandlerKind.PoeSister => CreatePoeSister(handler.CombatSource(source,killableIndex),room,position),
            EnemyHandlerKind.Manhandla => ManhandlaCharacter.Spawner(position, owner, room, handler.CombatSource(source, killableIndex)),
            EnemyHandlerKind.Gohma => GohmaCharacter.Spawner(position, owner, room, DancingDragon,
                handler.CombatSource(source, killableIndex)),
            EnemyHandlerKind.Mothula => new MothulaRoomEntity(new(EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id),
                position, owner, PoisonMoth), handler.CombatSource(source,killableIndex), owner),
            EnemyHandlerKind.Omuai => new CarryableBossRoomEntity(new OmuaiCharacter(
                EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id), position, owner, room, PoisonMoth),
                handler.CombatSource(source,killableIndex), owner, room, BossBracelet),
            EnemyHandlerKind.Dodongo => new CarryableBossRoomEntity(new DodongoCharacter(
                EnemyDefinitionDatabase.For(AssetRoot).Get(source.Id, source.SubId), position, owner, room, Dodongo),
                handler.CombatSource(source,killableIndex), owner, room, BossBracelet),
            EnemyHandlerKind.BrotherGoriyas => CreateBrotherGoriya(handler.CombatSource(source,killableIndex),room,position),
            _ => _common.TryCreateEnemy(handler,source,room,position,instance,killableIndex,placement)
        };
    }

    public IRoomEntity? CreatePlacedEnemy(RoomObjectRecord source,
        OracleRoomData room, Vector2 position, int instance, int killableIndex, EnemyPlacementContext placement)
    {
        if (source is { Kind: RoomObjectKind.FixedEnemy, Id: 0x5a })
        {
            var records = _seedTrees.GetRoomRecords(source.Group, source.Room);
            foreach (var record in records)
                if (record.SubId == source.SubId)
                    return SeedTreeController.Create(_seedTrees, record, owner, room, position);
            throw new InvalidOperationException($"{source.Source}: missing ENEMY $5a tree definition.");
        }
        var catalog = _enemyCatalog ??= new(AssetRoot);
        if (!_objectRooms.Contains((source.Group, source.Room)) && rooms.GetDungeonIndex(source.Group, source.Room) < 0 &&
            catalog.FindHandler(source.Id, source.SubId) is not { SupportsOrderedConstruction: true })
        {
            // PlaceEnemies retains the native slot, kill index and tile reservation for this declaration.
            GD.Print($"{source.Source}: ENEMY ${source.Id:x2}:${source.SubId:x2} has no Seasons actor.");
            return null;
        }
        var handler = catalog.ResolveHandler(source);
        return TryCreateEnemy(handler,source,room,position,instance,killableIndex,placement) ??
            throw new NotSupportedException($"{source.Source}: {handler.Source}: Seasons enemy ${source.Id:x2}:${source.SubId:x2} has no imported construction binding.");
    }
}
