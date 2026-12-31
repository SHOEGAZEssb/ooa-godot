
namespace Oracles;

/// <summary>The event advances this original interaction slot, including native NPC work.</summary>
internal sealed class CarpenterRoomEntity : NpcCharacterRoomEntityAdapter, IRoomBlocker, ITalkTarget,
    INativeInteractionRoomEntity, INativeObjectGraphicsInitialization, IFixedRoomEntity, IRoomEntityLifetime,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, ITasNpcSlotState
{
    private CarpenterEvent? _event;
    private readonly OracleRuntimeState _memory;
    private readonly OracleSaveData? _save;
    private readonly CarpenterDatabase _database;
    private NativeInteractionState? _slot;
    private bool _initialized;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !_initialized && !Finished;
    public bool UpdatesDuringDialogue => !Finished;
    public bool UpdatesDuringRoomEntityFreeze => !Finished;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => NativeInitializationPending && GlobalAdmissionAllowed
        ? InteractionGraphicsHeaders.For(AgesGameContent.AssetRoot).Get(AgesInteractionId.Carpenter, Npc.BaseRecord.SubId) : null;

    // carpenter.s checks the bridge and Zelda gates before interactionInitGraphics;
    // unreturned workers and other companion variants reject only after loading it.
    private bool GlobalAdmissionAllowed => _save?.HasGlobalFlag(_database.Constant("bridge-flag")) != true &&
        (_save?.IsLinkedGame != true || _save.HasGlobalFlag(_database.Constant("zelda-flag")));
    public int ScriptSubid { get; }
    public bool Returned { get; }
    public NpcCharacter Npc => Entity;
    internal NativeInteractionState NativeSlot => _slot ?? throw new InvalidOperationException("Carpenter has no live interaction slot.");
    internal void BindEvent(CarpenterEvent owner) => _event = owner;

    public CarpenterRoomEntity(NpcCharacter npc, CarpenterDatabase database,
        OracleRuntimeState runtime, OracleSaveData? save, OracleRoomData room, long tick)
        : base(npc, npc.SetTransitionDrawOffset)
    {
        _memory = runtime;
        _save = save;
        _database = database;
        int found = runtime.ReadWramByte(database.Constant("found-address"));
        int subid = npc.Record.SubId & 0x0f;
        if (!GlobalAdmissionAllowed)
            npc.SetActive(false);
        ScriptSubid = subid;
        if (subid >= 2)
        {
            bool foundWorker = (found & (1 << subid)) != 0;
            Returned = room.Id == 0x25 && foundWorker;
            if (room.Id == 0x25)
            {
                if (!Returned) npc.SetActive(false);
                else if (found == database.Constant("found-mask")) ScriptSubid += 4;
            }
            else if (foundWorker || save?.ReadWramByte(AgesWramAddress.wAnimalCompanion) != npc.Record.SubId >> 4)
                npc.SetActive(false);
        }
        else if (subid == 0 && found == database.Constant("found-mask"))
        {
            ScriptSubid = 5;
            npc.SetStatePosition(new(database.Constant("boss-complete-x"), npc.Position.Y));
        }
        npc.SetCollisionRadii(6, 6);
        npc.SetDialogue(0, string.Empty, canFace: false);
        npc.SetScriptButtonSensitive(false);
        if (subid == 1)
        {
            // objectMakeTileSolid changes collision; the following WRAM write
            // changes the logical tile only, retaining the original picture.
            if (npc.Active)
                room.SetPositionTileAndCollision(npc.Position, 0, 0x0f, tick, preserveRenderedTile: true);
            npc.SetBlocksLink(false);
        }
        npc.SetScriptAnimation(database.Script(ScriptSubid).Animation);
        // carpenter.s @initialize publishes visiblec2 for every retained
        // variant, before its script resumes after room entry.
        npc.ShowInitializedPresentation();
        // carpenter.s @initialize sets visiblec2. The $01 blocker does not
        // run interactionAnimateAsNpc, so no later draw-priority write reveals it.
        if (subid == 1) npc.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex);
    }

    public void BindNativeInteractionSlot(int slot)
    {
        _slot = new(_memory, slot);
        _slot.Clear();
        var source = Npc.BaseRecord;
        _slot[0x40] = 1;
        _slot[0x41] = source.Id;
        _slot[0x42] = source.SubId;
        _slot[0x43] = source.Var03;
        _slot.Position = new Vector2(source.X, source.Y);
    }

    private void Admit()
    {
        if (!NativeInitializationPending) return;
        _initialized = true;
        if (!GlobalAdmissionAllowed || !Npc.Active)
        {
            Finished = true;
            Npc.SetActive(false);
            Npc.NativeActivationChanged?.Invoke(false);
            return;
        }
        // The script host continues to own the live initialized actor.
        // Retaining the allocation here preserves its original physical slot.
        if (_slot is not null)
        {
            _slot[0x40] = 0x81; // interactionSetAlwaysUpdateBit after graphics and admission.
            _slot[0x44] = 1;
            _slot[0x42] = (Npc.BaseRecord.SubId & 0xf0) | ScriptSubid;
            _slot.Position = Npc.Position;
            _slot[0x66] = _slot[0x67] = 6;
            _slot[0x73] = 0x23;
            _slot[0x70] = 0xa3;
            Npc.BindNativeState(_slot);
            // carpenter.s subid0 and subid1 write their own palette after
            // graphics admission even if the script subtype is replaced.
            int placedSubid = Npc.BaseRecord.SubId & 0x0f;
            if (placedSubid is 0 or 1) Npc.SetBasePalette(placedSubid == 0 ? 3 : 0);
            if (ScriptSubid == 1) Npc.SetFixedDrawPriority(ObjectDrawPriority.BehindLinkZIndex, withTerrainEffects: true);
            else Npc.SetExplicitDrawPriority(ObjectDrawPriority.BehindLinkZIndex, withTerrainEffects: true);
        }
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) { Admit(); return; }
        if (!Finished && Npc.Active) _event?.UpdateActor(this);
    }

    TasNpcSlotSnapshot? ITasNpcSlotState.CaptureNativeNpcSlot() =>
        !NativeInitializationPending && _slot is not null ? new(_slot[0x44],
            OracleObjectPosition.FromPixels(Npc.Position), true, unchecked((short)_slot.Word(0x4e)),
            Counter1: _slot[0x46], Substate: _slot[0x45], NativeSubid: _slot[0x42],
            Enabled: _slot[0x40], Counter2: _slot[0x47], Angle: _slot[0x49], Speed: _slot[0x50]) : null;

    public override ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        Admit();
        return Finished ? ScreenTransitionPresentation.Hidden : base.PrepareForScreenTransition(spawns);
    }

    public void ReleaseNativeInteractionSlot()
    {
        _event?.RetireActor(this);
        _event = null;
        Npc.BindNativeState(null);
        _slot?.Clear();
        _slot = null;
    }

    public bool BlocksLink(Vector2 center) => Entity.BlocksLinkCenter(center);
    public NpcCharacter? FindTalkTarget(Player player) => Entity.CanTalkTo(player) ? Entity : null;
}
