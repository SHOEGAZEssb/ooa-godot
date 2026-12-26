namespace Oracles;

internal sealed partial class AgesRoomEntityFactory
{
    private SarcophagusRoomEntity CreateSarcophagus(DungeonObjectRecord record, OracleRoomData room) =>
        new(record, Resources.DungeonVisuals.Visual("sarcophagus"),
            Resources.DungeonVisuals.Visual("grotto-crystal-break"), room, _saveData!, _runtimeState,
            (position, tile) =>
            {
                if (rooms!.TrySetTile((byte)room.GetPackedPosition(position), tile)) owner.OnRoomTileChanged();
            }, owner.OnNativeSoundRequested);

    private SarcophagusRoomEntity? TryCreateCrystalBreak(OracleRoomData room, Vector2 position)
    {
        if (!owner.InteractionSlotAvailable) return null;
        var actor = CreateSarcophagus(new(room.Group, room.Id, -1, DungeonObjectKind.Sarcophagus,
            AgesInteractionId.Sarcophagus, 0x80, (int)position.Y, (int)position.X, DungeonObjectCondition.Always,
            "grottoCrystal.s:partCode24 objectCreateInteraction"), room);
        owner.AddEntity(actor);
        return actor;
    }

    private void BindDungeonPlacements(AgesRoomPlacements placements, int group, OracleRoomData room,
        EnemyPlacementContext placementContext, IReadOnlyList<DungeonObjectRecord> laterDungeonRecords)
    {
        // wActiveTriggers works independently of the enemy roster. An incomplete wNumEnemies disables push
        // triggers and enemy shutter solving, but the crossed entry stays open for retreat.
        IReadOnlyList<DungeonMechanicDatabaseRecord> dungeonRecords =
            Resources.DungeonMechanics.GetRoomRecords(group, room.Id);
        LightableTorchState? lightableTorchState = null;
        foreach (DungeonMechanicDatabaseRecord record in dungeonRecords)
        {
            if (record is { Id: AgesInteractionId.TriggerTranslator, SubId: 0x02 } or
                { Id: InteractionId.CreateObjectAtEachTileIndex, SubId: 0x08 })
            {
                lightableTorchState = new LightableTorchState();
                break;
            }
        }
        IReadOnlyList<PlacementRecord>
            sharedDungeonRecords = Resources.DungeonEntrances.GetRoomRecords(group, room.Id);
        IReadOnlyList<DungeonObjectRecord> spiritsGraveRecords =
            Resources.SpiritsGrave.GetRoomRecords(group, room.Id);
        IReadOnlyList<DungeonObjectRecord> wingDungeonRecords =
            Resources.WingDungeon.GetRoomRecords(group, room.Id);
        IReadOnlyList<DungeonObjectRecord> moonlitGrottoRecords =
            Resources.MoonlitGrotto.GetRoomRecords(group, room.Id);
        if (laterDungeonRecords.Any(record => record.Kind == DungeonObjectKind.MermaidTorchOrder) ||
            spiritsGraveRecords.Any(record => record.Kind == DungeonObjectKind.TorchStairs))
            lightableTorchState ??= new LightableTorchState();
        ColoredCubePuzzleState? spiritsGravePuzzle =
            group == 4 && room.Id == 0x20 ? CreateColoredCubePuzzleState() : null;
        ColoredCubePuzzleState? wingDungeonPuzzle =
            wingDungeonRecords.Count > 0 &&
            HasColoredCubeState(wingDungeonRecords)
                ? CreateColoredCubePuzzleState()
                : null;
        ColoredCubePuzzleState? skullDungeonPuzzle = HasColoredCubeState(laterDungeonRecords)
            ? CreateColoredCubePuzzleState() : null;
        bool enemyMechanicsSupported = DungeonEnemyMechanicsAreSupported(
            dungeonRecords, group, room);
        foreach (var record in dungeonRecords)
            placements.Bind(record.Order, record.Id, record.SubId, () => CreateDungeonMechanic(record, room, group,
                enemyMechanicsSupported, placementContext, lightableTorchState) is { } actor ? [actor] : []);
        foreach (var record in sharedDungeonRecords)
            placements.Bind(record.Order, record.Id, record.SubId, () => [CreateSharedDungeonInteraction(record, room, placementContext)]);
        Bind(spiritsGraveRecords, record => CreateSpiritsGraveInteraction(record, room, spiritsGravePuzzle, placementContext, lightableTorchState));
        Bind(wingDungeonRecords, record => CreateWingDungeonInteraction(record, room, wingDungeonPuzzle, placementContext));
        Bind(moonlitGrottoRecords, record => CreateMoonlitGrottoInteraction(record, room, placementContext));
        foreach (var record in laterDungeonRecords)
        {
            if (record.Kind == DungeonObjectKind.Twinrova)
                placements.Bind(record.Order, record.Id, record.SubId);
            else
                placements.Bind(record.Order, record.Id, record.SubId, (position, index) => CreateLater(record, position, index));
        }

        void Bind(IReadOnlyList<DungeonObjectRecord> rows, Func<DungeonObjectRecord, IRoomEntity?> create)
        {
            foreach (var record in rows)
                placements.Bind(record.Order, record.Id, record.SubId,
                    () => DungeonObjectConditionMet(record) && create(record) is { } actor ? [actor] : []);
        }

        IEnumerable<IRoomEntity> CreateLater(DungeonObjectRecord record, Vector2 position, int killableIndex)
        {
            if (!DungeonObjectConditionMet(record)) yield break;
            if (record.Kind == DungeonObjectKind.Lever)
            {
                LeverProfile profile = Resources.Levers.Profile(record.SubId);
                var lever = new LeverRoomEntity(profile.ToNpcRecord(record),
                    new LeverState(_runtimeState, (record.SubId & 0x40) == 0
                        ? AgesWramAddress.wLever1PullDistance : AgesWramAddress.wLever2PullDistance),
                    profile.Behavior, owner.OnSoundRequested,
                    parent => owner.TryCreateLeverConnection(parent, () => new LeverConnectionRoomEntity(
                        profile.ToNpcRecord(record,connection:true), profile.Connections, parent, profile.Behavior.ConnectionStep)));
                yield return lever;
                yield break;
            }
            yield return record.Kind switch
            {
                DungeonObjectKind.SharedDungeonScript => CreateSharedDungeonScript(record, lightableTorchState),
                DungeonObjectKind.SwitchTrigger => new SwitchTriggerTranslatorRoomEntity(record, _runtimeState, owner.SetTrigger, owner.IsOutgoingEntity),
                DungeonObjectKind.RestoreCrystals => new DungeonCrystalRestoreRoomEntity(record, Resources.SharedInteractions, _saveData!, _runtimeState),
                DungeonObjectKind.LinkStatue => CreateSharedDecoration(record, room),
                DungeonObjectKind.EntryText => new RoomEntryTextRoomEntity(record, _runtimeState, player => {
                    var text = Resources.SharedInteractions.EntryText(owner.ActiveRoom.Id);
                    owner.OnRoomEntityDialogueRequested(owner.ActiveRoom.Id == 0xd0 ? 0x0209 : 0x120a,
                        text.Position < 0 ? text.Message : $"\\pos({text.Position}){text.Message}", player.Position);
                }),
                DungeonObjectKind.SymmetryBarrier => new SymmetryCompanionBarrierRoomEntity(record, _saveData!, _runtimeState,
                    () => owner.EntityAdapters<IRoomEntity>().Where(e => e is not IRoomEntityLifetime { Finished: true }).OfType<ICompanionBarrierTarget>().FirstOrDefault(),
                    (companion, position) => {
                        var text = Resources.SharedInteractions.SymmetryText(companion);
                        owner.OnRoomEntityDialogueRequested(text.Id,
                            text.Position < 0 ? text.Message : $"\\pos({text.Position}){text.Message}", position);
                    }),
                DungeonObjectKind.CavePortal => CreateHerosCavePortal(record),
                DungeonObjectKind.CavePuzzle => new HerosCavePuzzleRoomEntity(record, Resources.HerosCave,
                    owner, _saveData!, _runtimeState, skullDungeonPuzzle, (position, tile) => {
                        if (rooms!.TrySetTile(position, tile)) owner.OnRoomTileChanged();
                    }, record.SubId == 0x18 ? CreateFallingSmallKeyRequest(record)
                        : new GroundTreasureGrantRequest(record.Group, record.Room, record.Order, record.Y, record.X,
                            "TREASURE_OBJECT_RUPEES_16", record.Source) { SpawnMode = TreasureSpawnMode.Instant }),
                DungeonObjectKind.Zelda => RoomOfRitesZeldaFactory?.Invoke(NpcDatabase.For(AssetRoot).AllRecords.Single(n =>
                    n.Group == record.Group && n.Room == record.Room && n.Id == record.Id && n.SubId == record.SubId &&
                    n.X == record.X && n.Y == record.Y)) ??
                    throw new InvalidOperationException($"{record.Source}: Zelda $ad:$00 requires its native script owner."),
                DungeonObjectKind.TwinrovaFlame => new TwinrovaFlameRoomEntity(_saveData!, group, room.Id, record.SubId,
                    Resources.RoomOfRitesRitual.Flame(record.SubId)),
                DungeonObjectKind.ZeldaApproach => ZeldaApproachFactory?.Invoke(record, Resources.RoomOfRitesRitual) ??
                    throw new InvalidOperationException($"{record.Source}: Zelda approach $da:$00 requires its native cutscene owner."),
                DungeonObjectKind.FinalDungeonEnergy => FinalDungeonEnergyFactory?.Invoke(Resources.FinalDungeonEntry) ??
                    throw new InvalidOperationException($"{record.Source}: finalDungeonEnergy $b5:$00 requires its native lifecycle owner."),
                DungeonObjectKind.Decoration => new DecorationRoomEntity(record, Resources.FinalDungeonEntry.Decoration),
                DungeonObjectKind.EyePuzzleExit => new EyePuzzleExitRoomEntity(_runtimeState, placementContext.ScrollDirection, owner.OnSoundRequested),
                DungeonObjectKind.TileScript => CreateDungeonTileScript(record, lightableTorchState),
                DungeonObjectKind.EnemyAttachedKey => CreateEnemyAttachedKey(record),
                DungeonObjectKind.Sarcophagus => CreateSarcophagus(record, room),
                DungeonObjectKind.StonePanel => new StonePanelRoomEntity(record,
                    Resources.DungeonVisuals.Visual(record.SubId == 0 ? "stone-panel-left" : "stone-panel-right"),
                    Resources.AncientTomb.PanelPalette,room,_saveData!,_runtimeState,() => owner.ActiveTriggers,
                    owner.SetTrigger,owner.OnNativeSoundRequested,owner.NativeActiveMusicSource),
                DungeonObjectKind.PanelStairs => new PanelStairsRoomEntity(record,_saveData!,
                    () => owner.ActiveTriggers,owner.SetTrigger,() => lightableTorchState?.LitCount ?? 0,
                    owner.BeginScreenShake,owner.OnNativeSoundRequested,owner.TryCreatePuzzlePuff,(position,tile) => {
                        if (rooms!.TrySetTile(position,tile)) owner.OnRoomTileChanged();
                    }),
                DungeonObjectKind.SlateSlot => new SlateSlotRoomEntity(record,Resources.AncientTomb,
                    _saveData!,_inventory!,_runtimeState,(position,tile) => {
                        if (rooms!.TrySetTile(position,tile)) owner.OnRoomTileChanged();
                    },owner.OnNativeSoundRequested,() => owner.OnRoomEntityDialogueRequested(
                        0x5111,Resources.AncientTomb.Text(0x5111),record.Position)),
                DungeonObjectKind.JabuWater => new JabuWaterControllerRoomEntity(
                    _saveData ?? throw new InvalidOperationException($"{record.Source}: Jabu water requires save state."),
                    _runtimeState,() => (byte)owner.ActiveTriggers,owner.OnNativeSoundRequested,owner.BeginScreenShake,
                    id => owner.OnRoomEntityDialogueRequested(id,Resources.JabuDungeon.Text(id),record.Position),
                    owner.NativeActiveMusicSource),
                DungeonObjectKind.JabuLadder => new JabuLadderRoomEntity(record,
                    () => owner.ActiveRoomHasFlag(_saveData!,0x80),() => {
                        _saveData!.SetRoomFlag(owner.ActiveRoom.Group,owner.ActiveRoom.Id,0x80);
                        _saveData.SetRoomFlag(5,0x4d,0x80);
                    },() => owner.RoomEnemyCount,(position,tile) => {
                        if (rooms!.TrySetTile(position,tile)) owner.OnRoomTileChanged();
                    },owner.TryCreatePuzzlePuff,owner.OnNativeSoundRequested,owner.EnableLinkCollisionsAndMenu),
                DungeonObjectKind.JabuHookKey => new DungeonPatternKeyRoomEntity(record,
                    () => owner.ActiveRoom,0xdb,Resources.JabuDungeon.HookKeyPattern,
                    CreateFallingSmallKeyRequest(record),DungeonChestItemFlagSet,owner.TryCreateGroundTreasure,owner.IsOutgoingEntity),
                DungeonObjectKind.ArmosWarrior => CreateArmosWarrior(record, room, placementContext),
                DungeonObjectKind.Smasher => CreateSmasher(record, room, placementContext),
                DungeonObjectKind.BlueStalfos => CreateBlueStalfos(record, room, killableIndex),
                DungeonObjectKind.Ramrock => CreateRamrock(record, room, killableIndex),
                DungeonObjectKind.Vire => CreateVire(record, room, position),
                DungeonObjectKind.Octogon => CreateOctogon(record, position),
                DungeonObjectKind.AnglerFish => CreateAnglerFish(record,room,placementContext),
                DungeonObjectKind.Plasmarine => CreatePlasmarine(record,placementContext),
                DungeonObjectKind.OctogonInitializer => new OctogonEncounterInitializerRoomEntity(
                    Resources.MermaidDungeon.OctogonInitialization,_runtimeState),
                DungeonObjectKind.SignalScript => CreateDungeonSignalScript(record),
                DungeonObjectKind.RoomFlagMirror => CreateRoomFlagMirror(record),
                DungeonObjectKind.Spinner => _common.CreateSpinner(record),
                DungeonObjectKind.BossKeyMirror => new DungeonBossKeyMirrorRoomEntity(
                    () => owner.ActiveRoomHasFlag(_saveData ?? throw new InvalidOperationException($"{record.Source}: boss-key mirror requires save state."),0x20),
                    () => (_inventory ?? throw new InvalidOperationException($"{record.Source}: boss-key mirror requires inventory."))
                        .GrantDungeonBossKey(Resources.BossKeyMirrors.Dungeon(record))) { Visible=false,Name="DungeonBossKeyMirror" },
                DungeonObjectKind.SmogSentinel => CreateSmogSentinel(record, room, placementContext),
                DungeonObjectKind.SmogController => CreateSmogEncounter(new(record.X,record.Y),room),
                DungeonObjectKind.PushBlockSynchronizer => new PushBlockSynchronizerRoomEntity(
                    room,Resources.PushSynchronizers,() => owner.RequiredReservedPushBlock,owner.TryCreateSynchronizedBlock),
                DungeonObjectKind.WallSquish => new WallSquishRoomEntity(room,
                    () => rooms!.BlockPushAngle, () => _runtimeState.ReadWramByte(AgesWramAddress.wLinkRaisedFloorOffset), record.Source),
                DungeonObjectKind.ButtonBridge => new ButtonBridgeRoomEntity(Resources.CrownDungeon.ButtonBridge,room,
                    () => owner.ActiveTriggers,(position,tile) =>
                    {
                        if (rooms is null || !ReferenceEquals(rooms.CurrentRoom,room))
                            throw new InvalidOperationException($"INTERAC $90:$19 lost its room at {record.Source}.");
                        room.SetUnderlyingStorageMetatile(position,tile);
                        if (rooms.TrySetTile(position,tile)) owner.OnRoomTileChanged();
                    },owner.OnSoundRequested,owner.TryCreateRockDebris),
                DungeonObjectKind.PuzzleTrapReset => new PuzzleTrapResetRoomEntity(
                    Resources.TrapResets.GetRoomRecords(group,room.Id).Single(reset => reset.Order == record.Order),
                    room,_runtimeState,owner.OnSoundRequested,owner.OnRoomWarpRequested),
                DungeonObjectKind.PatternHint => new DungeonPatternHintRoomEntity(Resources.CrownDungeon.PatternHint,
                    () => owner.ActiveTriggers,(position,tile) =>
                    {
                        if (rooms is null || !ReferenceEquals(rooms.CurrentRoom,room))
                            throw new InvalidOperationException($"INTERAC $21:$16 lost its active room at {record.Source}.");
                        if (rooms.TrySetTile(position,tile)) owner.OnRoomTileChanged();
                    },owner.TryCreatePuzzlePuff),
                DungeonObjectKind.TilePatternChest => new DungeonPuzzleChestRoomEntity(record,room,
                    () => Resources.ChestPatterns.Matches(record.Id,record.SubId,room),DungeonChestItemFlagSet,Resources.DungeonMechanics.ChestTile,
                    owner.OnSoundRequested,owner.OnRoomTileChanged,_animationTick,owner.TryCreatePuzzlePuff,owner.IsOutgoingEntity,() => WriteDungeonChest(record)),
                DungeonObjectKind.TriggerChestScript => new DungeonTriggerChestScriptRoomEntity(
                    record.Position,_runtimeState,record.SubId == 1 ? 0x0f : Resources.CrownDungeon.TriggerChestValue,
                    record.SubId == 1 ? Resources.HerosCave.Constant("chest-wait") : Resources.CrownDungeon.TriggerChestWait,
                    () => owner.ActiveTriggers,() => _saveData?.HasRoomFlag(record.Group,record.Room,OracleSaveData.RoomFlagItem) == true,
                    owner.IsScriptTextActive,owner.OnSoundRequested,() => WriteDungeonChest(record), subId: record.SubId),
                DungeonObjectKind.SeedShooterEyeStatue => new SeedShooterEyeStatueRoomEntity(
                    Resources.EyeStatues.GetRoomRecords(group,room.Id).Single(eye => eye.Order == record.Order),
                    Resources.EyeStatues,Resources.DungeonVisuals.Visual("seed-shooter-eye-statue"),owner.SetTrigger),
                DungeonObjectKind.Eyesoar => CreateEyesoar(record, room, placementContext),
                DungeonObjectKind.Essence => CreateLaterDungeonEssence(record, room),
                DungeonObjectKind.BossReward or DungeonObjectKind.MinibossReward => CreateDungeonReward(record, room),
                DungeonObjectKind.SwitchTileToggler => CreateSwitchTileToggler(record,room),
                DungeonObjectKind.MovingPlatform => _common.CreateMovingPlatform(record.Position, record.SubId,
                    rooms?.GetDungeonIndex(record.Group, record.Room) ?? -1),
                DungeonObjectKind.MovingOrb => new MovingOrbRoomEntity(record, Resources.DungeonVisuals.Visual("grotto-orb"), _runtimeState, owner.OnSoundRequested, Resources.DungeonMechanics.SwitchSound),
                DungeonObjectKind.OrbChest => new DungeonOrbChestRoomEntity(record,_runtimeState,owner.OnSoundRequested,
                    owner.IsScriptTextActive,() => _saveData?.HasRoomFlag(record.Group,record.Room,OracleSaveData.RoomFlagItem) == true,
                    () => WriteDungeonChest(record)),
                DungeonObjectKind.ToggleFloor => CreateToggleFloor(room),
                DungeonObjectKind.FloorColorChanger => CreateFloorColorChanger(record),
                DungeonObjectKind.LeverLavaFiller => new LeverLavaFillerRoomEntity(
                    room, Resources.LeverLava.Script(record.SubId), new LeverState(_runtimeState, AgesWramAddress.wLever1PullDistance),
                    _random, owner.OnSoundRequested, (position, tile) =>
                    {
                        if (rooms is null || !ReferenceEquals(rooms.CurrentRoom, room))
                            throw new InvalidOperationException($"INTERAC $d8 lost its active room at {record.Source}.");
                        if (rooms.TrySetTile(position, tile)) owner.OnRoomTileChanged();
                    }),
                DungeonObjectKind.FloorPatternTrigger => new DungeonPatternTriggerRoomEntity(
                    room, Resources.DungeonInteractions.Constant("red-toggle-floor"), Resources.SkullDungeon.Pattern(record.SubId), owner.SetTrigger, owner.IsOutgoingEntity),
                DungeonObjectKind.FloorPatternKey => new DungeonPatternKeyRoomEntity(
                    record, () => owner.ActiveRoom, Resources.DungeonInteractions.Constant("red-toggle-floor"), Resources.SkullDungeon.Pattern(record.SubId),
                    CreateFallingSmallKeyRequest(record), DungeonChestItemFlagSet, owner.TryCreateGroundTreasure, owner.IsOutgoingEntity),
                DungeonObjectKind.ColoredCube or DungeonObjectKind.CubeFlame or DungeonObjectKind.CubeLightSensor =>
                    CreateColoredCubeInteraction(record, room, skullDungeonPuzzle),
                DungeonObjectKind.CubeFloorSensor => new ColoredCubeFloorSensorRoomEntity(record,
                    () => owner.ActiveRoom,RequireColoredCubePuzzle(skullDungeonPuzzle,record),Resources.DungeonInteractions,
                    owner.IsOutgoingEntity,(position,tile) => {
                        if (rooms is null) throw new InvalidOperationException($"{record.Source}: cube floor sensor has no active room session.");
                        if (rooms.TrySetTile(position,tile)) owner.OnRoomTileChanged();
                    },owner.OnSoundRequested),
                DungeonObjectKind.MermaidChangingFloor => new MermaidChangingFloorRoomEntity(
                    Resources.MermaidChangingFloor,_runtimeState,owner.TryCreateMermaidChangingFloorWorker),
                DungeonObjectKind.MermaidTorchOrder => CreateMermaidTorchOrder(record,room,
                    lightableTorchState ?? throw new InvalidOperationException($"{record.Source}: missing shared torch state.")),
                DungeonObjectKind.MermaidBossKey => new MermaidBossKeyRoomEntity(record,_runtimeState,_random,
                    DungeonChestItemFlagSet,() => owner.RoomEnemyCount,owner.SetTrigger,
                    () => owner.ParseNativeObjectStream("objectData78db"),
                    owner.OnSoundRequested,() => {
                        owner.OnSoundRequested(SoundId.SndSolvePuzzle);
                        WriteDungeonChest(record);
                        owner.TryCreatePuzzlePuff(record.Position);
                    }),
                DungeonObjectKind.FloorSwitchBit or DungeonObjectKind.CubeSwitchSensor => new DungeonStateController(
                    record, () => owner.ActiveRoom, Resources.DungeonInteractions, skullDungeonPuzzle ?? CreateColoredCubePuzzleState(), _runtimeState, owner.SetTrigger),
                DungeonObjectKind.MinecartGate => new MinecartGateRoomEntity(
                    record, () => owner.ActiveRoom, _runtimeState, Resources.DungeonVisuals.Visual("minecart-gate"), owner.OnSoundRequested, owner.OnRoomTileChanged, _animationTick),
                DungeonObjectKind.TileFiller => new TileFillerRoomEntity(
                    record, room, Resources.DungeonInteractions, owner.OnSoundRequested, (position,tile) =>
                    {
                        if (rooms is null || !ReferenceEquals(rooms.CurrentRoom,room))
                            throw new InvalidOperationException($"INTERAC $25 lost its active room at {record.Source}.");
                        bool written = rooms.TrySetTile(position,tile);
                        if (written) owner.OnRoomTileChanged();
                        return written;
                    },owner.TryCreatePuzzlePuff),
                // findTileInRoom scans $bf..$00, including column padding.
                // loadRoomLayout clears the extra $b0..$bf guard row to
                // zero; it cannot match BLUE_FLOOR and is implicit here.
                DungeonObjectKind.FloorFillChest => new DungeonPuzzleChestRoomEntity(
                    record, room, () => !room.Layout.AsSpan().Contains((byte)Resources.DungeonInteractions.Constant("blue-floor")), DungeonChestItemFlagSet,
                    Resources.DungeonInteractions.Constant("chest"), owner.OnSoundRequested, owner.OnRoomTileChanged, _animationTick,owner.TryCreatePuzzlePuff,owner.IsOutgoingEntity,() => WriteDungeonChest(record)),
                DungeonObjectKind.BlueFlameChest => new DungeonPuzzleChestRoomEntity(
                    record, room, () => (RequireColoredCubePuzzle(skullDungeonPuzzle, record).CubeColor & 0x83) == 0x82, DungeonChestItemFlagSet,
                    Resources.DungeonInteractions.Constant("chest"), owner.OnSoundRequested, owner.OnRoomTileChanged, _animationTick,owner.TryCreatePuzzlePuff,owner.IsOutgoingEntity,() => WriteDungeonChest(record)),
                _ => throw new InvalidOperationException($"Unsupported Skull native object at {record.Source}.")
            };
        }
    }
}
