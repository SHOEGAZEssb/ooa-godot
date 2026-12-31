
namespace Oracles;

public sealed partial class RoomEntityManager
{
    private PalacePossessionEvent? _palacePossession;
    internal PalacePossessionEvent PalacePossession
    {
        get => _palacePossession ?? throw new InvalidOperationException("veranPossessionBoss.s: possession requires its Palace event owner.");
        set => _palacePossession = value;
    }
    private BlackTowerPossessionEvent? _blackTowerPossession;
    internal BlackTowerPossessionEvent BlackTowerPossession
    {
        get => _blackTowerPossession ?? throw new InvalidOperationException("veranPossessionBoss.s: Ambi $4d requires its Black Tower event owner.");
        set => _blackTowerPossession = value;
    }
    internal AgesRoomEntityFactory AgesFactory => _factory as AgesRoomEntityFactory ??
        throw new NotSupportedException($"{AssetRoot}: this operation requires Ages entity content.");

    internal IRoomEntityFactory BindAgesFactory(NpcDatabase npcs, EnemyDatabase enemies,
        TimePortalDatabase timePortals, RoomSession? rooms)
    {
        if (AssetRoot != AgesGameContent.AssetRoot || npcs.AssetRoot != AssetRoot || enemies.AssetRoot != AssetRoot ||
            rooms is not null && rooms.AssetRoot != AssetRoot)
            throw new ArgumentException("The Ages entity binding requires matching Ages source packs.");
        _familyState = new BipinBlossomFamilyStateResolver(npcs);
        return new AgesRoomEntityFactory(this, enemies, timePortals, rooms);
    }

    internal TwinrovaRoomEntity? TryCreateTwinrova(Vector2 position, int var03) =>
        (TwinrovaRoomEntity?)TryAllocateEnemy(_ => AgesFactory.EnemyFactory.CreateTwinrova(position, var03, _roomForActiveEntities));
    internal PossessedNayruRoomEntity? TryCreatePalacePossessionEnemy(Vector2 position,int subid,PossessedNayruCharacter? parent=null) =>
        (PossessedNayruRoomEntity?)TryAllocateEnemy(_ =>
        {
            var actor=new PossessedNayruCharacter();
            actor.Initialize(this,AgesFactory.Resources.PalacePossession,subid,position,parent);
            return new PossessedNayruRoomEntity(actor);
        }, nativeEnabled: 1); // possessedNayru.s and veranPossessionBoss.s allocate unindexed native slots.
    internal void TryCreateVeranProjectile(EnemyCharacter parent,int subid,Vector2 position,int z,int angle)
    {
        if (PartSlotAvailable) AddEntity(new VeranProjectileRoomEntity(this,AgesFactory.Resources.PalacePossession,parent,subid,position.Floor(),(z>>8)<<8,angle));
    }
    internal IRoomEntity? TryCreateVeranSpider(Vector2 position) => TryAllocateEnemy(_ =>
    {
        var data=AgesFactory.Resources.PalacePossession;
        return new VeranSpiderRoomEntity(new VeranSpiderCharacter(this,data,_roomForActiveEntities,position.Floor()),data,this);
    });
    private BipinBlossomFamilyStateResolver _familyState = null!;
    private NpcVisibilityRuleDatabase? _npcVisibilitySourceCache;
    private NpcVisibilityRuleDatabase _npcVisibility => _npcVisibilitySourceCache ??= new(AssetRoot);
    private NpcDialogueRuleDatabase? _npcDialogueSourceCache;
    private NpcDialogueRuleDatabase _npcDialogue => _npcDialogueSourceCache ??= new(AssetRoot);
    private NpcPositionRuleDatabase? _npcPositionsSourceCache;
    private NpcPositionRuleDatabase _npcPositions => _npcPositionsSourceCache ??= new(AssetRoot);
    internal BipinBlossomFamilyStateResolver FamilyStateResolver =>
        _familyState;
    internal KeyholeControllerDatabase KeyholeControllers => AgesFactory.Resources.KeyholeControllers;
    internal FairiesWoodsDatabase FairiesWoodsData => AgesFactory.Resources.FairiesWoods;
    internal JabuExteriorDatabase JabuExterior => AgesFactory.Resources.JabuExterior;

