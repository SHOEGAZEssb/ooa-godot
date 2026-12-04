namespace Oracle.Core;

/// <summary>Source-backed block detector and stair tile script data.</summary>
public readonly record struct BlockStairRule(byte Room, byte Block, byte Stair, byte RevealedTile)
{
    internal WalkingPosition Center => new((ushort)(((Stair & 15) * 16 + 8) << 8), (ushort)(((Stair >> 4) * 16 + 8) << 8));
}

public readonly record struct BlockStairAdmission(BlockStairRule Rule, DungeonScriptActor Script, FloorBlockTriggerBinding Trigger);

/// <summary>Adapt a legacy floor host to the shared interpreter and the native pseudo-enemy trigger.</summary>
public sealed class BlockStairReveal
{
    private readonly DungeonScriptActor _actor;
    private readonly FloorBlockTrigger _trigger;
    private readonly RoomRewardScripts _script;
    private readonly RoomTileState _tiles;
    private byte _flags;
    public bool Restored { get; }

    internal BlockStairReveal(RoomTileState tiles, FloorBlockSet blocks, BlockStairAdmission puzzle, byte roomFlags = 0)
    {
        var (rule, actor, binding) = puzzle;
        if (actor.Tile != rule.Stair || binding.Placement.Tile != rule.Block ||
            binding.Target != FloorBlockTriggerTarget.RoomScript)
            throw new InvalidDataException("The trigger and script do not describe the same native stair puzzle.");
        (_tiles, Rule, _actor, _flags) = (tiles, rule, actor, roomFlags);
        _trigger = new(binding, blocks, tiles);
        _script = new([actor], tiles, tile => tile == rule.RevealedTile
            ? (byte)0 : throw new InvalidDataException("The stair script wrote an unexpected metatile."));
        Restored = Solved;
        _script.Restore(_flags);
    }

    public BlockStairRule Rule { get; }
    public bool Solved => _actor.PersistentTile(_flags) == Rule.RevealedTile;
    internal byte RoomFlags => _flags;
    public bool Visible => _script.PersistentTileVisible(_flags);
    public int? PuffFrame => _script.Puffs.Select(puff => (int?)puff.Frame).FirstOrDefault();
    public byte EnemyCount => _trigger.EnemyCount;
    public WalkingPosition Position => Rule.Center;
    public byte SourceTile(byte original) => _tiles.MetatileOr(Rule.Block, original);

    public void Tick(int realEnemyCount = 0)
    {
        _trigger.Tick(realEnemyCount);
        _script.Tick(realEnemyCount + _trigger.EnemyCount, _flags);
        _flags |= _script.FlagsSetThisTick;
    }
}
