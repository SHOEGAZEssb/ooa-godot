namespace Oracles;

// introCutscenes.s, cutsceneOnoxTauntingHandler. Din and Onox use the same castle
// background, interaction slots, and object-script playback as the earlier imprisonment.
internal sealed partial class SeasonsOpeningEvent
{
    private Color[,]? _castleBackground, _castleSprites;
    private int _castleFade;

    private void OnoxTaunt()
    {
        if (State >= 3)
        {
            Screen.Animate(0x18, ++_animationTicks);
            if (_castleFade < 0 && State is 5 or 6)
                ShadeCastle(++_castleFade, sprites: State == 5, background: State == 6);
        }
        switch (State)
        {
            case 0:
                if (Fading) return;
                session.Hud.Hide();
                session.Entities.ClearDynamicInteractions();
                session.Sound.PlaySound(SoundId.SndCtrlFastFadeOut);
                session.Link.Hide();
                session.Signal(0, 0);
                _counter = 60; State++;
                break;
            case 1:
                if (!Tick()) return;
                _counter = 20;
                session.ShowText(0x1719, textboxFlags: 4);
                State++;
                break;
            case 2:
                if (session.Dialogue.IsOpen || !Tick()) return;
                Screen.Load("GFXH_SCENE_INSIDE_ONOX_CASTLE", "PALH_SEASONS_97", 0x0d);
                _castleBackground = session.World.Palettes.Capture();
                _castleSprites = (Color[,])session.World.SpritePalettes.Clone();
                SetFullScreen(true);
                Spawn(0xa5, 6, Vector2.Zero);
                Overlay.Material = _whiteFade;
                _animationTicks = _counter = 0;
                session.Sound.PlaySound(SoundId.SndLightning);
                State++;
                break;
            case 3:
                int frame = ++_counter;
                var flashes = session.OpeningData.OnoxFlash;
                int phase = Array.FindIndex(flashes, stop => stop >= frame);
                if (flashes[phase] != 0xff) { SetFlash((phase & 1) == 0); return; }
                SetFlash(false);
                _castleFade = -16;
                ShadeCastle(_castleFade, sprites: true, background: true);
                _counter = 60;
                session.Sound.PlaySound(SoundId.MusDisaster);
                State++;
                break;
            case 4:
                if (!Tick()) return;
                _counter = 60; State++;
                break;
            case 5:
                if (_castleFade < 0 || !Tick()) return;
                _castleFade = -16;
                _counter = 90; State++;
                break;
            case 6:
                if (!Tick()) return;
                Spawn(0x4f, 5, Vector2.Zero);
                State++;
                break;
            case 7:
                if (session.Signal(0) == 0) return;
                session.Sound.PlaySound(SoundId.SndCtrlFastFadeOut);
                session.Memory.SetWramByte(0xcc66, 0);
                session.Memory.SetWramByte(NativeCutsceneRequest.IndexAddress, 1);
                Screen.Hide();
                SetFullScreen(false);
                session.Transitions.RequestNativeFadeOutWarp(new(session.Rooms.ActiveGroup, session.RoomId, 0, 0, 0,
                    2, 0x5d, 0, 0, 3, DirectFadeOut: true, NativeSource: "introCutscenes.s:cutscene0eFunc7"));
                session.FinishOpening();
                break;
        }
    }

    private void ShadeCastle(int offset, bool sprites, bool background)
    {
        if (background)
        {
            Color[,] colors = (Color[,])_castleBackground!.Clone();
            for (int p = 0; p < colors.GetLength(0); p++)
            for (int s = 0; s < colors.GetLength(1); s++)
                colors[p,s] = BackgroundPaletteState.OffsetGbcColor(colors[p,s], offset);
            session.World.Palettes.Restore(colors);
        }
        if (!sprites) return;
        var palettes = new Dictionary<int, Color[]>();
        for (int p = 0; p < _castleSprites!.GetLength(0); p++)
        {
            var colors = new Color[4];
            for (int s = 0; s < colors.Length; s++)
                colors[s] = BackgroundPaletteState.OffsetGbcColor(_castleSprites[p,s], offset);
            palettes.Add(p, colors);
        }
        foreach (var actor in session.Entities.EntityAdapters<SeasonsOpeningActor>())
            actor.Node.SetScriptPaletteOverrides(palettes);
    }
}
