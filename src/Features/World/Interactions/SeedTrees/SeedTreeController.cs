
namespace Oracles;

/// <summary>
/// ENEMY_SEEDS_ON_TREE ($5a). The invisible controller finds the room-owned
/// tree graphic, creates three seed parts in original offset order, and clears
/// its refill bit after any child reports collection.
/// </summary>
internal partial class SeedTreeController : TransitionOffsetNode2D
{
    private static readonly Vector2[] SeedOffsets =
    [
        new(0, -8),
        new(-8, 0),
        new(8, 0)
    ];

    private SeedTreeDatabase _database = null!;
    private SeedTreePlacementRecord _record;
    private OracleRuntimeState _runtime = null!;
    private bool _childCollected;
    private bool _noSatchelMessageClaimed;

    internal bool Finished { get; private set; }
    internal bool HasActiveSeeds { get; private set; }
    internal Vector2 TreeCenter { get; private set; }

    internal void Initialize(
        SeedTreeDatabase database,
        SeedTreePlacementRecord record,
        OracleRoomData room,
        OracleRuntimeState runtime,
        Vector2 placement = default)
    {
        AssetRoot = database.AssetRoot;
        _database = database;
        _record = record;
        _runtime = runtime;
        Visible = false;
        Vector2 center = placement;
        if (record.RequiredSeason < 0 && !database.TryFindTreeCenter(room, out center))
            return;
        TreeCenter = center;
        Position = center;
        HasActiveSeeds = database.IsRefilled(runtime, record.RefillIndex) &&
            (record.RequiredSeason < 0 || record.RequiredSeason == runtime.ReadField("wRoomStateModifier"));
        Finished = !HasActiveSeeds && record.RequiredSeason >= 0;
    }

    internal static IRoomEntity Create(SeedTreeDatabase database, SeedTreePlacementRecord record,
        RoomEntityManager owner, OracleRoomData room, Vector2 placement = default)
    {
        // both games allocate a counted ENEMY $5a and use plain enemyDelete after harvest.
        owner.RetainPlacementCount(0);
        var tree = new SeedTreeController { Name = $"SeedTree_{record.RefillIndex:x2}" };
        return new SeedTreeControllerRoomEntity(tree, record.SubId, (controller, slot) =>
        {
            // enemyStandardUpdate state zero draws var3d before the species
            // checks whether this tree is refilled or in season. The parent
            // has no graphics header, but still visits common initialization.
            owner.Random.Next();
            controller.Initialize(database, record, room, owner.RuntimeState, placement);
            if (!controller.HasActiveSeeds)
            {
                // in clean US Ages, an exhausted tree calls interactionDelete on the enemy's page.
                if (!controller.Finished) owner.ClearInteractionPage(slot);
                return;
            }

            var type = database.Type(record.SeedType);
            for (int index = 0; index < database.SeedCount; index++)
            {
                if (!owner.PartSlotAvailable)
                    throw new NotSupportedException($"{record.Source}: ENEMY $5a unchecked full-PART write for seed ${index:x2}.");
                var seed = new SeedOnTree
                {
                    Name = $"SeedOnTree_{index}",
                    ZIndex = ObjectDrawPriority.FixedLowPriorityZIndex
                };
                seed.Initialize(owner.RuntimeState, database, controller, type, controller.SeedPosition(index),
                    index, owner.Inventory, owner.OnSeedTreeMessageRequested, owner.IsTextActive, owner.OnSoundRequested);
                owner.AddEntity(new SeedOnTreeRoomEntity(seed));
            }
        });
    }

    internal Vector2 SeedPosition(int index)
    {
        if (!HasActiveSeeds || index < 0 || index >= SeedOffsets.Length)
            throw new ArgumentOutOfRangeException(nameof(index));
        return TreeCenter + SeedOffsets[index];
    }

    internal void UpdateFrame()
    {
        if (Finished)
            return;
        if (!_childCollected)
            return;
        _database.SetRefilled(_runtime, _record.RefillIndex, false);
        Finished = true;
    }

    internal void NotifyChildCollected() => _childCollected = true;

    internal bool TryClaimNoSatchelMessage()
    {
        if (_noSatchelMessageClaimed)
            return false;
        _noSatchelMessageClaimed = true;
        return true;
    }
}
