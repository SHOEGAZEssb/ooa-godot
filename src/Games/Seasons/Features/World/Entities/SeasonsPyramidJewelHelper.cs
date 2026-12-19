namespace Oracles;

// jewelHelper.s: $90:$06 and $07 both select the empty script. Their native states own the chest and pickup.
internal sealed class SeasonsPyramidJewelHelper(SeasonsGameplaySession session, SeasonsTalkNpcDatabase data,
    NativeObjectInstruction source, OracleRoomData room) : INativeInteractionRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    internal const int Chest = 0x06, Jewel = 0x07;
    private const int State = 0x44, Substate = 0x45, Counter = 0x46;
    private const int AwaitOpen = 0, AwaitPuff = 1, AwaitVire = 2;
    private const int PuffDelay = 30, VireDelay = 16, RisePixels = 4, SilentPuff = 0x80;
    private const byte GashaSeedSubId = 1, PyramidJewelSubId = 1;
    private const byte LockMenu = 0x80, LockLinkAndNonInteractions = 0x81;
    private NativeInteractionState _slot = null!;

    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && _slot[State] == 0;
    public bool UpdatesDuringDialogue => NativeInitializationPending;
    public bool UpdatesDuringRoomEntityFreeze => NativeInitializationPending;
    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public void BindNativeInteractionSlot(int slot)
    {
        _slot = new(session.Memory, slot);
        _slot.Clear();
        _slot[0x40] = 1;
        _slot[0x41] = source.Id;
        _slot[0x42] = source.SubId;
        _slot.Position = new(source.X, source.Y);
    }
    public void ReleaseNativeInteractionSlot()
    {
        // $07 can reuse $06's page for the jewel before the end of this interaction pass.
        if (Finished) return;
        _slot.Clear();
        Finished = true;
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    private void Initialize()
    {
        _slot[State] = 1;
        var memory = session.Memory;
        bool linked = memory.ReadField("wIsLinkedGame") != 0;
        bool opened = session.Save.HasRoomFlag(room.Group, room.Id, OracleSaveData.RoomFlagItem);
        if (source.SubId == Jewel)
        {
            if (!linked || !opened || session.Save.HasRoomFlag(room.Group, room.Id, OracleSaveData.RoomFlag80))
            {
                ReleaseNativeInteractionSlot();
                return;
            }
            // one attempt per entry. Even on allocation failure, state one watches the inventory.
            var reward = TreasureDatabase.For(room.AssetRoot).GetObject(SeasonsTreasureId.PyramidJewel, PyramidJewelSubId);
            session.Entities.TryCreateGroundTreasure(GroundTreasureGrantRequest.FromPlacedObject(room, source, reward));
            return;
        }
        if (opened) { ReleaseNativeInteractionSlot(); return; }
        if (!linked)
        {
            memory.SetField("wChestContentsOverride", TreasureId.GashaSeed);
            memory.SetField("wChestContentsOverride", GashaSeedSubId, 1);
            ReleaseNativeInteractionSlot();
            return;
        }
        memory.SetField("wcca2", 0);
        memory.SetField("wcca1", 1);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) { Initialize(); return; }
        if (source.SubId == Jewel)
        {
            if (!session.Inventory.HasTreasure(SeasonsTreasureId.PyramidJewel)) return;
            session.Save.SetRoomFlag(room.Group, room.Id, OracleSaveData.RoomFlag80);
            ReleaseNativeInteractionSlot();
            return;
        }
        if (_slot[Substate] == AwaitOpen)
        {
            if (session.Memory.ReadField("wcca2") == 0 || session.Memory.ReadField("wLinkDeathTrigger") != 0) return;
            _slot[Substate] = AwaitPuff;
            _slot[Counter] = PuffDelay;
            session.Memory.SetField("wMenuDisabled", LockMenu);
            session.DisabledObjects = LockLinkAndNonInteractions;
            return;
        }
        // interactionDecCounter1 wraps through $ff after a failed allocation at zero.
        if (--_slot[Counter] != 0) return;
        var position = _slot.Position - Vector2.Down * RisePixels;
        if (_slot[Substate] == AwaitPuff)
        {
            if (session.Entities.TryCreateVirePuff(position, 0, SilentPuff) < 0) return;
            session.Sound.PlayNativeSound(SoundId.SndScentSeed);
            _slot[Substate] = AwaitVire;
            _slot[Counter] = VireDelay;
            return;
        }
        var vire = session.Entities.TryAllocateInteraction(() => new SeasonsJewelVire(session, data, room,
            source with { Id = SeasonsInteractionId.Vire, SubId = 0, Y = (int)position.Y, X = (int)position.X }));
        if (vire is null) return;
        session.Save.SetRoomFlag(room.Group, room.Id, OracleSaveData.RoomFlagItem);
        ReleaseNativeInteractionSlot();
    }
}
