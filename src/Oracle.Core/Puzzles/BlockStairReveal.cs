namespace Oracle.Core;

/// <summary>Source-backed block detector and stair tile script data.</summary>
public readonly record struct BlockStairRule(byte Room, byte Block, byte Stair, byte RevealedTile, byte PuffWait)
{
    internal WalkingPosition Center => new((ushort)(((Stair & 15) * 16 + 8) << 8), (ushort)(((Stair >> 4) * 16 + 8) << 8));
}

public sealed record StairPuzzleSetup(BlockStairRule Stairs, PressureSwitchPlacement Switch, TriggerShutterPlacement[] Shutters);

/// <summary>Adapt a legacy floor host to the shared interpreter and the native pseudo-enemy trigger.</summary>
public sealed class BlockStairReveal
{
    private const byte SolvedFlag = 0x80;
    private readonly PushBlockTrigger _trigger = new();
    private readonly RoomRewardScripts _script;
    private readonly RoomTileState _tiles;
    private byte _flags;
    public bool Restored { get; }

    public BlockStairReveal(RoomTileState tiles, BlockStairRule rule, DungeonScriptActor actor, bool restored = false)
    {
        if (actor.Tile != rule.Stair)
            throw new InvalidDataException("The native script doesn't belong to the revealed stair.");
        (_tiles, Rule, Restored) = (tiles, rule, restored);
        _script = new([actor], tiles, tile => tile == rule.RevealedTile
            ? (byte)0 : throw new InvalidDataException("The stair script wrote an unexpected metatile."));
        if (restored)
        {
            _flags = SolvedFlag;
            _script.Restore(_flags);
        }
    }

    public BlockStairRule Rule { get; }
    public bool Solved => (_flags & SolvedFlag) != 0;
    public bool Visible => _script.PersistentTileVisible(_flags);
    public int? PuffFrame => _script.Puffs.Select(puff => (int?)puff.Frame).FirstOrDefault();
    public byte EnemyCount => _trigger.EnemyCount;
    public WalkingPosition Position => Rule.Center;
    public byte SourceTile(byte original) => _tiles.MetatileOr(Rule.Block, _trigger.SourceTile(original));

    public void Tick(bool moved)
    {
        _trigger.Observe(moved);
        _script.Tick(_trigger.EnemyCount, _flags);
        _flags |= _script.FlagsSetThisTick;
    }
}