    internal void TrySpawnTemporaryTimePortal(Vector2 position)
    {
        if (InteractionSlotAvailable)
            AddEntity(AgesFactory.CreateTemporaryTimePortal(_roomForActiveEntities, position));
    }

    // roomInitialization.func_02_7a3a runs after the ordinary Ages object
    // pass. An absent portal is retried in the first free physical slot.
    internal void AdvanceTemporaryTimePortalWatchdog()
    {
        int counter = _runtimeState.ReadWramByte(AgesWramAddress.wcddd);
        if (counter == 0) return;
        if (counter != 1)
        {
            _runtimeState.SetWramByte(AgesWramAddress.wcddd, (byte)(counter - 1));
            return;
        }
        int packed = _saveData!.TimePortalPosition;
        TrySpawnTemporaryTimePortal(new Vector2(
            (packed & 15) * 16 + 8, (packed >> 4) * 16 + 8));
    }

    internal bool ShouldShowAgesNpc(NpcCharacter npc) => _saveData is null
        ? npc.Active : _npcVisibility.ShouldShow(npc.BaseRecord, _saveData, _runtimeState);

    internal bool ShouldShowAgesNpc(NpcRecord record) => _saveData is null ||
        _npcVisibility.ShouldShow(record, _saveData, _runtimeState);

    internal void RefreshAgesNpcState(IEnumerable<IRoomEntity> entities)
    {
        if (_saveData is null)
            return;
        foreach (IRoomEntity entity in entities)
        {
            if (entity is IRoomSaveStateEntity stateEntity)
                stateEntity.RefreshSaveState();
            if (entity is IOrdinaryNpcEntity { RefreshStoryState: true } ordinary)
            {
                NpcCharacter npc = ordinary.Npc;
                if (ordinary.RefreshVisibility)
                    npc.SetFlagVisible(ShouldShowAgesNpc(npc));
                if (ordinary.RefreshDialogue && _familyState.TryResolveDialogue(
                    npc.BaseRecord, _saveData, out Dialogue familyDialogue))
                {
                    npc.SetDialogue(
                        familyDialogue.TextId,
                        familyDialogue.Message,
                        npc.BaseRecord.CanFace);
                }
                else if (ordinary.RefreshDialogue && _npcDialogue.TryResolve(
                    npc.BaseRecord, _saveData,
                    out NpcDialogueRuleDatabaseDialogue dialogue))
                {
                    npc.SetDialogue(
                        dialogue.TextId, dialogue.Message, dialogue.CanFace);
                }
                if (ordinary.RefreshPosition && _npcPositions.TryResolve(
                    npc.BaseRecord, _saveData, out Vector2 position))
                {
                    npc.SetStatePosition(position);
                }
                // ordinary state-zero behavior is fully represented by these
                // imported visibility, dialogue and position rules. Publish
                // only after all of them have selected the source pose.
                if (npc.Record.Implementation == NpcImplementationClassification.OrdinaryGeneric &&
                    entity is not INativeInteractionRoomEntity)
                    npc.ShowInitializedPresentation();
                ordinary.CompleteStoryInitialization();
            }
        }
    }

