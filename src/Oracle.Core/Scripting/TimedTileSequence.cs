namespace Oracle.Core;

/// <summary>A native tile publication, optionally using an interleaved image without changing solidity.</summary>
public readonly record struct TimedTileChange(byte Tile, byte Replacement, byte Collision, byte? InterleaveTile, byte Alignment);

public sealed record TimedTileStage(byte Wait, TimedTileChange[] Tiles, WalkingPosition[] Puffs);

/// <summary>Source-backed tile and effect stages for one room interaction.</summary>
public sealed record TimedTileRecipe(byte Group, byte Room, byte CompletionFlag, TimedTileStage[] Stages, byte ShakeUpdates = 0);

/// <summary>Advance visual stages separately from logical metatiles and collision.</summary>
public sealed class TimedTileSequence(TimedTileRecipe recipe, RoomTileState tiles)
{
    private int _wait;
    public TimedTileRecipe Recipe { get; } = recipe;
    public int Stage { get; private set; } = -1;
    public int Age { get; private set; } = -1;
    public bool Complete => Stage == Recipe.Stages.Length - 1;
    public int? PuffFrame => RoomRevealPuff.FrameAt(Age);
    public IReadOnlyList<WalkingPosition> Puffs => Stage >= 0 && PuffFrame is not null ? Recipe.Stages[Stage].Puffs : [];

    public void Tick()
    {
        Age++;
        if (Complete || --_wait > 0)
            return;
        var stage = Recipe.Stages[++Stage];
        _wait = stage.Wait;
        Age = 0;
        Publish(stage);
    }

    /// <summary>A completed visit reloads only the final logical state, not the effects.</summary>
    public static TimedTileSequence RestoreCompleted(TimedTileRecipe recipe, RoomTileState tiles)
    {
        var sequence = new TimedTileSequence(recipe, tiles)
        {
            Stage = recipe.Stages.Length - 1,
            Age = RoomRevealPuff.Duration,
        };
        foreach (var stage in recipe.Stages)
            sequence.Publish(stage);
        return sequence;
    }

    private void Publish(TimedTileStage stage)
    {
        foreach (var tile in stage.Tiles)
            if (tile.InterleaveTile is null)
                tiles.Replace(tile.Tile, tile.Replacement, tile.Collision);
    }
}
