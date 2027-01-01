namespace Oracles;

// INTERAC $b3:$04 runs the trigger script. CUTSCENE $10 owns the Room of Rites until the warp.
internal sealed class FlamesOfDestructionTrigger(SeasonsGameplaySession session, SeasonsTalkNpcDatabase npcs)
    : CutsceneCommandHost, INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
        IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    private NativeInteractionState _state = null!;
    private CutsceneCommandRunner _runner = null!;
    public Node2D? PresentationNode => null;
    public bool Finished { get; private set; }
    public bool UpdatesDuringDialogue => true;
    public bool UpdatesDuringRoomEntityFreeze => true;
    public bool NativeInitializationPending => _state[0x44] == 0;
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
    }

    public override void WriteMemory(string binding, int value)
    {
        if (binding != "wCutsceneTrigger" || value != FlamesOfDestruction.Cutscene) throw UnsupportedCommand(binding);
        session.Memory.SetField(binding, (byte)value);
    }
    public override void ScriptEnded() { }
    internal FlamesOfDestruction CreateCutscene() => new(session, npcs);

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        var memory = session.Memory;
        switch (_state[0x44])
        {
            case 0:
                if (memory.ReadField("wIsLinkedGame") == 0 || session.Save.HasGlobalFlag(SeasonsGlobalFlag.FlamesOfDestructionSeen))
                {
                    Finished = true;
                    return;
                }
                _state[0x44] = 1;
                _runner.Start(CutsceneCommandCatalog.Load(SeasonsGameContent.AssetRoot + "cutscenes/flame_of_destruction.tsv"));
                goto case 1;
            case 1:
                _runner.AdvanceFrame();
                return;
        }
    }
}

// bank3Cutscene_state0 clears the trigger's slot on the first foreground visit.
internal sealed class FlamesOfDestruction(SeasonsGameplaySession session, SeasonsTalkNpcDatabase npcs)
{
    internal const int Cutscene = 0x10;
    private const int FastFadeSpeed = 3, AllPalettes = 0xff, TorchPalette = 0x40;
    private const string State = "wGenericCutscene.cbb3", Counter = "wGenericCutscene.cbb5";
    private OracleRuntimeState Memory => session.Memory;
    private RoomTransitionController Transitions => session.Transitions;
    private UnicornsCaveData Data => UnicornsCaveData.Shared;
    private Color[,] _background = null!;
    private Dictionary<int, Color[]> _sprites = null!;
    internal bool InRites => session.Rooms.ActiveGroup == Data.Rites.Group && session.RoomId == Data.Rites.Room;
    internal bool Returning { get; private set; }

