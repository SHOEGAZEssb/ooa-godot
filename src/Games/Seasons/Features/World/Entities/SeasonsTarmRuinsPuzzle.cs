namespace Oracles;

// INTERAC $6b:$06/$07/$08/$10. Each variant keeps its source state in the
// physical interaction slot and uses the existing tile and script owners.
internal sealed class SeasonsTarmRuinsPuzzle(SeasonsGameplaySession session, NativeObjectInstruction source,
    OracleRoomData initialRoom) : CutsceneCommandHost, INativeInteractionRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity, IScrollPersistentRoomEntity,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    internal const int Stairs = 6, SeasonalWall = 7, EscapedLostWoods = 8, FlowerPath = 0x10;
    private const byte State = 0x44, Enabled = 0x40, Winter = 3;
    private const byte ArmosTile = 0xd6, ArmosTarget = 0x9c, Soil = 4, Ground = 9, OpenPath = 0xbc;
    private static readonly Lazy<IReadOnlyList<CutsceneCommand>> StairScript =
        new(() => CutsceneCommandCatalog.Load(SeasonsGameContent.AssetRoot + "cutscenes/tarm_stairs.tsv"));
    private OracleRoomData _room = initialRoom;
    private NativeInteractionState _slot = null!;
    private CutsceneCommandRunner _script = null!;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && _slot[State] == 0;
    public bool PersistsAcrossScroll => source.SubId == SeasonalWall && (_slot[Enabled] & 3) == 3;
    public bool UpdatesDuringDialogue => NativeInitializationPending;
    public bool UpdatesDuringRoomEntityFreeze => NativeInitializationPending || source.SubId == SeasonalWall && _slot[State] == 2;
    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }
    public void EnterRoom(OracleRoomData room) => _room = room;
    public override bool DialogueOpen => session.Dialogue.IsOpen;
    public override bool ScriptExecutionBlocked => DialogueOpen || session.Memory.ReadField("wLinkDeathTrigger") != 0;

    public void BindNativeInteractionSlot(int slot)
    {
        _slot = new(session.Memory, slot);
        _slot.Clear();
        _slot.InitializeHeader(source.Id, source.SubId);
        _slot.Position = new(source.X, source.Y);
        _script = new(this, _slot);
    }
    public void ReleaseNativeInteractionSlot()
    {
        if (Finished) return;
        _script.Clear();
        _slot.Clear();
        Finished = true;
    }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        // Incoming state-zero interactions receive their first native
        // visit during scrolling, including flags that delete them.
        // Each subtype still owns its own scroll-mode admission.
        if (NativeInitializationPending)
            UpdateFrame(default, spawns);
        return ScreenTransitionPresentation.Hidden;
    }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        switch (source.SubId)
        {
            case Stairs: UpdateStairs(); break;
            case SeasonalWall: UpdateSeasonalWall(); break;
            case EscapedLostWoods:
                if ((session.Memory.ReadField("wScrollMode") & 1) == 0) return;
                if (session.Memory.ReadField("wScreenTransitionDirection") == 0) session.Sound.PlaySound(SoundId.SndSolvePuzzle);
                ReleaseNativeInteractionSlot();
                break;
            case FlowerPath:
                if ((session.Memory.ReadField("wScrollMode") & 1) == 0) return;
                if (!RoomFlagSet(0xc0))
                {
                    if (_room.GetMetatile(_slot.Position) == ArmosTile) return;
                    OrRoomFlag((session.Rooms.BlockPushAngle & 0x7f) == ObjectAngle.Left ? 0x80 : 0x40);
                }
                ReleaseNativeInteractionSlot();
                break;
            default: throw UnsupportedCommand($"miscellaneous1.s: ${source.SubId:x2}");
        }
    }

    private void UpdateStairs()
    {
        switch (_slot[State])
        {
            case 0:
                if (RoomFlagSet(0x40)) ReleaseNativeInteractionSlot();
                else { _slot[State] = 1; _script.Start(StairScript.Value); }
                return;
            case 1:
                if (_room.GetMetatile(_slot.Position) != Soil) return;
                _slot[State] = 2;
                goto case 2;
            case 2: _script.AdvanceFrame(); return;
            default: throw UnsupportedCommand("Tarm Armos stairs state");
        }
    }

    private void UpdateSeasonalWall()
    {
        if (session.Rooms.ActiveGroup != 0 || session.RoomId != 0x42)
        { ReleaseNativeInteractionSlot(); return; }
        int season = session.Memory.ReadField("wRoomStateModifier");
        int mask = _slot[0x4b];
        byte tile = (byte)_slot[0x4d];
        switch (_slot[State])
        {
            case 0:
                _slot[State] = 1;
                if (season != Winter || RoomFlagSet(mask)) ReleaseNativeInteractionSlot();
                else _slot[Enabled] |= 2;
                return;
            case 1:
                if (season != Winter) ReleaseNativeInteractionSlot();
                else if (_room.ReadNativeLayoutByte(tile, session.Memory) == ArmosTarget) _slot[State] = 2;
                return;
            case 2:
                // cutscene05's room reload publishes the destination fade-in
                // through the transition owner, rather than a second WRAM
                // palette clock. Native state2 polls the active fade.
                if (season == Winter || session.Memory.ReadField("wPaletteThread_mode") == 0 &&
                    !session.Transitions.NativeArrivalPaletteOffset.HasValue) return;
                OrRoomFlag(mask);
                session.Entities.TryWriteQueuedRoomTile(session.Rooms, (byte)(tile - 1), Ground);
                session.Entities.TryWriteQueuedRoomTile(session.Rooms, tile, OpenPath);
                session.Sound.PlaySound(SoundId.SndSolvePuzzle);
                ReleaseNativeInteractionSlot();
                return;
            default: throw UnsupportedCommand("Tarm seasonal wall state");
        }
    }

    protected override (RoomSession Rooms, RoomEntityManager Entities) ScriptTileRoom => (session.Rooms, session.Entities);
    public override byte ScriptTilePosition => (byte)_room.GetPackedPosition(_slot.Position);
    public override bool RoomFlagSet(int flag) => session.Save.HasRoomFlag(_room.Group, _room.Id, checked((byte)flag));
    public override void OrRoomFlag(int flag) => session.Save.SetRoomFlag(_room.Group, _room.Id, checked((byte)flag));
    public override void PlaySound(int sound) => session.Sound.PlayNativeSound(sound);
    public override bool HasActorBinding(CutsceneActorId actor) => actor.Value == "Self";
    public override void SetActorCoordinates(string actor, int y, int x) => _slot.Position = new(x, y);
    public override void RunNativeHandler(string handler)
    {
        if (handler == "CreatePuff") session.Entities.TryCreatePuzzlePuff(_slot.Position);
        else throw UnsupportedCommand(handler);
    }
    public override void ScriptEnded() => ReleaseNativeInteractionSlot();
}
