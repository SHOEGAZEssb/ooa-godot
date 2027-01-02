namespace Oracles;

// INTERAC $b3:$00. The script runs during normal gameplay, not a separate
// scene; its native slot, menu and palette owners remain active.
internal sealed class SeasonsWitchesCutscene(SeasonsGameplaySession session,
    NativeObjectInstruction source) : CutsceneCommandHost, INativeInteractionRoomEntity, IFixedRoomEntity,
    IRoomEntityLifetime, IScreenTransitionPreloadRoomEntity, IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze, ISeasonsPaletteUpdate
{
    private NativeInteractionState _state = null!;
    private CutsceneCommandRunner _runner = null!;
    private readonly NativeScriptInputControl _input = new(session.Memory);
    private readonly NativePaletteTransitionOwner _palette = new(session.Transitions);
    void ISeasonsPaletteUpdate.AdvancePaletteBeforeObjects() => _palette.Advance();
    public Node2D? PresentationNode => null;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && _state[0x44] == 0;
    public bool UpdatesDuringDialogue => NativeInitializationPending;
    public bool UpdatesDuringRoomEntityFreeze => true;
    public override bool DialogueOpen => session.Dialogue.IsOpen;
    public override bool ScriptExecutionBlocked => DialogueOpen && !session.Dialogue.AllowsNativeScriptCommands;

    public void BindNativeInteractionSlot(int slot)
    {
        _state = new(session.Memory, slot);
        _state.Clear();
        _state.InitializeHeader(source.Id, source.SubId);
        _state.Position = new(source.X, source.Y);
        _runner = new(this, _state);
    }

    public void ReleaseNativeInteractionSlot()
    {
        _palette.Cancel();
        _runner.Clear();
        _input.Cancel();
        _state.Clear();
    }

    public void SetTransitionDrawOffset(Vector2 offset) { }
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) Advance();
        return ScreenTransitionPresentation.Hidden;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => Advance();

    private void Advance()
    {
        if (Finished) return;
        if (_state[0x44] == 0)
        {
            if (session.Memory.ReadField("wIsLinkedGame") != 0 || session.Save.HasGlobalFlag(SeasonsGlobalFlag.Witches1Seen))
            { Finished = true; return; }
            _state[0x44] = 1;
            session.Memory.SetWramByte(0xcfc0, 0);
            _state[0x73] = 0x50;
            _state[0x70] = 0xd0;
            _runner.Start(CutsceneCommandCatalog.Load(SeasonsGameContent.AssetRoot + "cutscenes/witches_cutscene.tsv"));
        }
        _runner.AdvanceFrame();
    }

    public override bool HasActorBinding(CutsceneActorId actor) => actor.Value == "Cutscene";
    public override void SetActorCoordinates(string actor, int y, int x)
    {
        if (actor != "Cutscene") throw UnsupportedCommand(actor);
        _state.Position = new(x, y);
    }
    public override byte ReadWramByte(ushort address) => session.Memory.ReadWramByte(address);
    public override void SetMenuEnabled(bool enabled) => _input.SetMenuEnabled(session.Link, enabled);
    public override void SetInputEnabled(bool enabled) => _input.SetEnabled(session.Link, enabled);
    public override void SetDisabledObjects(int value) => _input.SetDisabledObjects(checked((byte)value));
    public override void SetMusic(int music)
    {
        int selected = music == 0xff ? session.Sound.NativeRoomMusic : music;
        session.Sound.SetNativeActiveMusic(selected);
        session.Sound.PlayNativeSound(selected);
    }
    public override void SetGlobalFlag(int flag) => session.Save.SetGlobalFlag(flag);
    public override void PlaySound(int sound) => session.Sound.PlayNativeSound(sound);
    public override bool GateOpen(string gate) => gate == "PaletteDone" ? !session.Transitions.NativePaletteFadeActive : throw UnsupportedCommand(gate);
    public override bool UpdateNativeHandler(string handler, CutsceneActorId? actor, int update, int frames, string payload) =>
        handler == "PaletteDone" ? !session.Transitions.NativePaletteFadeActive : throw UnsupportedCommand(handler);
    public override void ShowText(int id, string message) => session.ShowText(id, message);
    public override void ScriptEnded() { _input.Relinquish(); Finished = true; }

    public override void RunNativeHandler(string handler)
    {
        const string signal = "XorSignal~";
        if (handler.StartsWith(signal, StringComparison.Ordinal))
        {
            int bit = Convert.ToInt32(handler[signal.Length..], 16);
            session.Memory.SetWramByte(0xcfc0, (byte)(session.Memory.ReadWramByte(0xcfc0) ^ (1 << bit)));
            return;
        }
        switch (handler)
        {
            case "restartSound": session.Sound.RestartNativeSound(); break;
            case "seasonsFunc_15_632f": SetRoomLighting(true); break;
            case "seasonsFunc_15_6334": SetRoomLighting(false); break;
            case "seasonsFunc_15_6347": SpawnLightning(new(0x38, 0x58)); break;
            case "CreatePuff": session.Entities.TryCreatePuzzlePuff(_state.Position); break;
            case "seasonsFunc_15_635e":
                if (session.Entities.InteractionSlotAvailable)
                    session.Entities.AddEntity(new CloakedWitch(session, new(0x38, 0x60), 0));
                break;
            default: throw UnsupportedCommand(handler);
        }
    }

    private void SetRoomLighting(bool darker)
    {
        if (darker) _palette.Darken(-16);
        else _palette.Brighten();
        session.Memory.SetWramByte(0xc4b2, 0);
        session.Memory.SetWramByte(0xc4b4, 0);
        session.Memory.SetWramByte(0xc4b1, 0x7e);
        session.Memory.SetWramByte(0xc4b3, 0x7e);
    }

    private void SpawnLightning(Vector2 pos)
    {
        var world = session.Entities;
        if (!world.PartSlotAvailable) return;
        var actor = session.OpeningData.CreateActor(0x27, 0, pos);
        var effect = new LightningEffect(actor, () => world.Random.Next().Value, session.Sound.PlaySound,
            world.BeginScreenShake, debris => world.TryCreateInteraction(new KillEnemyPuffSpawn(debris)), world.AssetRoot);
        world.AddEntity(new LightningRoomEntity(actor, effect, subId: 1, var03: 0, allocatedByGetFreePartSlot: true));
    }
}

