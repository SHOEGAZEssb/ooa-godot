namespace Oracle.Core;

/// <summary>A room script's one-shot effect at the original interaction position.</summary>
public readonly record struct RoomRewardCue(RoomSceneEffect Effect, ushort Value, byte Y, byte X);
public readonly record struct RoomPuff(byte Y, byte X, int Frame);

/// <summary>Runs a room visit's imported reward scripts in native object order.</summary>
public sealed class RoomRewardScripts
{
    private readonly RoomTileState _tiles;
    private readonly Func<byte, byte> _collisionFor;
    private readonly DungeonScriptActor[] _actors;
    private PressureSwitch[]? _buttons;

    public RoomRewardScripts(DungeonScriptCatalog catalog, IEnumerable<RoomObjectRecord> objects,
        RoomTileState tiles, MetatileProperties metatiles, byte dungeon = 0xff)
        : this(catalog, objects.ToArray(), tiles, metatiles, dungeon) { }

    private RoomRewardScripts(DungeonScriptCatalog catalog, RoomObjectRecord[] objects,
        RoomTileState tiles, MetatileProperties metatiles, byte dungeon)
        : this(catalog.Admit(objects, dungeon), tiles, metatiles.CollisionFor)
    {
        if (_actors.Any(actor => actor.ReadsRoomTriggers) || objects.Any(record => record is
            { Kind: RoomObjectKind.PositionedInteraction, Id: 0x1e, Subtype: >= 4 and <= 7 }))
            _buttons = PressureSwitch.AdmitLatching(tiles, objects);
    }

    internal RoomRewardScripts(IEnumerable<DungeonScriptActor> actors, RoomTileState tiles, Func<byte, byte> collisionFor)
        => (_actors, _tiles, _collisionFor) = (actors.ToArray(), tiles, collisionFor);
    private readonly List<RoomRewardCue> _cues = [];
    private readonly List<(byte Y, byte X, int Begins)> _puffs = [];
    private int _tick;

    public static RoomRewardScripts? AdmitTriggerRewards(DungeonScriptCatalog catalog, IEnumerable<RoomObjectRecord> objects,
        RoomTileState tiles, MetatileProperties metatiles, byte dungeon)
    {
        var records = objects.ToArray();
        var actors = catalog.Admit(records, dungeon).Where(actor => actor.ReadsRoomTriggers).ToArray();
        return actors.Length == 0 ? null : new(actors, tiles, metatiles.CollisionFor)
        {
            _buttons = PressureSwitch.AdmitLatching(tiles, records),
        };
    }

    public IReadOnlyList<DungeonScriptActor> Actors => _actors;
    public IReadOnlyList<PressureSwitch> Buttons => _buttons ?? [];
    public IEnumerable<byte> RevealedChestTiles => _actors.Where(actor => actor.Complete &&
        _tiles.ChangedTiles.GetValueOrDefault(actor.Tile) == TreasureChest.ClosedMetatile).Select(actor => actor.Tile);
    public bool HasRevealedChest => RevealedChestTiles.Any();
    public byte FlagsSetThisTick { get; private set; }
    public byte? ActiveTriggers => _buttons?.Aggregate((byte)0, (mask, button) => (byte)(mask | button.Trigger));

    /// <summary>Observe floor parts after the room interactions have read the preceding trigger byte.</summary>
    public void ObserveFloorButtons(WalkingPosition position, bool grounded)
    {
        if (_buttons is null)
            return;
        foreach (var button in _buttons)
            button.Observe(position, radiusY: 6, radiusX: 6, grounded);
    }

    internal bool PersistentTileVisible(byte flags)
        => _actors.Any(actor => actor.PersistentTile(flags) is { } tile &&
            _tiles.ChangedTiles.TryGetValue(actor.Tile, out var current) && current == tile);

    internal byte? PersistentTileAt(byte index, byte flags)
    {
        foreach (var actor in _actors)
            if (actor.Tile == index && actor.PersistentTile(flags) is { } tile &&
                _tiles.ChangedTiles.TryGetValue(index, out var current) && current == tile)
                return tile;
        return null;
    }

    public IEnumerable<RoomPuff> Puffs
    {
        get
        {
            foreach (var puff in _puffs)
                if (RoomRevealPuff.FrameAt(_tick - puff.Begins) is { } frame)
                    yield return new(puff.Y, puff.X, frame);
        }
    }

    /// <summary>Reapply persistent room edits without replaying presentation effects.</summary>
    internal void Restore(byte flags)
    {
        foreach (var actor in _actors)
            if (actor.PersistentTile(flags) is { } metatile)
                _tiles.Replace(actor.Tile, metatile, _collisionFor(metatile));
    }

    /// <summary>Apply tile writes to this visit and report its remaining one-shot effects.</summary>
    public IReadOnlyList<RoomRewardCue> Tick(int? enemyCount, byte roomFlags, bool roomReady = true, bool scriptPaused = false)
    {
        _cues.Clear();
        FlagsSetThisTick = 0;
        _tick++;
        _puffs.RemoveAll(puff => _tick - puff.Begins >= RoomRevealPuff.Duration);
        foreach (var actor in _actors)
        {
            foreach (var output in actor.Tick(enemyCount, (byte)(roomFlags | FlagsSetThisTick), roomReady, scriptPaused, ActiveTriggers))
            {
                if (output.Effect == RoomSceneEffect.SetTile)
                {
                    var metatile = (byte)output.Value;
                    _tiles.Replace(actor.Tile, metatile, _collisionFor(metatile));
                }
                else if (output.Effect == RoomSceneEffect.OrRoomFlags)
                    FlagsSetThisTick |= (byte)output.Value;
                else
                {
                    if (output.Effect == RoomSceneEffect.SpawnPuff)
                        _puffs.Add((actor.Y, actor.X, _tick + 1));
                    _cues.Add(new(output.Effect, output.Value, actor.Y, actor.X));
                }
            }
        }
        return _cues;
    }
}
