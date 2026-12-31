
namespace Oracles;

// code/seasons/cutscenes/introCutscenes.s: native controllers $06-$08.
internal sealed partial class SeasonsOpeningEvent
{
    private readonly SeasonsGameplaySession session;
    private readonly CanvasLayer _presentation;
    private readonly Material _whiteFade;
    private readonly CanvasItemMaterial _blackFade = new() { BlendMode = CanvasItemMaterial.BlendModeEnum.Sub };
    private int _fadeRemaining, _fadeDuration;
    private bool _fadeOut;
    internal bool Fading => _fadeRemaining != 0;
    internal SeasonsOpeningScreen Screen { get; }
    internal ColorRect Overlay { get; }
    internal bool CallsOrdinaryGameplay => Phase is SeasonsOpeningPhase.Forest or SeasonsOpeningPhase.Troupe or SeasonsOpeningPhase.Aftermath or SeasonsOpeningPhase.Complete;
    internal SeasonsOpeningLink NativeLink { get; }
    internal SeasonsOpeningPhase Phase { get; set; }
    private int State
    {
        get => session.Memory.ReadField("wCutsceneState");
        set => session.Memory.SetField("wCutsceneState", checked((byte)value));
    }

    internal SeasonsOpeningEvent(SeasonsGameplaySession session, SeasonsOpeningPhase phase)
    {
        this.session = session;
        Phase = phase;
        _presentation = GD.Load<PackedScene>("res://scenes/seasons/din_opening.tscn").Instantiate<CanvasLayer>();
        session.AddChild(_presentation);
        Screen = _presentation.GetNode<SeasonsOpeningScreen>("Cutscene");
        Overlay = _presentation.GetNode<ColorRect>("Foreground/Fade");
        _whiteFade = Overlay.Material;
        Screen.Initialize(session.OpeningData);
        NativeLink = new(session);
    }

    internal void ReleasePresentation()
    {
        _presentation.Visible = false;
        _presentation.QueueFree();
    }

    private bool _nativeWhiteFadeIn;

    internal void Fade(bool outward, bool fast = false, bool black = false, bool nativeWhiteFadeIn = false)
    {
        _fadeOut = outward;
        // The native white fade-in starts at $20 and finishes on borrow.
        // This leaves one admitted update at offset zero before the mode clears.
        _nativeWhiteFadeIn = nativeWhiteFadeIn;
        // Mode $03 publishes $ff through $e0, then stops on the lower step.
        _fadeRemaining = _fadeDuration = nativeWhiteFadeIn || black && outward ? 33 : fast ? 11 : 32;
        Overlay.Material = black ? _blackFade : _whiteFade;
        Overlay.Color = new(Colors.White, outward ? 0 : 1);
    }
    internal void AdvanceFade()
    {
        if (_fadeRemaining == 0) return;
        _fadeRemaining--;
        float amount = (_fadeDuration - _fadeRemaining) * (_fadeDuration == 11 ? 3 : 1) / 31f;
        float alpha = _nativeWhiteFadeIn ? (_fadeRemaining - 1) / 31f : _fadeOut ? amount : 1 - amount;
        Overlay.Color = new(Colors.White, Math.Clamp(alpha, 0, 1));
    }

    private void SetFlash(bool white) => Overlay.Color = new(Colors.White, white ? 1 : 0);
    private void SetCrystalFlash(bool white) => session.WorldRoot.Visible = !white;

    private void SetFullScreen(bool enabled)
    {
        session.RoomView.Visible = !enabled; session.Hud.Visible = !enabled;
        session.WorldRoot.Visible = !enabled || !Screen.Dance;
        session.Transitions.SetCutsceneCameraOrigin(enabled ? new(Screen.CameraX, Screen.CameraY) : Vector2.Zero);
        session.Link.Visible = !enabled;
    }

