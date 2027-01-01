namespace Oracles;

// INTERAC $b3:$04 runs the trigger script. CUTSCENE $10 owns the Room of Rites until the warp.
internal sealed class FlamesOfDestruction(SeasonsGameplaySession session, SeasonsTalkNpcDatabase npcs)
    : CutsceneCommandHost, INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
        IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    internal const int Cutscene = 0x10;
    private const int FirstText = 0x5008, LastText = 0x500c;
    private const int CameraX = 0x28, FastFade = 8, FullFade = 32;
    private readonly NativeScriptInputControl _input = new(session.Memory);
    private NativeInteractionState _state = null!;
    private CutsceneCommandRunner _runner = null!;
    private Sprite2D? _background;
    private readonly List<RitesActor> _actors = [];
    private int _phase, _ticks, _text;
    public Node2D? PresentationNode => null;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => true;
    public bool UpdatesDuringRoomEntityFreeze => true;
    public bool NativeInitializationPending => _phase == 0;
    public override bool DialogueOpen => session.Dialogue.IsOpen;
    public void SetTransitionDrawOffset(Vector2 offset) { }

    public void BindNativeInteractionSlot(int slot)
    {
        _state = new(session.Memory, slot);
        _state.Clear();
        _state[0x40] = 1;
        _state[0x41] = 0xb3;
        _state[0x42] = 4;
        _state.Position = new(0x58, 0x28);
        _runner = new(this, _state);
    }

    public void ReleaseNativeInteractionSlot()
    {
        _runner.Clear();
        _state.Clear();
        _input.Cancel();
        if (_background is null) return;
        _background.QueueFree();
        session.Hud.ShowStatusBar();
        session.Link.Show();
    }

    public override void WriteMemory(string binding, int value)
    {
        if (binding != "wCutsceneTrigger" || value != Cutscene) throw UnsupportedCommand(binding);
        session.Memory.SetField(binding, (byte)value);
    }
    public override void ScriptEnded() { }
    internal void StartCutscene() => _phase = 2;

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        var memory = session.Memory;
        foreach (var actor in _actors) actor.Animate();
        switch (_phase)
        {
            case 0:
                if (memory.ReadField("wIsLinkedGame") == 0 || session.Save.HasGlobalFlag(SeasonsGlobalFlag.FlamesOfDestructionSeen))
                {
                    Finished = true;
                    return;
                }
                _phase++;
                _state[0x44] = 1;
                _runner.Start(CutsceneCommandCatalog.Load(SeasonsGameContent.AssetRoot + "cutscenes/flame_of_destruction.tsv"));
                goto case 1;
            case 1:
                _runner.AdvanceFrame();
                return;
            case 2:
                memory.SetField("wCutsceneState", 1);
                _input.SetEnabled(session.Link, false);
                session.Hud.HideStatusBar();
                session.Link.Hide();
                _ticks = FastFade;
                _phase++;
                return;
            case 3:
                if (--_ticks != 0) return;
                var room = session.World.LoadRoom(0x9a, 0, group: 5);
                _background = new Sprite2D
                {
                    Texture = room.Texture, Centered = false, ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex + 1,
                    Position = -session.Transitions.WorldToGameplayScreen(Vector2.Zero) - new Vector2(CameraX, OracleRoomData.GameplayScreenTop)
                };
                session.WorldRoot.AddChild(_background);
                AddFlame(3, 4);
                session.Sound.PlaySound(SoundId.SndLightning);
                _phase++;
                goto case 4;
            case 4:
                var flash = UnicornsCaveData.Shared.Values("screenFlashingData@data4", 8);
                _ticks++;
                int index = Array.FindIndex(flash, end => end >= _ticks);
                _background!.SelfModulate = (index & 1) == 0 ? Colors.White : Colors.Black;
                if (flash[index] != 0xff) return;
                AddFlame(4, 6);
                session.Sound.PlaySound(SoundId.SndCtrlStopMusic);
                _ticks = 4;
                _phase++;
                return;
            case 5:
                if (--_ticks != 0) return;
                Show(FirstText);
                _phase++;
                return;
            case 6:
                if (DialogueOpen) return;
                session.Sound.PlaySound(SoundId.SndLightTorch);
                _ticks = FastFade;
                _phase++;
                return;
            case 7:
                if (--_ticks != 0) return;
                AddWitches();
                session.Sound.SetNativeActiveMusic(SoundId.MusDisaster);
                session.Sound.PlaySound(SoundId.MusDisaster);
                _ticks = FullFade;
                _phase++;
                return;
            case 8:
                _background!.SelfModulate = Colors.Black.Lerp(Colors.White, 1f - (float)--_ticks / FullFade);
                if (_ticks != 0) return;
                _phase++;
                goto case 9;
            case 9:
                if (DialogueOpen) return;
                if (_text < LastText) { Show(_text + 1); return; }
                _input.SetEnabled(session.Link, true);
                session.Save.SetGlobalFlag(SeasonsGlobalFlag.FlamesOfDestructionSeen);
                memory.SetField("wRoomStateModifier", 3);
                memory.SetWramByte(NativeCutsceneRequest.IndexAddress, 1);
                session.Transitions.RequestNativeFadeOutWarp(new(session.Rooms.ActiveGroup, session.RoomId, 0, 0, 0,
                    0, 0x8a, 0x25, 0, WarpDestinationTransition.EnterScreen, DirectFadeOut: true,
                    NativeSource: "linkedGameCutscenes.s:flameOfDestructionCutscene_state1@warpDest"));
                Finished = true;
                return;
        }
    }

    private void Show(int text)
    {
        _text = text;
        session.Dialogue.ShowMessage(npcs.Text(text), DialogueScreenContext.FullScreen(session.Link.Position.Y), null, 4, text);
    }

    private void AddFlame(int subId, int palette)
    {
        var positions = UnicornsCaveData.Shared.Values("interactionCodeb0@positions", 10);
        AddActor(DungeonInteractionVisual.LoadStandalone(SeasonsGameContent.AssetRoot, "rites_flame"),
            new(positions[subId * 2 + 1], positions[subId * 2]), 0, palette);
    }

    private void AddWitches()
    {
        var spawns = UnicornsCaveData.Shared.Values("loadInteracIdb4@subid6", 6);
        var palettes = UnicornsCaveData.Shared.Values("twinrovaWitches_getOamFlags@oamFlagsData", 8);
        // OAM $80..$8e selects the fourth extra header loaded after $28.
        var visual = DungeonInteractionVisual.LoadStandalone(SeasonsGameContent.AssetRoot, "rites_witches") with { TileBase = 0x80 };
        for (int i = 0; i < spawns.Length; i += 3)
            AddActor(visual, new(spawns[i + 2], spawns[i + 1]), i / 3, palettes[spawns[i]]);
    }

    private void AddActor(DungeonInteractionVisual visual, Vector2 position, int animation, int palette)
    {
        var actor = new RitesActor(visual, position, animation, palette);
        _actors.Add(actor);
        _background!.AddChild(actor);
    }
}

internal sealed partial class RitesActor : DungeonInteractionVisualEntity
{
    internal RitesActor(DungeonInteractionVisual visual, Vector2 position, int animation, int palette) =>
        InitializeVisual(visual, position, animation, palette, positionedOam: true);
    internal void Animate() => AdvanceAnimation();
}
