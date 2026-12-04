namespace Oracle.Core;

/// <summary>Session room flags and one-shot chest state, keyed by native logical room address.</summary>
internal sealed class RoomProgress
{
    private readonly Dictionary<LayoutAddress, State> _rooms = [];

    // Multiple native room interactions use bit $20; only the chest's own opening restores its open tile.
    private readonly record struct State(byte Flags, bool ChestOpened);
    internal byte ChestFlags(LayoutAddress room) => _rooms.GetValueOrDefault(room).ChestOpened ? GroundTreasure.ItemObtained : (byte)0;
    internal byte FlagsAt(LayoutAddress room) => (byte)(_rooms.GetValueOrDefault(room).Flags | ChestFlags(room));

    internal void Merge(LayoutAddress room, byte flags)
    {
        if (flags == 0)
            return;
        var state = _rooms.GetValueOrDefault(room);
        _rooms[room] = state with { Flags = (byte)(state.Flags | flags) };
    }

    internal void ApplyLayoutSwap(RoomSceneEffect effect, ushort target)
    {
        var address = new LayoutAddress((byte)(target >> 8), (byte)target);
        var state = _rooms.GetValueOrDefault(address);
        var flags = effect switch
        {
            RoomSceneEffect.SetLayoutSwap => state.Flags | 1,
            RoomSceneEffect.ClearLayoutSwap => state.Flags & ~1,
            _ => throw new InvalidOperationException($"Unsupported layout effect {effect}."),
        };
        _rooms[address] = state with { Flags = (byte)flags };
    }

    internal void OpenedChest(LayoutAddress room)
        => _rooms[room] = _rooms.GetValueOrDefault(room) with { ChestOpened = true };

    internal RoomProgressState[] Snapshot() => _rooms.OrderBy(pair => pair.Key.Group).ThenBy(pair => pair.Key.Index)
        .Select(pair => new RoomProgressState(pair.Key, pair.Value.Flags, pair.Value.ChestOpened)).ToArray();

    internal void Restore(IEnumerable<RoomProgressState> rooms)
    {
        var states = new Dictionary<LayoutAddress, State>();
        foreach (var room in rooms)
            if (room.Address.Group >= 8 || !states.TryAdd(room.Address, new(room.Flags, room.ChestOpened)))
                throw new InvalidDataException("Invalid or duplicate saved room progress.");
        _rooms.Clear();
        foreach (var (address, state) in states)
            _rooms.Add(address, state);
    }

    internal TreasureChest AdmitChest(LayoutAddress room, RoomTileState tiles, ChestPlacement placement,
        Action<ChestPlacement> award, byte baseTile = 0)
    {
        var chest = new TreasureChest(tiles, placement, award, baseTile);
        if (_rooms.GetValueOrDefault(room).ChestOpened)
            chest.RestoreOpenTile();
        return chest;
    }

    internal IReadOnlyList<RoomRewardCue> TickRewards(LayoutAddress room, RoomRewardScripts scripts,
        int? enemyCount, byte? activeTriggers, int? litTorches = null,
        SwordTerrainHit? terrainHit = null, bool swordSpinning = false)
    {
        var cues = scripts.Tick(enemyCount, FlagsAt(room), activeTriggers: activeTriggers, litTorches: litTorches, terrainHit: terrainHit, swordSpinning: swordSpinning);
        Merge(room, scripts.FlagsSetThisTick);
        return cues;
    }
}

internal readonly record struct RoomProgressState(LayoutAddress Address, byte Flags, bool ChestOpened);