    internal void Advance()
    {
        if (Memory.ReadField("wCutsceneState") == 0)
        {
            for (int i = 0; i < 16; i++) Memory.SetField("wGenericCutscene", 0, i);
            session.Entities.ClearNativeObjectBank(session.Link);
            session.Link.Hide();
            session.DisabledObjects = 0;
            Memory.SetField("wMenuDisabled", 0x80);
            Memory.SetField("wCutsceneState", 1);
            return;
        }

        Transitions.AdvanceNativeWhiteFade();
        int step = Memory.ReadField(State);
        switch (step)
        {
            case 0:
                Memory.SetField(Counter, 0x28);
                Transitions.BeginNativeBlackFade(true, speed: FastFadeSpeed);
                break;
            case 1:
                if (Transitions.NativePaletteFadeActive || !DelayElapsed()) return;
                LoadRites();
                AddFlame(3, 4);
                session.Sound.PlaySound(SoundId.SndLightning);
                Memory.SetField(Counter, 0);
                Memory.SetField("wGenericCutscene.cbba", 0xff);
                Memory.SetField(State, 2);
                step++;
                goto case 2;
            case 2:
                if (!Flash()) return;
                break;
            case 3:
                AddFlame(4, 6);
                session.Sound.PlaySound(SoundId.SndCtrlStopMusic);
                Memory.SetField(Counter, 4);
                // clearFadingPalettes2 preserves textbox BG1 and the lit OBJ4 flame.
                Fill(Colors.Black, 0xfd, 0xef);
                break;
            case 4:
                if (!DelayElapsed()) return;
                Show(0x5008);
                break;
            case 5:
                if (session.Dialogue.IsOpen || !DelayElapsed()) return;
                Transitions.BeginNativeMaskedFade(Colors.Black, false, 0, TorchPalette,
                    _background, _sprites, speed: FastFadeSpeed);
                session.Sound.PlaySound(SoundId.SndLightTorch);
                Memory.SetField(Counter, 30);
                break;
            case 6:
                if (Transitions.NativePaletteFadeActive || !DelayElapsed()) return;
                Transitions.BeginNativeMaskedFade(Colors.Black, false, AllPalettes, 0xaf, _background, _sprites);
                Memory.SetField("wTmpcfc0.genericCutscene.cfc6", 0);
                AddWitches();
                session.Sound.SetNativeActiveMusic(SoundId.MusDisaster);
                session.Sound.PlaySound(SoundId.MusDisaster);
                Memory.SetField(Counter, 30);
                break;
            case 7:
                if (Transitions.NativePaletteFadeActive || !DelayElapsed()) return;
                Show(0x5009);
                break;
            case 8 or 9 or 10:
                if (session.Dialogue.IsOpen || !DelayElapsed()) return;
                Show(0x500a + step - 8);
                break;
            case 11:
                if (session.Dialogue.IsOpen || !DelayElapsed()) return;
                Memory.SetField("wMenuDisabled", 0);
                session.Save.SetGlobalFlag(SeasonsGlobalFlag.FlamesOfDestructionSeen);
                Memory.SetField("wRoomStateModifier", 3);
                Transitions.CancelNativeWhiteFade();
                RestoreCommonPalettes();
                Transitions.WarpDestinationLoading += ReleaseRitesPalettes;
                Memory.SetWramByte(NativeCutsceneRequest.IndexAddress, 3);
                Transitions.ApplyNativeCutsceneWarp(session.Link, Data.RitesExit());
                Returning = true;
                return;
            default:
                throw new InvalidOperationException($"CUTSCENE $10 unexpected substate ${step:x2}.");
        }
        Memory.SetField(State, (byte)(step + 1));
    }

    // both wait helpers decrement cbb5 only after the external gate opens.
    private bool DelayElapsed()
    {
        byte remaining = unchecked((byte)(Memory.ReadField(Counter) - 1));
        Memory.SetField(Counter, remaining);
        return remaining == 0;
    }

    private void LoadRites()
    {
        Transitions.CancelNativeWhiteFade(clearPresentation: true);
        session.Entities.ClearFullscreenCutsceneObjects(session.Rooms, session.Link);
        Memory.ClearRoomReloadRange();
        var room = Data.Rites;
        session.LoadRoom(room.Room, 0, preserveActors: true, group: room.Group);
        Memory.SetField("wScrollMode", 0);
        Memory.SetField("wGfxRegs1.SCX", (byte)room.CameraX);
        Memory.SetField("wGfxRegs2.SCX", (byte)room.CameraX);
        session.Hud.HideStatusBar();
        session.Hud.Hide();
        _background = session.Rooms.BackgroundPalettes.Capture();
        _sprites = Enumerable.Range(0, 8).ToDictionary(i => i, i => Enumerable.Range(0, 4)
            .Select(j => session.World.SpritePalettes[i, j]).ToArray());
        for (int i = 6; i <= 7; i++)
            _sprites[i] = OracleGraphicsData.LoadPaletteColors(SeasonsGameContent.AssetRoot + $"objects/rites_palette{i}.bin", true);
    }

    private bool Flash()
    {
        int tick = Memory.ReadField(Counter) + 1;
        Memory.SetField(Counter, (byte)tick);
        var ends = Data.Values("screenFlashingData@data4", 8);
        int index = Array.FindIndex(ends, end => end >= tick);
        if (ends[index] == 0xff) { RestorePalettes(); return true; }
        byte parity = (byte)(index & 1);
        if (Memory.ReadField("wGenericCutscene.cbba") != parity)
        {
            Memory.SetField("wGenericCutscene.cbba", parity);
            if (parity == 0) Fill(Colors.White, AllPalettes, AllPalettes);
            else RestorePalettes();
        }
        return false;
    }