    private int _counter, _index, _scrollRemaining, _animationTicks, _shakeFrames, _shakePhase;
    private int _templeCounter, _templeScene, _windowY, _sinkTicks, _paletteCycle, _paletteTicks;
    private SeasonsOpeningScreen.DisplayRegisters? _templeDisplayRegisters;
    private Color[,]? _paletteFrom, _paletteTo;
    private Color[,]? _basePalette;
    private int _paletteFrame;
    private bool _restartAfterTemple;
    internal bool InitializingGame => _restartAfterTemple;
    private bool _initializingAftermath;
    private int CutsceneIndex => session.Memory.ReadWramByte(NativeCutsceneRequest.IndexAddress);
    internal bool SkipObjects => _initializingAftermath || Phase == SeasonsOpeningPhase.Dance && State is 2 or 3;

    internal void SelectCutscene(int index)
    {
        Phase = index switch
        {
            0x06 => SeasonsOpeningPhase.Dance,
            0x07 => SeasonsOpeningPhase.Imprisonment,
            0x08 => SeasonsOpeningPhase.TempleSinking,
            0x0e => SeasonsOpeningPhase.OnoxTaunt,
            _ => throw new NotSupportedException($"Seasons intro cutscene ${index:x2} is unbound.")
        };
        session.Memory.SetWramByte(NativeCutsceneRequest.IndexAddress, (byte)index);
        State = 0;
    }

    internal void BeginForestExit()
    {
        session.Save.SetGlobalFlag(SeasonsGlobalFlag.SeasonAlwaysSpring);
        session.Transitions.RequestNativeFadeOutWarp(session.OpeningData.ForestExit(session.Rooms.ActiveGroup, session.RoomId));
        // cutscene03 retains the outgoing Link object and its sleeping pose
        // through the source fade; loading the destination retires it.
        if (NativeLink.Active) session.Transitions.WarpDestinationLoading += RetireForestLink;
        Phase = SeasonsOpeningPhase.Troupe;
    }

    private void RetireForestLink()
    {
        session.Transitions.WarpDestinationLoading -= RetireForestLink;
        NativeLink.End();
    }

    private void BeginAftermath()
    {
        Screen.Hide(); session.Transitions.SetCutsceneCameraOrigin(Vector2.Zero);
        GameplayInitialization.RestoreCheckpoint(session.Save, session.Memory);
        session.Link.WarpTo(new(session.Save.RespawnX, session.Save.RespawnY));
        session.LoadRoom(session.Save.RespawnRoom, session.Save.RespawnStateModifier, group: session.Save.RespawnGroup);
        // loadingRoom installs the season banner and admits state-zero
        // interactions on the next cutscene00 visit (including Impa's DMA).
        session.Transitions.CheckDisplayEraInfoAfterFullRoomLoad();
        session.Transitions.RequestRoomArrivalGraphicsInitialization();
        session.Link.ClearNativeLinkRegistersForRoomLoad();
        GameplayInitialization.RestorePlayer(session.Save, session.Link);
        session.Link.RequestNativeLinkInitialization();
        session.Signal(0, 0);
        session.Hud.Show(); session.RoomView.Show();
        session.Memory.SetWramByte(NativeCutsceneRequest.IndexAddress, 1);
        Phase = SeasonsOpeningPhase.Aftermath;
        Fade(false, black: true);
    }

    internal SeasonsOpeningActor? Spawn(int id, int subid, Vector2 position, int variable = 0) =>
        session.Entities.TryAllocateInteraction(() => new SeasonsOpeningActor(session, id, subid, position, variable));

    private void StrikeLightning(int bits, Vector2 position)
    {
        if (!session.Entities.PartSlotAvailable) return;
        var node = session.OpeningData.CreateActor(0x27, 0, position);
        var effect = new LightningEffect(node, () => session.Random.Next().Value, session.Sound.PlaySound,
            Shake, debris => session.Entities.TryCreateInteraction(new KillEnemyPuffSpawn(debris)),
            SeasonsGameContent.AssetRoot, () => session.Signal(2, session.Signal(2) | bits));
        session.Entities.AddEntity(new LightningRoomEntity(node, effect, subId: 1, var03: bits, allocatedByGetFreePartSlot: true));
    }

