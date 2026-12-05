namespace Oracle.Core;

/// <summary>Ordinary NPCs admitted for one logical room visit.</summary>
internal sealed class RoomNpcVisit
{
    private NpcDialogue? _talk;
    private readonly Dictionary<LayoutAddress, byte> _savedCues = [];
    private LayoutAddress _room;
    private bool _retainCues;
    internal IReadOnlyList<NpcDialogue> Npcs { get; private set; } = [];
    internal ushort? TextId => Text is null ? null : _talk?.CurrentTextId;
    internal NativeTextbox? Text => _talk?.Box?.IsOpen == true ? _talk.Box : null;
    internal bool HoldsControl => _talk?.HoldsControl == true;
    internal byte Cues { get; private set; }
    internal int Age { get; private set; }
    private byte _castCue;
    private int _castCueAt;
    private IReadOnlyList<RoomCastSound>? _castSounds;
    private int _nextCastSound;

    internal void PublishCastCue(byte cue, IReadOnlyList<RoomCastSound>? sounds, RoomAudio audio)
    {
        (_castCue, _castCueAt, _castSounds, _nextCastSound) = (cue, Age, sounds, 0);
        SubmitCastSounds(audio);
    }

    private void SubmitCastSounds(RoomAudio audio)
    {
        while (_castSounds is { } sounds && _nextCastSound < sounds.Count &&
            sounds[_nextCastSound].Update == Age - _castCueAt)
            audio.Submit(sounds[_nextCastSound++].Command);
    }

    internal int? CastCueAge(byte cue) => cue != 0 && cue == _castCue ? Age - _castCueAt : null;

    internal void Enter(LayoutAddress address, IEnumerable<NpcDialogue>? npcs, Func<byte, bool>? hasFlag, bool retainCues = false)
    {
        if (HoldsControl)
            throw new InvalidOperationException("Cannot replace the room during ordinary dialogue.");
        if (_retainCues)
            _savedCues[_room] = Cues;
        _talk = null;
        (_room, _retainCues) = (address, retainCues);
        Age = 0;
        _castCue = 0;
        _castSounds = null;
        Cues = retainCues ? _savedCues.GetValueOrDefault(address) : (byte)0;
        Npcs = npcs?.Where(npc => npc.Placement.IsPresent(address, hasFlag)).ToArray() ?? [];
    }

    internal byte Tick(WalkingPosition position, RoomAudio audio)
    {
        Age++;
        SubmitCastSounds(audio);
        if (_talk is not { } talk)
            return 0;
        talk.TickConversation(position);
        Cues |= talk.Cues;
        if (!talk.HoldsControl)
            _talk = null;
        var flags = talk.PendingRoomFlags;
        talk.PendingRoomFlags = 0;
        return flags;
    }

    internal bool TryTalk(LayoutAddress address, WalkingPosition position, byte facing, bool pressed)
    {
        if (!pressed || HoldsControl)
            return false;
        foreach (var npc in Npcs)
            if (npc.TryOpen(address.Group, address.Index, canTalk: true, position, facing, aPressed: true, visitCues: Cues))
            {
                _talk = npc;
                return true;
            }
        return false;
    }

    internal void Attach(NpcDialogue npc) => Npcs = [.. Npcs, npc];

    internal void Detach(NpcDialogue npc) => Npcs = Npcs.Where(other => other != npc).ToArray();

    internal void Detach(byte x, byte y)
        => Npcs = Npcs.Where(npc => npc.Placement.X != x || npc.Placement.Y != y).ToArray();

    internal WalkingPosition Separate(WalkingPosition position)
    {
        foreach (var npc in Npcs)
            if (npc.Placement.VisibleUpdates == 0 || Age < npc.Placement.VisibleUpdates)
                position = npc.Separate(position);
        return position;
    }
}
