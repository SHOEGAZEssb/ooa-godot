namespace Oracle.Core;

/// <summary>The reserved moving floor-block actor and its original packed tile.</summary>
public readonly record struct MovingFloorBlock(int Source, WalkingPosition Position, byte? Metatile = null);

/// <summary>Native block metatiles and positions whose additional trigger has not been admitted.</summary>
public sealed record FloorBlockAdmission(IReadOnlyList<BlockPushRule> Rules, IReadOnlySet<int>? HeldTiles = null,
    FloorBlockTriggerBinding? Trigger = null, Func<int, (byte Tile, byte Collision)?>? OriginalFloor = null, Func<byte, bool>? IsWater = null);

/// <summary>One room visit's ordinary floor blocks. Movement and scripts can share this collection.</summary>
internal sealed class FloorBlockSet(RoomTileState room, RoomTerrain? terrain, IReadOnlyList<BlockPushRule> rules,
    IReadOnlySet<int>? heldTiles = null, Func<int, (byte Tile, byte Collision)?>? originalFloor = null,
    Func<byte, bool>? isWater = null, Action<WalkingPosition>? splash = null)
{
    private readonly PushBlock[] _blocks = rules.Select(rule => new PushBlock(rule, room, terrain, originalFloor, isWater, splash)).ToArray();

    public int? LockedBlock { get; set; }
    public bool SlotFree => Moving is null;
    public bool HasMovedFrom(int source) => _blocks.Any(block => block.Source == source && block.HasMoved);
    public bool SettledFrom(int source) => _blocks.Any(block => block.Source == source && block.Settled);
    public bool SingleMoved => _blocks.Length == 1 && _blocks[0].HasMoved;
    public bool SingleSettled => _blocks.Length == 1 && _blocks[0].Settled;
    public MovingFloorBlock? Moving
    {
        get
        {
            foreach (var block in _blocks)
                if (block.Sprite is { } position)
                    return new(block.Source, position, block.Metatile);
            return null;
        }
    }

    /// <summary>Advance the reserved actor once, after Link moves; at most one block can start a slide.</summary>
    public WalkingPosition Tick(WalkingPosition before, WalkingPosition moved, DPad input, byte angle, int facing, byte walls)
    {
        var active = _blocks.FirstOrDefault(block => block.Sprite is not null);
        foreach (var block in _blocks)
        {
            var mayPush = block.Source != LockedBlock && heldTiles?.Contains(block.Source) != true &&
                (active is null || block == active);
            moved = block.Tick(before, moved, mayPush ? input : DPad.None, mayPush ? angle : (byte)0xff, facing, walls);
            if (block.Sprite is not null)
                active = block;
        }
        return moved;
    }
}