    private void ReplaceEnemy(IRoomEntity original, RoomEnemyReplacement replacement)
    {
        int slot = EnemySlots.IndexOf(original);
        if (slot < 0)
            throw new InvalidOperationException($"{replacement.Source.Source}: enemy replacement has no original slot.");
        int index = _activeEntities.IndexOf(original);
        var next = AgesFactory.EnemyFactory.CreateEnemyReplacement(replacement, _roomForActiveEntities);
        byte? enabled = EnemySlots.ReadPublishedEnabled(original);
        _activeEntities.RemoveAt(index);
        FreeEntity(original);
        EnemySlots.Bind(next, slot);
        // Each original replacement routine preserves its own source mask.
        if (enabled is byte previous && (previous & replacement.NativeEnabledMask) != 0)
            EnemySlots.PublishNativeEnabled(slot, (byte)(previous & replacement.NativeEnabledMask));
        AddEntity(next);
        _activeEntities.Remove(next);
        _activeEntities.Insert(index, next);
        // the live enemy walk has consumed this physical slot's dispatch.
        // Its replacement starts state0 next update, without a death outcome.
    }

    internal bool TryCreateMermaidChangingFloorWorker(int subid)
    {
        if (!InteractionSlotAvailable) return false;
        AddEntity(AgesFactory.CreateMermaidChangingFloorWorker(subid));
        return true;
    }

    internal bool TryCreateFloorColorWorker(Vector2 position,byte tile)
    {
        if (!InteractionSlotAvailable) return false;
        AddEntity(AgesFactory.CreateFloorColorWorker(position,tile));
        return true;
    }

    internal bool TryCreateFloorToggleTile(byte position,byte takeoff)
    {
        if (!InteractionSlotAvailable) return false;
        AddEntity(AgesFactory.CreateFloorToggleTile(position,takeoff));
        return true;
    }
    internal void TryCreatePortalDecoration(DungeonObjectRecord producer)
    {
        if (InteractionSlotAvailable) AddEntity(AgesFactory.CreatePortalDecoration(producer));
    }
    internal bool TryCreateSavedMonkey(DungeonObjectRecord record)
    {
        if (!InteractionSlotAvailable) return false;
        AddEntity(AgesFactory.CreateSavedMonkey(record)); return true;
    }
    internal bool TryCreateFallingFire(Vector2 position)
    {
        if (!PartSlotAvailable) return false;
        AddEntity(new FallingFireRoomEntity(this, AgesFactory.Resources.PlacedParts, 2, position));
        return true;
    }

    internal bool TryMergeSmogClouds(int phase) => SmogCloudMerge.TryMerge(
        EnemySlots.OccupiedSlots().Select(slot => slot.Entity.PresentationNode).OfType<SmogCharacter>(),
        phase, spawn => SmogEncounterServices.SpawnControllerEnemy(this,spawn,
            () => AgesFactory.Create(spawn,_roomForActiveEntities),merged:true));
    internal int TryCreateInteractionExplosion(Vector2 position,int zHigh=0,int var03=1)
    {
        if (!InteractionSlotAvailable) return -1;
        var entity = AddEntity(AgesFactory.Create(new InteractionExplosionSpawn(position, zHigh,
            AgesFactory.Resources.Patch.ExplosionVisual, Var03: var03), _roomForActiveEntities));
        return InteractionSlots.RequireIndex(entity);
    }
    internal bool TryCreateFallingRock(int subid,int var03,Vector2 position,int counter=0,int angle=0)
    {
        if(!InteractionSlotAvailable)return false;
        AddEntity(new FallingRockRoomEntity(this,AgesFactory.Resources.FallingRocks,subid,var03,position.Floor(),counter,angle));return true;
    }

    internal void RecreateLightableTorches(LightableTorchState state)
    {
        // native $90:$07 clears all PART$06 slots before its checked C7
        // interaction allocation. It does not clear wNumTorchesLit.
        foreach (var entity in _activeEntities.OfType<LightableTorchRoomEntity>().ToArray())
        { _activeEntities.Remove(entity); FreeEntity(entity); }
        TryCreateLightableTorchScanner(state);
    }
    public void LoadCutsceneRoom(int group, OracleRoomData room, bool includeTimePortals)
    {
        Clear();
        _roomForActiveEntities = room;
        if (!includeTimePortals)
            return;
        foreach (IRoomEntity portal in AgesFactory.CreateTimePortals(group, room))
            AddEntity(portal);
    }
}
