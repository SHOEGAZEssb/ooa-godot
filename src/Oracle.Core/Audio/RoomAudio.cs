namespace Oracle.Core;

/// <summary>One audio command path for room music, gameplay actions, and native scene scripts.</summary>
public sealed class RoomAudio
{
    /// <summary>Silence the score without stopping an effect.</summary>
    public const byte StopMusicCommand = 0xf0;

    /// <summary>Release all effect voices without stopping the music.</summary>
    public const byte StopEffectsCommand = 0xf1;

    private const byte FastFadeOut = 0xfa;
    private const byte MediumFadeOut = 0xfb;
    private const int NoFade = -1;
    private int _fadeAge = NoFade;
    private int _fadeStep;

    private RoomMusicCatalog? _catalog;
    private LayoutAddress? _room;
    private OpeningMusic? _opening;
    private int _arrivalMusicDelay;
    private readonly List<byte> _effects = [];

    public byte Music { get; private set; }
    public byte MusicVolume { get; private set; } = 3;
    /// <summary>Master amplitude, one of the eight native levels independent of room music volume.</summary>
    public byte MasterLevel { get; private set; } = 7;

    public int MusicRevision { get; private set; }
    public IReadOnlyList<byte> Effects => _effects;

    internal void Enable(RoomMusicCatalog catalog, LayoutAddress room, OpeningMusic? opening = null)
    {
        _catalog = catalog;
        _opening = opening;
        _room = null;
        // The first room may take over a score already playing in the prologue.
        var existingVolume = MusicVolume;
        EnterRoom(room);
        if (opening is not null && Music != 0)
            SetMusicVolume(existingVolume);
    }

    internal void EnterRoom(LayoutAddress room, byte arrivalMusicDelay = 0)
    {
        if (_catalog is null || _room == room)
            return;
        _room = room;
        _arrivalMusicDelay = _opening is null ? 0 : arrivalMusicDelay;
        if (_arrivalMusicDelay == 0)
            SetMusicVolume(3);
        if (_opening is not { } opening)
            SetMusic(_catalog.ForRoom(room));
        else
            opening.Enter(room);
    }

    internal void ApplyOpeningScrollMusic(RoomScrollMusicCue cue)
    {
        if (_opening is not { } opening)
            return;
        // The destination is initializing while the source is still visible.
        opening.Leave();
        if (cue.Track != 0 && cue.Track != Music)
            Submit(cue.Track);
        SetMusicVolume(cue.Volume);
    }

    internal void AdvanceOpening(int x, bool complete)
    {
        if (_opening is not { } opening)
            return;
        if (complete)
        {
            _opening = null;
            SetMusicVolume(3);
            if (_catalog is { } catalog && _room is { } room)
                SetMusic(catalog.ForRoom(room));
        }
        else if (_arrivalMusicDelay > 0)
            _arrivalMusicDelay--;
        else
            opening.Tick(this, x);
    }

    internal void SetMusicVolume(byte volume) => MusicVolume = volume;

    internal void BeginUpdate()
    {
        _effects.Clear();
        if (_fadeAge == NoFade)
            return;
        _fadeAge++;
        // NR50 receives the old level on the update in which the driver drops it.
        if (MasterLevel > 0 && (_fadeAge + 1) % _fadeStep == 0)
            MasterLevel--;
        else if (_fadeAge == _fadeStep * 8 - 2)
        {
            _fadeAge = NoFade;
            SetMusic(0);
            _effects.Add(StopEffectsCommand);
        }
    }

    internal static bool Supports(byte command) =>
        command is > 0 and < 0xf0 or StopMusicCommand or StopEffectsCommand or FastFadeOut or MediumFadeOut;

    public void Submit(byte command)
    {
        if (ApplyCommand(command) is not { } effect)
            return;
        if (effect == StopEffectsCommand || _effects.LastIndexOf(effect) <= _effects.LastIndexOf(StopEffectsCommand))
            _effects.Add(effect);
    }

    /// <summary>Apply a command and return an effect for immediate playback instead of queuing it.</summary>
    public byte? ApplyCommand(byte command)
    {
        if (command == 0)
            return null;
        if (command < NativeSoundClip.FirstEffect)
        {
            ResetFade();
            SetMusic(command);
        }
        else if (command == StopMusicCommand)
            StopMusic();
        else if (command is FastFadeOut or MediumFadeOut)
        {
            MasterLevel = 7;
            _fadeAge = 0;
            _fadeStep = command == FastFadeOut ? 8 : 16;
        }
        else if (command == StopEffectsCommand)
            return command;
        else if (command < 0xf0)
        {
            // Ordinary commands restore NR50 even if a channel rejects the effect.
            ResetFade();
            return command;
        }
        return null;
    }

    /// <summary>Silence the current score without cutting an effect short.</summary>
    public void StopMusic()
    {
        ResetFade();
        SetMusic(0);
    }

    private void ResetFade()
    {
        _fadeAge = NoFade;
        MasterLevel = 7;
    }

    internal void Sound(GameplaySound sound) => Submit((byte)sound);

    private void SetMusic(byte track)
    {
        if (track == Music)
            return;
        Music = track;
        MusicRevision++;
    }
}

/// <summary>Native commands used by the shared gameplay controllers.</summary>
internal enum GameplaySound : byte
{
    GetTreasure = 0x4c,
    SwordCharged = 0x4f,
    Throw = 0x51,
    ObjectLand = 0x52,
    Jump = 0x53,
    SwordSpin = 0x6b,
    OpenChest = 0x6c,
    Explosion = 0x6f,
    MoveBlock = 0x71,
    LightTorch = 0x72,
    SwordSlash = 0x74,
    Splash = 0x87,
    PickUp = 0x9c,
    Land = 0xa3,
}