    private void Shake(int frames) => _shakeFrames = frames;
    private bool Tick() { _counter--; return _counter == 0; }
    private void PaletteTo(int address)
    {
        _paletteFrom = session.World.Palettes.Capture();
        _paletteTo = OracleGraphicsData.LoadPalette(SeasonsOpeningData.Root + $"opening/palette-{address:x4}.bin", 6, 2);
        // The palette thread consumes the first decrement after the request
        // in this visit, before the next main-thread entry sees mode $08.
        _paletteFrame = 0x1f;
        MixPalette(_paletteFrame);
    }
    internal void AdvanceFrame()
    {
        _initializingAftermath = _restartAfterTemple;
        if (_initializingAftermath)
        {
            // initializeGame and loadingRoom install the aftermath on a
            // main-thread update that does not dispatch the new actor slots.
            _restartAfterTemple = false;
            BeginAftermath();
            return;
        }
        if (Phase is not (SeasonsOpeningPhase.Dance or SeasonsOpeningPhase.Capture or
            SeasonsOpeningPhase.Imprisonment or SeasonsOpeningPhase.TempleSinking or SeasonsOpeningPhase.OnoxTaunt)) return;
        if (_paletteFrame != 0 && --_paletteFrame != 0) MixPalette(_paletteFrame);
        switch (CutsceneIndex)
        {
            case 0x06: Dance(); break;
            case 0x07: Imprisonment(); break;
            case 0x08: Temple(); break;
            case 0x0e: OnoxTaunt(); break;
            default: throw new InvalidOperationException($"Unexpected Seasons opening cutscene ${CutsceneIndex:x2}.");
        }
        if (Screen.Visible) session.Transitions.SetCutsceneCameraOrigin(new(Screen.CameraX, Screen.CameraY));
    }
    private void MixPalette(int remaining)
    {
        int from = (remaining >> 1) & 15, to = 16 - from;
        var colors = session.World.Palettes.Capture();
        int first = (remaining & 1) == 0 ? 5 : 2;
        for (int palette = first; palette < first + 3; palette++)
        for (int shade = 0; shade < 4; shade++)
        {
            Color a = _paletteFrom![palette, shade], b = _paletteTo![palette, shade];
            float Mix(float x, float y) => ((Mathf.RoundToInt(x * 31) * from + Mathf.RoundToInt(y * 31) * to) >> 4) / 31f;
            colors[palette, shade] = new(Mix(a.R, b.R), Mix(a.G, b.G), Mix(a.B, b.B));
        }
        session.World.Palettes.Restore(colors);
    }
    internal void AdvanceShake()
    {
        Vector2 offset = Vector2.Zero;
        if (_shakeFrames > 0)
        {
            int[] amounts = [-2,-1,1,2];
            int y = amounts[session.Random.Next().Value & 3], x = amounts[session.Random.Next().Value & 3];
            offset = new(x, y); _shakeFrames--;
        }
        session.RoomView.SetNativeScrollOffset(offset);
    }
    private void Dance()
    {
        switch (State)
        {
            case 0:
                session.Sound.PlaySound(SoundId.SndCloseMenu); session.Signal(0, 1);
                // cutscene06Func1 explicitly clears D01a bit7 before
                // the fullscreen picture takes over and skips all objects.
                session.Link.SetNativeLinkVisibilityBit(false);
                Screen.ShowDance(); SetFullScreen(true); Fade(false, fast: true);
                _counter = 600; _scrollRemaining = 40; State = 2; break;
            case 2:
                if (session.Fading) return;
                if ((session.FrameCounter & 7) == 0 && _scrollRemaining > 0) { _scrollRemaining--; Screen.ScrollX++; Screen.QueueRedraw(); }
                if (!Tick() && !(_counter < 240 && Input.IsActionJustPressed("attack"))) return;
                session.Sound.PlaySound(SoundId.SndCloseMenu); Fade(true, fast: true); State = 3; break;
            case 3:
                if (session.Fading) return;
                // cutscene06Func3 restores only bit7 before the first
                // special-object dispatch consumes the pending Link ID.
                session.Link.SetNativeLinkVisibilityBit(true);
                Screen.Hide(); SetFullScreen(false); session.Signal(0, 0); Fade(false); State = 4; break;
            case 4:
                if (session.Signal(0) != 2) return;
                _index = 0; Strike(); PaletteTo(0x44e8);
                session.Sound.PlaySound(SoundId.SndCtrlStopMusic); State = 5;
                Phase = SeasonsOpeningPhase.Capture; break;
            case 5:
                if (_paletteFrame != 0) return;
                session.Signal(0, 3); ApplyLightningTiles();
                if (!Tick()) return;
                if (++_index < 10) Strike(); else { _counter = 60; State = 6; }
                break;
            case 6:
                if (!Tick()) return;
                session.ShowText(0x0c08); State = 7; break;
            case 7:
                if (session.Dialogue.IsOpen) return;
                StrikeLightning(0x10, new(0x18, 0x70)); State = 8; break;
            case 8:
                if ((session.Signal(2) & 0x10) == 0) return;
                Spawn(0x4e, 7, Vector2.Zero); State = 9; break;
            case 9:
                if (session.Signal(0) != 5) return;
                session.ShowText(0x0c09); State = 10; break;
            case 10:
                if (session.Dialogue.IsOpen) return;
                session.Signal(0, 6); State = 11; break;
            case 11:
                if (session.Signal(0) != 8) return;
                session.ShowText(0x0c14); State = 12; break;
            case 12:
                if (session.Dialogue.IsOpen) return;
                _counter = 30; State = 13; break;
            case 13:
                if (!Tick()) return;
                session.Signal(0, 9); State = 14; break;
            case 14:
                if (session.Signal(0) != 0x0b) return;
                _counter = 60; State = 15; break;
            case 15:
                if (!Tick()) return;
                session.Entities.ClearDynamicInteractions(); NativeLink.End(); session.Link.ClearLinkObjectForCutscene();
                session.Save.SetGlobalFlag(0x30, false);
                SelectCutscene(0x07); Fade(true); break;
        }
    }
    private void Strike()
    {
        int[][] data = [[60,0,0x50,0x20],[60,1,0x70,0x58],[40,0,0x40,0x80],[40,0,0x18,0x30],
            [30,2,0x10,0x80],[30,0,0x40,0x48],[20,0,0x20,0x70],[20,4,0x78,0x88],[20,8,0x70,0x70],[20,0,0x40,0x40]];
        int[] row = data[_index]; _counter = row[0]; StrikeLightning(row[1], new(row[3], row[2]));
    }
    private void ApplyLightningTiles()
    {
        int[][] positions = [[0x65,0x75],[0x07,0x08,0x18],[0x78],[0x66,0x67,0x76,0x77]];
        for (int bit = 3; bit >= 0; bit--)
        {
            if ((session.Signal(2) & (1 << bit)) == 0) continue;
            session.Signal(2, session.Signal(2) & ~(1 << bit));
            foreach (int position in positions[bit])
            {
                // cutsceneDinDancing_loadListOfTiles redraws the current room's wRoomLayout.
                byte tile = session.Room.GetPackedStorageMetatile((byte)position);
                session.Rooms.TrySetTile((byte)position, tile);
            }
        }
    }
    private void OutsideCastle(int registers)
    {
        Screen.Load("GFXH_SCENE_OUTSIDE_ONOX_CASTLE", "PALH_TILESET_ONOX_CASTLE_OUTSIDE_WINTER", registers);
        SetFullScreen(true);
        Spawn(0x88, registers == 9 ? 0 : 1, Vector2.Zero);
    }
    private void Imprisonment()
    {
        if (State is >= 3 and <= 7) Screen.Animate(0x18, ++_animationTicks);
        switch (State)
        {
            case 0:
                if (session.Fading) return;
                State++; session.Signal(0, 9); _counter = 0x158;
                OutsideCastle(9); session.Sound.PlaySound(SoundId.MusOnoxCastle); Fade(false, nativeWhiteFadeIn: true); break;
            case 1:
                if (session.Fading) return;
                if (Tick()) { Screen.ScrollY = 0; State++; Fade(true); }
                else if ((_counter & 1) == 0 && Screen.ScrollY != 0) { Screen.ScrollY--; Screen.CameraY = Screen.ScrollY; Screen.QueueRedraw(); }
                break;
            case 2:
                if (session.Fading) return;
                State++; session.Signal(0, 0x0a);
                Screen.Load("GFXH_SCENE_INSIDE_ONOX_CASTLE", "PALH_SEASONS_97", 0x0d); _animationTicks = 0;
                Spawn(0x4f, 0, Vector2.Zero); Spawn(0x4f, 1, Vector2.Zero); Fade(false, nativeWhiteFadeIn: true); break;
            case 3:
                if (session.Signal(0) != 0x0b) return;
                for (int index = 3; index >= 0; index--) Spawn(0x4f, 2, Vector2.Zero, index);
                State++; break;
            case 4:
                if (session.Signal(0) != 0x0c) return;
                State++; _counter = 0; break;
            case 5:
                _counter++;
                if (_counter < 17) { SetFlash(_counter is <= 2 or > 4 and <= 6 or > 8 and <= 12 or > 14 and <= 16); return; }
                SetFlash(false); Screen.ClearCastleForCrystal();
                SetCrystalFlash(true);
                session.ShowText(0x1e05); session.Signal(0, 0x0d); State++; break;
            case 6:
                if (session.Dialogue.IsOpen) return;
                SetCrystalFlash(false);
                Screen.RestoreCastle(); session.Sound.PlaySound(SoundId.SndClink); Fade(false, nativeWhiteFadeIn: true); _counter = 240; State++; break;
            case 7:
                if (session.Fading || !Tick()) return;
                State++; Fade(true); break;
            case 8:
                if (session.Fading) return;
                State++; session.Signal(0, 0x0e); OutsideCastle(7); Fade(false, nativeWhiteFadeIn: true); break;
            case 9:
                if (session.Fading || session.Signal(0) != 0x0f) return;
                session.Entities.ClearDynamicInteractions(); SelectCutscene(0x08); Fade(true); break;
        }
    }
    private void Temple()
    {
        switch (State)
        {
            case 0:
                if (session.Fading) return;
                Screen.Load("GFXH_TEMPLEFALL_SCENE1", "PALH_SEASONS_98", 0x0e);
                Spawn(0x77, 1, Vector2.Zero); Spawn(0x77, 0, Vector2.Zero);
                _windowY = Screen.WindowY; _counter = 60; session.Signal(3, 0); _shakePhase = 2;
                session.Sound.PlaySound(SoundId.MusDisaster); Fade(false, nativeWhiteFadeIn: true); State++; break;
            case 1:
                if (!session.Fading && Tick())
                {
                    for (int subid = 4; subid >= 0; subid--) Spawn(0x86, subid, Vector2.Zero);
                    _counter = 180; _sinkTicks = 0; State = 2;
                }
                Earthquake(); break;
            case 2:
                if (Tick())
                {
                    // seasonsFunc_03_7a01 saves the live shaken/sunken
                    // display registers before replacing the temple scene.
                    _templeDisplayRegisters = Screen.CaptureRegisters();
                    _templeScene = 0; SetTempleScene(); session.Signal(3, 0x81); State = 3; return;
                }
                Sink(); Earthquake(); break;
            case 3:
                Earthquake();
                if (!Tick()) return;
                if (++_templeScene != 3) { session.Signal(3, session.Signal(3) + 1); SetTempleScene(); return; }
                Screen.Load("GFXH_TEMPLEFALL_SCENE1", "PALH_SEASONS_98", 0x0e, preserveCamera: true);
                // seasonsFunc_03_7a17 restores the saved hardware registers
                // instead of reinitializing the scroll/window to defaults.
                Screen.RestoreRegisters(_templeDisplayRegisters ??
                    throw new InvalidOperationException("Temple display register snapshot is missing."));
                _templeDisplayRegisters = null;
                _counter = 120; _sinkTicks = 0; _templeScene = 0;
                session.Signal(3, (session.Signal(3) + 1) & 0x7f); State = 4; break;
            case 4:
                if (!Tick()) { Sink(); Earthquake(); return; }
                _templeScene = 3; SetTempleScene(); session.Signal(3, 0xff);
                _paletteTicks = 2; BeginSeasonPalette(); State = 5; break;
            case 5:
                Earthquake(); CycleSeasons();
                if (!Tick()) return;
                if (++_templeScene != 6) { SetTempleScene(); return; }
                _counter = 60; OutsideCastle(7); State++; break;
            case 6:
                if (!Tick()) return;
                session.ShowText(0x1e04); State++; break;
            case 7:
                if (session.Dialogue.IsOpen) return;
                _counter = 90; Fade(true, black: true); State++; break;
            case 8:
                if (session.Fading || !Tick()) return;
                session.Save.ApplyDeathRespawnPreset(0xfe, [0,0xb6,3,2,0x48,0x78,0]);
                session.Memory.SetWramByte(NativeCutsceneRequest.IndexAddress, 0);
                _restartAfterTemple = true;
                break;
        }
    }
    private void Sink()
    {
        if (++_sinkTicks != 7) return;
        _sinkTicks = 0; _windowY++; Screen.WindowY = _windowY;
    }
    private void SetTempleScene()
    {
        if (_templeScene >= 3)
        {
            int[] rooms = [0xb8,0xc6,0xc8], seasons = [1,2,2];
            session.LoadRoom(rooms[_templeScene - 3], seasons[_templeScene - 3], spawn: false, preserveActors: true);
            Image graphics = session.World.NativeRoomGraphics(rooms[_templeScene - 3], seasons[_templeScene - 3]);
            Screen.UploadRoom(session.Room, graphics, _templeScene == 5 ? 0 : 0x60);
            _paletteCycle = new[] { 2,3,1 }[_templeScene - 3];
        }
        string palette = _templeScene < 3 ? "PALH_TILESET_SUBROSIA_TEMPLE_VARIANT_UNUSED" :
            new[] { "PALH_TILESET_OVERWORLD_SUMMER_A", "PALH_TILESET_OVERWORLD_WINTER_A", "PALH_TILESET_OVERWORLD_AUTUMN_A" }[_templeScene - 3];
        Screen.Load($"GFXH_TEMPLEFALL_SCENE{_templeScene + 2}", palette, 4, preserveCamera: true);
        _basePalette = session.World.Palettes.Capture();
        _counter = 90;
    }
    private void CycleSeasons()
    {
        if (--_paletteTicks != 0) return;
        _paletteTicks = 2;
        if (--_templeCounter == 0) BeginSeasonPalette(); else MixPalette(_templeCounter);
    }
    private void BeginSeasonPalette()
    {
        _templeCounter = 31; _paletteCycle = (_paletteCycle + 1) & 3;
        int address = new[] { 0x49b0,0x4a10,0x49e0,0x4a40 }[_paletteCycle];
        PaletteTo(address);
        _paletteFrame = 0; _paletteFrom = _basePalette;
        MixPalette(_templeCounter);
    }
    private void Earthquake()
    {
        if ((session.FrameCounter & 15) == 0) session.Sound.PlaySound(SoundId.SndRumble2);
        int[][] offsets = [[0,0,0,0,0,1,0,0],[0,0,1,0,0,0,-1,0],[-1,1,0,1,0,0,-1,0]];
        int[] values = offsets[_shakePhase];
        int dy = values[session.Random.Next().Value & 7];
        Screen.ScrollY = (Screen.CameraY + dy) & 255; Screen.ScrollX = Screen.CameraX;
        int wy = values[session.Random.Next().Value & 7];
        Screen.WindowX = 0x4c - 7; Screen.WindowY = _windowY + wy; Screen.QueueRedraw();
    }
}

internal enum SeasonsOpeningPhase { Pregame, Arrival, Forest, Troupe, Dance, Capture, Imprisonment, TempleSinking, Aftermath, Complete, OnoxTaunt }
