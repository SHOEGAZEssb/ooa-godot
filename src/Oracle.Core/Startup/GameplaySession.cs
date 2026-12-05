namespace Oracle.Core;

/// <summary>One selected save slot and the room simulation that can write back to it.</summary>
public sealed class GameplaySession
{
    private readonly StartupSaveDirectory _files;
    private LogicalRoomWalk? _room;
    private byte[] _slotSnapshot;
    private bool _retired;

    internal GameplaySession(StartupSaveDirectory files, int slot, StartupFile profile,
        GameplayProgress? resume, byte[] slotSnapshot)
    {
        (_files, Slot, Profile, Resume, _slotSnapshot) = (files, slot, profile, resume, slotSnapshot);
    }

    /// <summary>The game that owns the selected save directory and room.</summary>
    public Game Game => _files.Game;
    /// <summary>The zero-based slot selected at launch.</summary>
    public int Slot { get; }
    /// <summary>The launched profile, including its name and message speed.</summary>
    public StartupFile Profile { get; }
    /// <summary>The checkpoint selected at launch, or null for a new file.</summary>
    public GameplayProgress? Resume { get; }

    /// <summary>The audio state shared by the opening presentation and this run.</summary>
    public RoomAudio Audio { get; } = new();

    /// <summary>Bind the only simulation for this run and restore its selected checkpoint, if any.</summary>
    public void BindRoom(LogicalRoomWalk room)
    {
        if (_retired || _room is not null)
            throw new InvalidOperationException("This gameplay session cannot take another room simulation.");
        room.ClaimSession(Game, Resume, Audio);
        _room = room;
    }

    /// <summary>Save the active simulation to the unchanged slot that launched it.</summary>
    public void Save()
    {
        if (_room is not { } room || _retired)
            throw new InvalidOperationException("There is no running game to save.");
        _slotSnapshot = _files.SaveOwnedProgress(Slot, Profile, room.CaptureProgress(), _slotSnapshot);
    }

    /// <summary>Release this run without allowing later writes or rebinding.</summary>
    public void Retire()
    {
        _retired = true;
        _room = null;
    }
}
