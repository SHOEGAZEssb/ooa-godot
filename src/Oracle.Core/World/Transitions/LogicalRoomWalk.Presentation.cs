namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private RoomPresentation? _presentation;
    private IReadOnlyDictionary<ushort, NativeTextbox>? _presentationText;
    private SceneScript? _presentationScene;
    private RoomPresentation.ModalActor? _modalActor;
    private int _modalActorStart;
    private PanoramaTimeline? _panorama;
    private int? _panoramaReturnFrame;
    private int? _backgroundAnimationReloadAt;
    private IReadOnlyList<StageBackdrop> _backdrops = [];
    private int _backdropIndex = -1;
    private int _backdropAge;
    private const byte HoldCurrentFieldStage = byte.MaxValue;
    private const int FieldTextboxLead = 2;
    private int _fieldTextboxAge = -1;
    private bool _advanceFieldBackdrop;
    private int _stageFadeAge;
    private int _stageFadeDuration;
    private bool _presentationConfirm;
    private bool _presentationShown;
    private bool _presentationRefreshNpcs;
    private int _stageBeat = -1;
    private int _stageAge;
    private RoomPresentation.StageSound[] _stageSounds = [];
    private int _soundAge, _nextStageSound;
    private bool _animateStageBetweenBeats;
    private SceneLightningArtwork? _lightningArtwork;
    private readonly List<SceneLightningStrike> _strikes = [];
    public IReadOnlyList<SceneLightningStrike> SceneLightning => _strikes;
    public byte PresentationEffectCues { get; private set; }
    private byte _publishedStageCues;
    private bool _animateStagePalette;
    public int StagePaletteFrame { get; private set; } = -1;
    public ReadOnlySpan<byte> ActiveStagePalette => _presentation is { } scene && StagePaletteFrame >= 0
        ? scene.PaletteFrames[StagePaletteFrame] : default;

    public Season? SceneSeason { get; private set; }
    public PanoramaFrame? PanoramaFrame => _panorama?.Frame;
    public StageBackdropFrame? StageBackdropFrame => _backdropIndex < 0
        ? null : new(_backdrops[_backdropIndex], _backdrops[_backdropIndex].At(_backdropAge));
    public float StageWhite => Math.Max(_stageFadeDuration == 0 ? 0 : (float)_stageFadeAge / _stageFadeDuration,
        _panoramaReturnFrame is int start && _presentation?.PanoramaReturnHold is byte hold
            ? PanoramaTimeline.ReturnWhite(Frame - start, hold) : 0);
    /// <summary>The room begins showing its reloaded tile graphics.</summary>
    public bool ReloadPresentationBackground => Frame == _backgroundAnimationReloadAt ||
        _panoramaReturnFrame is int start && _presentation?.PanoramaReturnHold is byte hold && Frame - start == hold;
    public NativeTextbox? PresentationText { get; private set; }
    public ushort? PresentationTextId => _presentationScene?.Text;
    /// <summary>A sourced field textbox uses the room below the native status bar.</summary>
    public bool PresentationTextUsesField => _fieldTextboxAge >= 0 || StageUsesLiveStatusBar;
    /// <summary>The staged field displays the live HUD after the native refresh.</summary>
    public bool StageUsesLiveStatusBar { get; private set; }
    /// <summary>Field textbox tiles first reach the native display two updates after opening.</summary>
    public bool PresentationTextVisible => _fieldTextboxAge < 0 || _fieldTextboxAge >= FieldTextboxLead;
    public IEnumerable<RoomActorPose> PresentationActors
    {
        get
        {
            IEnumerable<RoomActorPose> actors = _stageBeat < 0 || _presentation is null
                ? [] : _presentation.Beats[_stageBeat].Actors.Select(actor => actor.At(_stageAge));
            // One native actor can keep moving while the rest of the cast waits for text.
            return _modalActor is { } clip
                ? actors.Where(pose => pose.Actor.Anchor != clip.Actor.Anchor).Append(clip.At(Frame - _modalActorStart))
                : actors;
        }
    }

    public void EnableRoomPresentation(RoomPresentation presentation, IReadOnlyDictionary<ushort, NativeTextbox> text,
        SceneLightningArtwork? lightning = null, IReadOnlyList<StageBackdrop>? backdrops = null)
    {
        if (presentation.TextIds.Any(id => !text.ContainsKey(id)) || presentation.Strikes.Length > 0 && lightning is null ||
            presentation.BackdropCount != (backdrops?.Count ?? 0))
            throw new InvalidDataException("A room performance is missing text or effects.");
        (_presentation, _presentationText, _lightningArtwork) = (presentation, text, lightning);
        _backdrops = backdrops ?? [];
    }

    private bool TickRoomPresentation(bool confirm, byte pressed, int frame)
    {
        if (_presentation is not { } presentation || _presentationShown ||
            _presentationScene is null && (Room.Address != presentation.Room || NpcCues != presentation.RequiredCues || _npcVisit.HoldsControl ||
                _transition is not null || presentation.StartBounds is { } bounds && !bounds.Contains(Position)))
            return false;

        ControlsLocked = true;
        if (_stageFadeAge < _stageFadeDuration)
            _stageFadeAge++;
        if (_animateStagePalette && StagePaletteFrame >= 0 && StagePaletteFrame < presentation.PaletteFrames.Length - 1)
            StagePaletteFrame++;
        PoseAngle = 0xff;
        if (PresentationText is { } dialogue)
        {
            if (_fieldTextboxAge >= 0)
            {
                if (_advanceFieldBackdrop && _backdropAge + 1 < _backdrops[_backdropIndex].Duration)
                    _stageAge = ++_backdropAge;
                if (++_fieldTextboxAge >= FieldTextboxLead)
                    StageUsesLiveStatusBar = true;
            }
            dialogue.Tick((pressed & 3) != 0, (pressed & 0xf0) != 0, frame);
            if (!dialogue.IsOpen)
            {
                PresentationText = null;
                _fieldTextboxAge = -1;
                _presentationScene!.CloseText();
            }
            return true;
        }

        _modalActor = null;
        AdvanceStageSound();
        if (PresentationEffectCues != _publishedStageCues)
        {
            var fresh = PresentationEffectCues & ~_publishedStageCues;
            foreach (var tile in presentation.EffectTiles)
                if ((tile.Cue & fresh) != 0)
                    _tiles.Replace(tile.Cell, tile.Metatile, tile.Collision);
            _publishedStageCues = PresentationEffectCues;
        }
        for (var i = _strikes.Count - 1; i >= 0; i--)
        {
            PresentationEffectCues = _strikes[i].Advance(PresentationEffectCues);
            if (_strikes[i].Complete)
                _strikes.RemoveAt(i);
        }
        if (_animateStageBetweenBeats)
            _stageAge++;
        _presentationConfirm = confirm;
        _presentationScene ??= new(presentation.Scenario, applyRoomEffect: ApplyPerformanceEffect,
            playPresentation: index => AdvancePresentation(presentation, index));
        _presentationScene.Tick(SceneSignal.None, Position, activeTriggers: NpcCues);
        if (_stageBeat >= 0)
        {
            var beat = presentation.Beats[_stageBeat];
            if (beat.PaletteTrack.Length != 0)
            {
                _animateStagePalette = false;
                StagePaletteFrame = beat.PaletteTrack[Math.Min(_stageAge, beat.PaletteTrack.Length - 1)];
            }
            foreach (var actor in beat.Actors)
            {
                if (actor.Anchor != StageActor.Player || !actor.HasMotion)
                    continue;
                Position = actor.At(_stageAge).Position;
                break;
            }
        }
        if (_presentationScene.Text is { } line)
        {
            (_modalActor, _modalActorStart) = (presentation.TextActors.GetValueOrDefault(line), Frame);
            PresentationText = _presentationText![line];
            PresentationText.Open();
        }
        if (_presentationScene.Complete)
        {
            _panorama = null;
            _panoramaReturnFrame = null;
            _stageSounds = [];
            _backdropIndex = -1;
            _stageFadeDuration = 0;
            StagePaletteFrame = -1;
            StageUsesLiveStatusBar = false;
            _animateStagePalette = false;
            (_presentationScene, _stageBeat, _presentationShown) = (null, -1, true);
            if (_presentationRefreshNpcs)
                EnterNpcs();
        }
        return true;
    }

    private void ApplyPerformanceEffect(RoomSceneEffect effect, ushort value)
    {
        switch (effect)
        {
            case RoomSceneEffect.PlaySound:
                Audio.Submit((byte)value);
                break;
            case RoomSceneEffect.StartStageAudio:
                if (_presentation is null || value >= _presentation.AudioTracks.Length)
                    throw new InvalidDataException("Unknown timed scene audio track.");
                (_stageSounds, _soundAge, _nextStageSound) = (_presentation.AudioTracks[value], 0, 0);
                AdvanceStageSound();
                break;
            case RoomSceneEffect.ReleaseFollower:
                ReleaseFollower();
                break;
            case RoomSceneEffect.SetSeason:
                SceneSeason = (Season)value;
                break;
            case RoomSceneEffect.EnterRoom:
                StageUsesLiveStatusBar = false;
                var address = new LayoutAddress((byte)(value >> 8), (byte)value);
                var destination = admit(address);
                if (destination is null || destination.SideView)
                    throw new InvalidDataException($"The scene's overhead destination {address} is not admitted.");
                Enter(destination, null);
                _enteredWarpTile = null;
                _weaponContact.Clear();
                RememberFloorEntrance();
                break;
            case RoomSceneEffect.OrRoomFlags:
                _progress.Merge(Room.Address, (byte)value);
                _presentationRefreshNpcs = true;
                break;
            case RoomSceneEffect.SetStoryFlag:
                _presentationRefreshNpcs |= _storyFlags.Add((byte)value);
                break;
            case RoomSceneEffect.GrantEquipment:
                Inventory.Grant((InventoryItem)(value >> 8), (byte)value);
                break;
            case RoomSceneEffect.FadeStageToWhite:
                (_stageFadeAge, _stageFadeDuration) = (0, value);
                break;
            case RoomSceneEffect.PlacePlayer:
                Position = new((ushort)(value & 0xff00), (ushort)((value & 255) << 8));
                break;
            case RoomSceneEffect.FacePlayer:
                Facing = (byte)value;
                break;
            case RoomSceneEffect.StartBackgroundPalette:
                if (_presentation is not { PaletteFrames.Length: > 0 })
                    throw new InvalidDataException("No imported room palette animation.");
                StagePaletteFrame = 0;
                _animateStagePalette = true;
                break;
            case RoomSceneEffect.ReloadBackgroundAnimation:
                _backgroundAnimationReloadAt = Frame + value;
                break;
            case RoomSceneEffect.StartFieldTextbox:
                _advanceFieldBackdrop = value != HoldCurrentFieldStage;
                if (_advanceFieldBackdrop)
                {
                    StartBackdrop(_presentation!, value);
                    StageUsesLiveStatusBar = false;
                }
                _fieldTextboxAge = 0;
                break;
            case RoomSceneEffect.SetStagePose:
                if (_presentation is null || value >= _presentation.Beats.Length)
                    throw new InvalidDataException("Unknown room performance pose.");
                (_stageBeat, _stageAge, _animateStageBetweenBeats) = (value, 0, false);
                break;
            case RoomSceneEffect.ContinueStageAnimation:
                _animateStageBetweenBeats = _stageBeat >= 0;
                break;
            case RoomSceneEffect.LaunchLightning:
                if (_presentation is null || value >= _presentation.Strikes.Length || _lightningArtwork is null)
                    throw new InvalidDataException("Invalid scripted lightning effect.");
                _strikes.Add(new(_lightningArtwork, _presentation.Strikes[value]));
                break;
            default:
                throw new InvalidDataException("Unsupported room performance effect.");
        }
    }

    private void AdvanceStageSound()
    {
        if (_nextStageSound >= _stageSounds.Length)
            return;
        while (_nextStageSound < _stageSounds.Length && _stageSounds[_nextStageSound].Age == _soundAge)
            Audio.Submit(_stageSounds[_nextStageSound++].Command);
        _soundAge++;
    }

    private bool AdvancePresentation(RoomPresentation presentation, byte index)
    {
        if (index == 0)
        {
            var panorama = _panorama ??= new(presentation);
            var complete = panorama.Advance(_presentationConfirm);
            Audio.Submit(panorama.SoundCue);
            if (!complete)
                return false;
            // Keep the room fade independent of the script's actor and sound clock.
            _panoramaReturnFrame = Frame;
            _panorama = null;
            return true;
        }
        var beat = index - 1;
        if (beat >= presentation.Beats.Length)
            return AdvanceBackdrop(presentation, beat - presentation.Beats.Length);
        StageUsesLiveStatusBar = false;
        _animateStageBetweenBeats = false;
        if (_stageBeat != beat)
            (_stageBeat, _stageAge) = (beat, 0);
        else if (_stageAge + 1 < presentation.Beats[beat].Duration)
            _stageAge++;
        else
            return true;
        foreach (var cue in presentation.Beats[beat].Sounds)
            if (cue.Age == _stageAge)
                Audio.Submit(cue.Command);
        return false;
    }

    private void StartBackdrop(RoomPresentation presentation, int index)
    {
        if (index >= _backdrops.Count)
            throw new InvalidDataException("Unknown staged background.");
        (_backdropIndex, _backdropAge) = (index, 0);
        (_stageBeat, _stageAge) = (presentation.BackdropActors[index], 0);
        _stageFadeDuration = 0;
        _animateStageBetweenBeats = false;
    }

    private bool AdvanceBackdrop(RoomPresentation presentation, int index)
    {
        if (_backdropIndex != index)
            StartBackdrop(presentation, index);
        else if (_backdropAge + 1 < _backdrops[index].Duration)
            _stageAge = ++_backdropAge;
        else
            return true;
        return false;
    }
}
