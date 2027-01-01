namespace Oracles;

// INTERAC $90:$00. The physical controller owns insertion, script waits,
// both gate graphics phases and the final control release.
internal sealed class SeasonsJewelGate(SeasonsGameplaySession session, SeasonsTalkNpcDatabase npcs,
    NativeObjectInstruction source, OracleRoomData room)
    : CutsceneCommandHost, INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    internal const int SubId = 0;
    private const int State = 0x44, Substate = 0x45, Counter = 0x46;
    private const byte AllJewels = 0x0f, GateOpened = 0x80, DisabledMask = 0x81;
    private const int Inserting = 1, LastJewel = 2, HalfOpen = 3, Open = 4, Releasing = 5;
    private const int FirstOpenWait = 30, FinalOpenWait = 60, ShakeFrames = 6;
    private static SeasonsJewelGateData Data => SeasonsJewelGateData.Shared;
    private static readonly Lazy<IReadOnlyDictionary<string, IReadOnlyList<CutsceneCommand>>> Scripts =
        new(() => CutsceneCommandCatalog.LoadPrograms(SeasonsGameContent.AssetRoot + "cutscenes/jewel_gate.tsv"));
    private readonly NativeScriptInputControl _input = new(session.Memory);
    private NativeInteractionState _slot = null!;
    private CutsceneCommandRunner _script = null!;
    private bool _finished;
    public bool Finished => _finished;
    public bool NativeInitializationPending => !_finished && _slot[State] == 0;
    public bool UpdatesDuringDialogue => NativeInitializationPending;
    public bool UpdatesDuringRoomEntityFreeze => NativeInitializationPending;
    public Node2D? PresentationNode => null;
    public void SetTransitionDrawOffset(Vector2 offset) { }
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
        if (_finished) return;
        _input.Cancel();
        session.Link.CancelOwnedNativeState08(this);
        Delete();
    }

    private void Delete()
    {
        _script.Clear();
        _slot.Clear();
        _finished = true;
    }

    private void SpawnJewel(int index) =>
        session.Entities.TryAllocateInteraction(() => new SeasonsInsertedJewel(session, npcs,
            source.FreshInteraction(SeasonsInteractionId.Jewel, index, 0, 0), room));

    private void Initialize()
    {
        _slot[State] = 1;
        _script.Start(Scripts.Value["jewelHelperScript_insertedJewel"]);
        int inserted = session.Save.ReadField("wInsertedJewels");
        for (int i = 0; i < Data.Sockets.Count; i++)
            if ((inserted & (1 << i)) != 0)
                SpawnJewel(i);
        if (session.Save.HasRoomFlag(room.Group, room.Id, GateOpened)) Delete();
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) Initialize();
        return ScreenTransitionPresentation.Hidden;
    }

    private bool TryInsert(Player player)
    {
        if (player.NativeDispatchId != SpecialObjectId.Link || !player.NativeScriptLinkVulnerable ||
            player.FacingVector != Vector2I.Up ||
            ((0x36 - (int)player.Position.Y) & 255) >= 0x15) return false;
        int x = (int)player.Position.X;
        for (int index = 0; index < Data.Sockets.Count; index++)
        {
            var socket = Data.Sockets[index];
            if (((socket.X + 1 - x) & 255) >= 3 || !session.Inventory.HasTreasure(socket.Treasure)) continue;
            session.Inventory.LoseTreasure(socket.Treasure);
            int inserted = session.Save.ReadField("wInsertedJewels");
            session.Save.WriteField("wInsertedJewels", (byte)(inserted | (1 << index)));
            SpawnJewel(index);
            _input.SetDisabledObjects(DisabledMask);
            _input.SetMenuDisabled(DisabledMask);
            session.Sound.PlaySound(SoundId.SndSolvePuzzle);
            player.RequestNativeScriptFacing(this, 0);
            _slot[Substate] = Inserting;
            _script.Start(Scripts.Value["jewelHelperScript_insertedJewel"]);
            return true;
        }
        return false;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (_finished) return;
        if (NativeInitializationPending) { Initialize(); return; }
        switch (_slot[Substate])
        {
            case 0:
                if (!TryInsert(frame.Player)) return;
                goto case Inserting;
            case Inserting:
                _script.AdvanceFrame();
                if (_script.Active) return;
                if (session.Save.ReadField("wInsertedJewels") == AllJewels)
                {
                    _slot[Substate] = LastJewel;
                    _script.Start(Scripts.Value["jewelHelperScript_insertedAllJewels"]);
                    // @insertedAllJewels falls through into substate2, so the
                    // first wait is installed on the same interaction visit.
                    goto case LastJewel;
                }
                else
                {
                    _slot[Substate] = 0;
                    ReleaseControl();
                }
                return;
            case LastJewel:
                _script.AdvanceFrame();
                if (!_script.Active) _slot[Substate] = HalfOpen;
                return;
            case HalfOpen:
                foreach (var tile in Data.Tiles)
                    room.SetInterleavedMetatile(OracleRoomData.MetatileCenter(tile.Position),
                        tile.OpenTile, tile.ClosedTile, tile.Interleave, session.AnimationTicks, writeLayout: false);
                session.Entities.OnRoomTileChanged();
                _slot[Substate] = Open;
                _slot[Counter] = FirstOpenWait;
                SpawnPuffs(0);
                session.Sound.PlaySound(SoundId.SndKillEnemy);
                Shake();
                return;
            case Open:
                if (!CountElapsed()) return;
                foreach (var tile in Data.Tiles)
                    if (!session.Rooms.TrySetTile(tile.Position, tile.OpenTile))
                        throw new InvalidOperationException("Tarm jewel gate could not publish the four native tile writes.");
                Shake();
                SpawnPuffs(4);
                session.Sound.PlaySound(SoundId.SndKillEnemy);
                _slot[Substate] = Releasing;
                _slot[Counter] = FinalOpenWait;
                return;
            case Releasing:
                if (!CountElapsed()) return;
                ReleaseControl();
                session.Sound.PlaySound(SoundId.SndSolvePuzzle);
                Delete();
                return;
            default: throw new InvalidOperationException($"jewelHelper.s: unsupported gate substate ${_slot[Substate]:x2}.");
        }
    }

    private bool CountElapsed()
    {
        _slot[Counter] = (_slot[Counter] - 1) & 255;
        return _slot[Counter] == 0;
    }

    private void SpawnPuffs(int first)
    {
        for (int i = first; i < first + 4; i++)
            if (!session.Entities.TryCreatePuzzlePuff(Data.Puffs[i])) break;
    }

    private void Shake()
    {
        session.Entities.BeginScreenShake(ShakeFrames);
        session.Sound.PlaySound(SoundId.SndDoorClose);
    }

    private void ReleaseControl()
    {
        _input.SetMenuDisabled(0);
        _input.SetDisabledObjects(0);
    }

    public override void ShowText(int id, string message) => session.ShowText(id, message);
    public override void OrRoomFlag(int flag) => session.Save.SetRoomFlag(room.Group, room.Id, checked((byte)flag));
    public override void ScriptEnded() { }
}

internal sealed class SeasonsInsertedJewel : NativeNpcRoomEntity
{
    private readonly int _index;
    internal SeasonsInsertedJewel(SeasonsGameplaySession session, SeasonsTalkNpcDatabase npcs,
        NativeObjectInstruction source, OracleRoomData room)
        : base(npcs.Create(source, room, session.World.SpritePalettes), session.Memory, session.Link,
            i => npcs.Animation(source.Id, i), npcs.Text)
    {
        _index = source.SubId;
        Npc.SetBlocksLink(false);
        InitializationGraphics = () => InteractionGraphicsHeaders.For(AssetRoot).Get(source.Id, source.SubId);
        InitializationGraphicsOnlyOnRoomArrival = false;
    }
    protected override bool InitializeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        var position = SeasonsJewelGateData.Shared.Graphics[_index];
        WriteByte(0x4b, (int)position.Y);
        WriteByte(0x4d, (int)position.X);
        Npc.SetFixedDrawPriority(ObjectDrawPriority.FixedLowPriorityZIndex);
        Npc.SetScriptVisible(true);
        return false;
    }
    protected override bool UpdateNativeNpc(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => true;
}
