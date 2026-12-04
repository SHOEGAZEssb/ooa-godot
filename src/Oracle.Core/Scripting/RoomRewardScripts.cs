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
    private readonly MetatileProperties? _metatiles;
    private RoomTerrain? _terrain;
    public RoomRewardScripts(DungeonScriptCatalog catalog, IEnumerable<RoomObjectRecord> objects,
        RoomTileState tiles, MetatileProperties metatiles, byte dungeon = 0xff)
        : this(catalog.Admit(objects, dungeon), tiles, metatiles.CollisionFor) => _metatiles = metatiles;

    internal RoomRewardScripts(IEnumerable<DungeonScriptActor> actors, RoomTileState tiles, Func<byte, byte> collisionFor)
        => (_actors, _tiles, _collisionFor) = (actors.ToArray(), tiles, collisionFor);
    private readonly List<RoomRewardCue> _cues = [];
    private readonly List<(byte Y, byte X, int Begins)> _puffs = [];
    private int _tick;

    public static RoomRewardScripts? AdmitTriggerRewards(DungeonScriptCatalog catalog, IEnumerable<RoomObjectRecord> objects,
        RoomTileState tiles, MetatileProperties metatiles, byte dungeon)
    {
        var actors = catalog.Admit(objects, dungeon).Where(actor => actor.ReadsRoomTriggers).ToArray();
        return actors.Length == 0 ? null : new(actors, tiles, metatiles.CollisionFor);
    }

    public IReadOnlyList<DungeonScriptActor> Actors => _actors;
    public IEnumerable<byte> RevealedChestTiles => _actors.Where(actor => actor.Complete &&
        _tiles.ChangedTiles.GetValueOrDefault(actor.Tile) == TreasureChest.ClosedMetatile).Select(actor => actor.Tile);
    public bool HasRevealedChest => RevealedChestTiles.Any();
    public byte FlagsSetThisTick { get; private set; }
    public bool ControlsLocked { get; private set; }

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
    internal void Restore(byte flags, RoomTerrain? terrain = null)
    {
        _terrain = terrain;
        foreach (var actor in _actors)
            if (actor.PersistentTile(flags) is { } metatile)
                SetTile(actor.Tile, metatile);
    }

    private void SetTile(byte cell, byte metatile)
    {
        var collision = _collisionFor(metatile);
        if (_terrain is { } terrain && _metatiles is { } profiles)
            _tiles.ReplaceTerrain(terrain, cell, metatile, collision, (LinkTerrain)profiles.TerrainFor(metatile));
        else
            _tiles.Replace(cell, metatile, collision);
    }

    /// <summary>Apply tile writes to this visit and report its remaining one-shot effects.</summary>
    public IReadOnlyList<RoomRewardCue> Tick(int? enemyCount, byte roomFlags, bool roomReady = true, bool scriptPaused = false, byte? activeTriggers = null, int? litTorches = null,
        SwordTerrainHit? terrainHit = null, bool swordSpinning = false)
    {
        _cues.Clear();
        FlagsSetThisTick = 0;
        _tick++;
        _puffs.RemoveAll(puff => _tick - puff.Begins >= RoomRevealPuff.Duration);
        foreach (var actor in _actors)
        {
            foreach (var output in actor.Tick(enemyCount, (byte)(roomFlags | FlagsSetThisTick), roomReady, scriptPaused, activeTriggers, litTorches, terrainHit, swordSpinning))
            {
                if (output.Effect == RoomSceneEffect.SetTile)
                {
                    var metatile = (byte)output.Value;
                    SetTile(actor.Tile, metatile);
                }
                else if (output.Effect == RoomSceneEffect.OrRoomFlags)
                    FlagsSetThisTick |= (byte)output.Value;
                else if (output.Effect == RoomSceneEffect.SetControlLock)
                    ControlsLocked = output.Value != 0;
                else
                {
                    if (output.Effect == RoomSceneEffect.SpawnPuff)
                        _puffs.Add((actor.Y, actor.X, _tick + (output.Value == 0 ? 1 : 0)));
                    _cues.Add(new(output.Effect, output.Value, actor.Y, actor.X));
                }
            }
        }
        return _cues;
    }
}
