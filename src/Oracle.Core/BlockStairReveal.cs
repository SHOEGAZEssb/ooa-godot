namespace Oracle.Core;

/// <summary>Source-backed block detector and stair tile script data.</summary>
public readonly record struct BlockStairRule(byte Room, byte Block, byte Stair, byte RevealedTile, byte PuffWait)
{
    internal WalkingPosition Center => new((ushort)(((Stair & 15) * 16 + 8) << 8), (ushort)(((Stair >> 4) * 16 + 8) << 8));
}

public sealed record StairPuzzleSetup(BlockStairRule Stairs, PressureSwitchPlacement Switch, TriggerShutterPlacement[] Shutters);

/// <summary>Connect the original pseudo-enemy block detector to a timed staircase reveal.</summary>
public sealed class BlockStairReveal(RoomTileState tiles, BlockStairRule rule)
{
    private const int SolvedAt = 32;
    private const int PuffAt = SolvedAt + 2;
    private readonly PushBlockTrigger _trigger = new();
    public BlockStairRule Rule => rule;
    public bool Solved => _trigger.SincePush >= SolvedAt;
    public bool Visible => _trigger.SincePush >= PuffAt + rule.PuffWait;
    public int? PuffFrame => RoomRevealPuff.FrameAt(_trigger.SincePush - PuffAt);
    public byte EnemyCount => _trigger.EnemyCount;
    public WalkingPosition Position => rule.Center;
    public byte SourceTile(byte original) => tiles.MetatileOr(rule.Block, _trigger.SourceTile(original));

    public void Tick(bool moved)
    {
        _trigger.Observe(moved);
        if (_trigger.SincePush == PuffAt + rule.PuffWait)
            tiles.Replace(rule.Stair, rule.RevealedTile, 0);
    }
}