// INTERAC $bf: the cloaked visitor flickers for sixty updates, then reveals
// the second animation on script scratch bit 0 and retires on bit 1.
internal sealed partial class CloakedWitch : DungeonInteractionVisualEntity, INativeInteractionRoomEntity,
    IFixedRoomEntity, IRoomEntityLifetime, INativeObjectGraphicsInitialization
{
    private readonly SeasonsGameplaySession _session;
    private readonly int _subId;
    private NativeInteractionState _state = null!;
    public Node2D Node => this;
    public Node2D PresentationNode => this;
    public bool Finished { get; private set; }
    public bool NativeInitializationPending => !Finished && _state[0x44] == 0;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => NativeInitializationPending
        ? InteractionGraphicsHeaders.For(AssetRoot).Get(0xbf, _subId) : null;

    internal CloakedWitch(SeasonsGameplaySession session, Vector2 position, int subId)
    {
        _session = session; _subId = subId;
        InitializeVisual(DungeonInteractionVisual.LoadStandalone(SeasonsGameContent.AssetRoot, "cloaked_witch"),
            position, subId, positionedOam: true, deferAnimationInitialization: true);
        ZIndex = ObjectDrawPriority.FromVisible(0x80);
        Visible = false;
    }

    public void BindNativeInteractionSlot(int slot)
    {
        _state = new(_session.Memory, slot);
        _state.Clear();
        _state.InitializeHeader(0xbf, _subId);
        _state.Position = Position;
    }

    public void ReleaseNativeInteractionSlot() => _state.Clear();
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (_state[0x44] == 0)
        {
            SetAnimation(_subId);
            _state[0x44] = 1; _state[0x46] = 60;
            Visible = true;
            return;
        }
        int signals = _session.Memory.ReadWramByte(0xcfc0);
        switch (_state[0x45])
        {
            case 0:
                _state[0x46]--;
                if (_state[0x46] != 0) { Visible = (frame.Counter & 1) != 0; break; }
                _state[0x45]++; Visible = true; break;
            case 1:
                if (_subId == 0 && (signals & 1) != 0) { _state[0x45]++; SetAnimation(2); }
                else if (_subId == 1 && (signals & 0x80) != 0) Finished = true;
                break;
            case 2:
                if ((signals & 2) != 0) Finished = true;
                break;
        }
    }
}
