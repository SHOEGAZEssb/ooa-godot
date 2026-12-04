namespace Oracle.Core;

/// <summary>One audio command path for room music, gameplay actions, and native scene scripts.</summary>
public sealed class RoomAudio
{
    private RoomMusicCatalog? _catalog;
    private LayoutAddress? _room;
    private readonly List<byte> _effects = [];

    public byte Music { get; private set; }
    public int MusicRevision { get; private set; }
    public IReadOnlyList<byte> Effects => _effects;

    internal void Enable(RoomMusicCatalog catalog, LayoutAddress room)
    {
        _catalog = catalog;
        _room = null;
        EnterRoom(room);
    }

    internal void EnterRoom(LayoutAddress room)
    {
        if (_catalog is null || _room == room)
            return;
        _room = room;
        SetMusic(_catalog.ForRoom(room));
    }

    internal void BeginUpdate() => _effects.Clear();

    public void Submit(byte command)
    {
        if (command == 0)
            return;
        if (command < NativeSoundClip.FirstEffect)
            SetMusic(command);
        else if (command < 0xf0 && !_effects.Contains(command))
            _effects.Add(command);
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
