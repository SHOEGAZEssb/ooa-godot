namespace Oracle.Core;

/// <summary>Ordinary stationary NPCs admitted for one logical room visit.</summary>
internal sealed class RoomNpcVisit
{
    private NpcDialogue? _talk;
    internal IReadOnlyList<NpcDialogue> Npcs { get; private set; } = [];
    internal ushort? TextId => Text is null ? null : _talk?.CurrentTextId;
    internal NativeTextbox? Text => _talk?.Box?.IsOpen == true ? _talk.Box : null;
    internal int Age { get; private set; }

    internal void Enter(LayoutAddress address, IEnumerable<NpcDialogue>? npcs, Func<byte, bool>? hasFlag)
    {
        if (_talk?.Box?.IsOpen == true)
            throw new InvalidOperationException("Cannot replace the room during ordinary dialogue.");
        _talk = null;
        Age = 0;
        Npcs = npcs?.Where(npc => npc.Placement.IsPresent(address, hasFlag)).ToArray() ?? [];
    }

    internal void Tick(WalkingPosition position)
    {
        Age++;
        _talk?.CompleteConversation(position);
    }

    internal bool TryTalk(LayoutAddress address, WalkingPosition position, byte facing, bool pressed)
    {
        if (!pressed || Text is not null)
            return false;
        foreach (var npc in Npcs)
            if (npc.TryOpen(address.Group, address.Index, canTalk: true, position, facing, aPressed: true))
            {
                _talk = npc;
                return true;
            }
        return false;
    }

    internal void Detach(byte x, byte y)
        => Npcs = Npcs.Where(npc => npc.Placement.X != x || npc.Placement.Y != y).ToArray();

    internal WalkingPosition Separate(WalkingPosition position)
    {
        foreach (var npc in Npcs)
            if (npc.Placement.VisibleUpdates == 0 || Age < npc.Placement.VisibleUpdates)
                position = npc.Placement.Separate(position);
        return position;
    }
}
