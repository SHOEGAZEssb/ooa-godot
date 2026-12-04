namespace Oracle.Core;

/// <summary>One audio command path for room music, gameplay actions, and native scene scripts.</summary>
public sealed class RoomAudio
{
    /// <summary>Release all effect voices without stopping the music.</summary>
    public const byte StopEffectsCommand = 0xf1;

    private RoomMusicCatalog? _catalog;
    private LayoutAddress? _room;
    private OpeningMusic? _opening;
    private readonly List<byte> _effects = [];

    public byte Music { get; private set; }
    public byte MusicVolume { get; private set; } = 3;
    public int MusicRevision { get; private set; }
    public IReadOnlyList<byte> Effects => _effects;

    internal void Enable(RoomMusicCatalog catalog, LayoutAddress room, OpeningMusic? opening = null)
    {
        _catalog = catalog;
        _opening = opening;
        _room = null;
        EnterRoom(room);
    }

    internal void EnterRoom(LayoutAddress room)
    {
        if (_catalog is null || _room == room)
            return;
        _room = room;
        SetMusicVolume(3);
        if (_opening is not { } opening)
            SetMusic(_catalog.ForRoom(room));
        else
            opening.Enter(room);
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
        else
            opening.Tick(this, x);
    }

    internal void SetMusicVolume(byte volume) => MusicVolume = volume;

    internal void BeginUpdate() => _effects.Clear();

    public void Submit(byte command)
    {
        if (command == 0)
            return;
        if (command < NativeSoundClip.FirstEffect)
            SetMusic(command);
        else if (command == StopEffectsCommand)
            _effects.Add(command);
        else if (command < 0xf0 && _effects.LastIndexOf(command) <= _effects.LastIndexOf(StopEffectsCommand))
            _effects.Add(command);
    }

    /// <summary>Silence the current score without cutting an effect short.</summary>
    public void StopMusic() => SetMusic(0);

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
