namespace Oracle.Core;

/// <summary>A room script's one-shot effect at the original interaction position.</summary>
public readonly record struct RoomRewardCue(RoomSceneEffect Effect, ushort Value, byte Y, byte X);

/// <summary>Runs a room visit's imported reward scripts in native object order.</summary>
public sealed class RoomRewardScripts(DungeonScriptCatalog catalog, IEnumerable<RoomObjectRecord> objects,
    RoomTileState tiles, MetatileProperties metatiles)
{
    private readonly DungeonScriptActor[] _actors = catalog.Admit(objects).ToArray();
    private readonly List<RoomRewardCue> _cues = [];

    public IReadOnlyList<DungeonScriptActor> Actors => _actors;

    /// <summary>Apply tile writes to this visit and report its remaining one-shot effects.</summary>
    public IReadOnlyList<RoomRewardCue> Tick(int? enemyCount, byte roomFlags, bool roomReady = true, bool scriptPaused = false)
    {
        _cues.Clear();
        foreach (var actor in _actors)
        {
            foreach (var output in actor.Tick(enemyCount, roomFlags, roomReady, scriptPaused))
            {
                if (output.Effect == RoomSceneEffect.SetTile)
                {
                    var metatile = (byte)output.Value;
                    tiles.Replace(actor.Tile, metatile, metatiles.CollisionFor(metatile));
                }
                else
                    _cues.Add(new(output.Effect, output.Value, actor.Y, actor.X));
            }
        }
        return _cues;
    }
}
