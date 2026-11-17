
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
    internal void BindNativeCompanions(AgesCompanionScriptController controller) => _agesFactory.NativeCompanions = controller;
    private AgesRoomEntityFactory _agesFactory => _factory as AgesRoomEntityFactory ??
        throw new NotSupportedException($"{AssetRoot}: this operation requires Ages entity content.");

    internal IRoomEntityFactory BindAgesFactory(NpcDatabase npcs, EnemyDatabase enemies,
        TimePortalDatabase timePortals, RoomSession? rooms)
    {
        _familyState = new BipinBlossomFamilyStateResolver(npcs);
        return new AgesRoomEntityFactory(this, enemies, timePortals, rooms);
    }

    internal TwinrovaRoomEntity? TryCreateTwinrova(Vector2 position, int var03) =>
        (TwinrovaRoomEntity?)TryAllocateEnemy(_ => _agesFactory.EnemyFactory.CreateTwinrova(position, var03, _roomForActiveEntities));
    internal PossessedNayruRoomEntity? TryCreatePalacePossessionEnemy(Vector2 position,int subid,PossessedNayruCharacter? parent=null) =>
        (PossessedNayruRoomEntity?)TryAllocateEnemy(_ =>
        {
            var actor=new PossessedNayruCharacter();
            actor.Initialize(this,_agesFactory.Resources.PalacePossession,subid,position,parent);
            return new PossessedNayruRoomEntity(actor);
        });
    internal void TryCreateVeranProjectile(EnemyCharacter parent,int subid,Vector2 position,int z,int angle)
    {
        if (PartSlotAvailable) AddEntity(new VeranProjectileRoomEntity(this,_agesFactory.Resources.PalacePossession,parent,subid,position.Floor(),(z>>8)<<8,angle));
    }
    internal IRoomEntity? TryCreateVeranSpider(Vector2 position) => TryAllocateEnemy(_ =>
    {
        var data=_agesFactory.Resources.PalacePossession;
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
    internal KeyholeControllerDatabase KeyholeControllers => _agesFactory.Resources.KeyholeControllers;
    internal FairiesWoodsDatabase FairiesWoodsData => _agesFactory.Resources.FairiesWoods;
    internal void BindFairiesWoods(FairiesWoodsEvent owner) => _agesFactory.FairiesWoods = owner;
    internal void BindCompanionForest(CompanionForestEvent owner) => _agesFactory.CompanionForest = owner;
    internal void BindMooshRescue(MooshRescueEvent owner) => _agesFactory.MooshRescue = owner;
    internal void BindRickyGloves(RickyGlovesEvent owner) => _agesFactory.RickyGloves = owner;
    internal void BindMooshGoodbye(MooshGoodbyeEvent owner) => _agesFactory.MooshGoodbye = owner;
    internal Func<VireEntranceDatabase, IRoomEntity>? VireEntranceFactory { get; set; }
    internal JabuExteriorDatabase JabuExterior => _agesFactory.Resources.JabuExterior;

    internal TimePortal SpawnTemporaryTimePortal(Vector2 position)
    {
        IRoomEntity entity = AddEntity(
            _agesFactory.CreateTemporaryTimePortal(_roomForActiveEntities, position));
        return (TimePortal)entity.Node;
    }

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
                    npc.SetFlagVisible(_npcVisibility.ShouldShow(
                        npc.BaseRecord, _saveData, _runtimeState));
                if (_familyState.TryResolveDialogue(
                    npc.BaseRecord, _saveData, out Dialogue familyDialogue))
                {
                    npc.SetDialogue(
                        familyDialogue.TextId,
                        familyDialogue.Message,
                        npc.BaseRecord.CanFace);
                }
                else if (_npcDialogue.TryResolve(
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
                // Ordinary state-zero behavior is fully represented by these
                // imported visibility, dialogue and position rules. Publish
                // only after all of them have selected the source pose.
                if (npc.Record.Implementation == NpcImplementationClassification.OrdinaryGeneric)
                    npc.ShowInitializedPresentation();
                ordinary.CompleteStoryInitialization();
            }
        }
    }

    internal void BindAgesEntity(IRoomEntity entity)
    {
        if (entity is TokayNpcRoomEntity tokaySlot)
        {
            tokaySlot.CreateShieldAccessory = parent =>
            {
                var record = parent.Record;
                // tokay.s @initSubid1d returns on flag $40 or failed
                // getFreeInteractionSlot before constructing accessory $63.
                if (_saveData is null || _inventory is null ||
                    _saveData.HasRoomFlag(record.Group, record.Room, OracleSaveData.RoomFlag40) ||
                    !InteractionSlotAvailable) return;
                var accessory = new TokayAttachedVisualRoomEntity(parent,
                    _agesFactory.Resources.TokayNative.Visual(_inventory.ShieldLevel < 2 ? "shield1" : "shield2", record.Group, record.Room),
                    new Vector2(0, -12));
                parent.Accessory = accessory;
                parent.SetScriptAnimation(_agesFactory.Resources.TokayInteractions.Animation(6));
                AddEntity(accessory);
            };
            tokaySlot.CreateHeldAccessory = parent =>
            {
                if (!InteractionSlotAvailable) return false;
                AddEntity(new TokayHeldAccessoryRoomEntity(parent) { Visible=false });
                return true;
            };
        }
    }

    private void ReplaceEnemy(IRoomEntity original, RoomEnemyReplacement replacement)
    {
        int slot = EnemySlots.IndexOf(original);
        if (slot < 0)
            throw new InvalidOperationException($"{replacement.Source.Source}: enemy replacement has no original slot.");
        int index = _activeEntities.IndexOf(original);
        var next = _agesFactory.EnemyFactory.CreateEnemyReplacement(replacement, _roomForActiveEntities);
        _activeEntities.RemoveAt(index);
        FreeEntity(original);
        EnemySlots.Bind(next, slot);
        AddEntity(next);
        _activeEntities.Remove(next);
        _activeEntities.Insert(index, next);
        // The live enemy walk has consumed this physical slot's dispatch.
        // Its replacement starts state0 next update, without a death outcome.
    }

    internal bool TryCreateMermaidChangingFloorWorker(int subid)
    {
        if (!InteractionSlotAvailable) return false;
        AddEntity(_agesFactory.CreateMermaidChangingFloorWorker(subid));
        return true;
    }

    internal bool TryCreateFloorColorWorker(Vector2 position,byte tile)
    {
        if (!InteractionSlotAvailable) return false;
        AddEntity(_agesFactory.CreateFloorColorWorker(position,tile));
        return true;
    }

    internal bool TryCreateFloorToggleTile(byte position,byte takeoff)
    {
        if (!InteractionSlotAvailable) return false;
        AddEntity(_agesFactory.CreateFloorToggleTile(position,takeoff));
        return true;
    }
    internal void TryCreatePortalDecoration(DungeonObjectRecord producer)
    {
        if (InteractionSlotAvailable) AddEntity(_agesFactory.CreatePortalDecoration(producer));
    }
    internal bool TryCreateSavedMonkey(DungeonObjectRecord record)
    {
        if (!InteractionSlotAvailable) return false;
        AddEntity(_agesFactory.CreateSavedMonkey(record)); return true;
    }
    internal bool TryCreateFallingFire(Vector2 position)
    {
        if (!PartSlotAvailable) return false;
        AddEntity(new FallingFireRoomEntity(this, _agesFactory.Resources.PlacedParts, 2, position));
        return true;
    }

    internal bool TryMergeSmogClouds(int phase) => SmogCloudMerge.TryMerge(
        EnemySlots.OccupiedSlots().Select(slot => slot.Entity.PresentationNode).OfType<SmogCharacter>(),
        phase, spawn => SmogEncounterServices.SpawnControllerEnemy(this,spawn,
            () => _agesFactory.Create(spawn,_roomForActiveEntities),merged:true));
    internal int TryCreateInteractionExplosion(Vector2 position,int zHigh=0,int var03=1)
    {
        if (!InteractionSlotAvailable) return -1;
        var entity = AddEntity(_agesFactory.Create(new InteractionExplosionSpawn(position, zHigh,
            _agesFactory.Resources.Patch.ExplosionVisual, Var03: var03), _roomForActiveEntities));
        return InteractionSlots.RequireIndex(entity);
    }
    internal bool TryCreateFallingRock(int subid,int var03,Vector2 position,int counter=0,int angle=0)
    {
        if(!InteractionSlotAvailable)return false;
        AddEntity(new FallingRockRoomEntity(this,_agesFactory.Resources.FallingRocks,subid,var03,position,counter,angle));return true;
    }

    internal void RecreateLightableTorches(LightableTorchState state)
    {
        // Native $90:$07 clears all PART$06 slots before its checked C7
        // interaction allocation. It does not clear wNumTorchesLit.
        foreach (var entity in _activeEntities.OfType<LightableTorchRoomEntity>().ToArray())
        { _activeEntities.Remove(entity); FreeEntity(entity); }
        if (!InteractionSlotAvailable) return;
        AddEntity(_agesFactory.CreateLightableTorchScanner(state));
    }
    public void LoadCutsceneRoom(int group, OracleRoomData room, bool includeTimePortals)
    {
        Clear();
        _roomForActiveEntities = room;
        if (!includeTimePortals)
            return;
        foreach (IRoomEntity portal in _agesFactory.CreateTimePortals(group, room))
            AddEntity(portal);
    }
}