    private void Fill(Color color, int backgroundMask, int spriteMask)
    {
        var bg = (Color[,])_background.Clone();
        var sprites = new Dictionary<int, Color[]>(_sprites);
        for (int i = 0; i < 8; i++)
        {
            if ((backgroundMask & (1 << i)) != 0)
                for (int j = 0; j < 4; j++) bg[i, j] = color;
            if ((spriteMask & (1 << i)) != 0) sprites[i] = [Colors.Transparent, color, color, color];
        }
        session.Rooms.BackgroundPalettes.Restore(bg);
        session.Entities.SetNativeObjectPalette(sprites);
    }

    private void RestorePalettes()
    {
        session.Rooms.BackgroundPalettes.Restore(_background);
        session.Entities.SetNativeObjectPalette(_sprites);
    }

    // PALH_0f writes BG0 and OBJ0-5. The last displayed torch colors survive until the room load.
    private void RestoreCommonPalettes()
    {
        var bg = new Color[1, 4];
        var sprites = new Color[6, 4];
        Array.Copy(_background, bg, bg.Length);
        Array.Copy(session.World.SpritePalettes, sprites, sprites.Length);
        session.Rooms.BackgroundPalettes.LoadSlots(0, bg);
        session.Entities.LoadNativeObjectPaletteSlots(0, sprites);
    }

    private void ReleaseRitesPalettes()
    {
        Transitions.WarpDestinationLoading -= ReleaseRitesPalettes;
        session.Entities.SetNativeObjectPalette(null);
    }

    private void Show(int text)
    {
        session.Dialogue.ShowMessage(npcs.Text(text), DialogueScreenContext.FullScreen(session.Link.Position.Y), null, 4, text);
        Memory.SetField(Counter, (byte)(text == 0x500c ? 60 : 30));
    }

    private void AddFlame(int subId, int palette)
    {
        if (!session.Entities.InteractionSlotAvailable) return;
        var positions = Data.Values("interactionCodeb0@positions", 10);
        var visual = DungeonInteractionVisual.LoadStandalone(SeasonsGameContent.AssetRoot, "rites_flame");
        Vector2 position = new(positions[subId * 2 + 1], positions[subId * 2]);
        session.Entities.AddEntity(new TwinrovaFlameRoomEntity(session.Save, Data.Rites.Group, Data.Rites.Room,
            subId, (position, visual with { Palette = palette }, 0, 0)));
    }

    private void AddWitches()
    {
        var spawns = Data.Values("loadInteracIdb4@subid6", 6);
        var palettes = Data.Values("twinrovaWitches_getOamFlags@oamFlagsData", 8);
        // OAM $80..$8e selects the fourth extra header loaded after $28.
        var visual = DungeonInteractionVisual.LoadStandalone(SeasonsGameContent.AssetRoot, "rites_witches") with { TileBase = 0x80 };
        for (int i = 0; i < spawns.Length && session.Entities.InteractionSlotAvailable; i += 3)
            session.Entities.AddEntity(new RitesWitch(visual, new(spawns[i + 2], spawns[i + 1]), i / 3, palettes[spawns[i]]));
    }
}

internal sealed partial class RitesWitch : DungeonInteractionVisualEntity, IRoomEntity, IFixedRoomEntity, IRitesPaletteActor,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze
{
    public Node2D Node => this;
    public NativeObjectPool NativePool => NativeObjectPool.Interaction;
    public bool UpdatesDuringDialogue => true;
    public bool UpdatesDuringRoomEntityFreeze => true;
    internal RitesWitch(DungeonInteractionVisual visual, Vector2 position, int animation, int palette)
    {
        InitializeVisual(visual, position, animation, palette, positionedOam: true);
        ZIndex = ObjectDrawPriority.FixedHighPriorityZIndex;
    }
    void IRoomEntity.SetTransitionDrawOffset(Vector2 offset) => SetTransitionDrawOffset(offset);
    void IRitesPaletteActor.ApplyNativePalette(IReadOnlyDictionary<int, Color[]>? palettes) => SetNativePalette(palettes);
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns) => AdvanceAnimation();
}
