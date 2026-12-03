namespace Oracle.Core;

/// <summary>A native push-block trigger's tile position and enemy-count threshold.</summary>
public readonly record struct BlockGatePlacement(byte Room, byte Tile, byte ReleaseThreshold);

/// <summary>A floor-block trigger holds an enemy gate until its block has moved for 30 updates.</summary>
internal sealed class PushBlockTrigger(int releaseThreshold = 1)
{
    private const int ReleaseAt = 30;
    private int _roomUpdates;
    public bool Locked { get; private set; }

    public int SincePush { get; private set; } = -1;
    public byte EnemyCount => _roomUpdates > 0 && SincePush < ReleaseAt ? (byte)1 : (byte)0;
    public byte SourceTile(byte original) => Locked ? (byte)0x1d : original;

    public void Observe(bool hasMoved, int otherEnemies = 0)
    {
        if (++_roomUpdates == 1)
            Locked = true;
        else if (otherEnemies + EnemyCount <= releaseThreshold)
            Locked = false;
        if (hasMoved && !Locked)
            SincePush++;
    }
}

public enum FloorBlockTriggerTarget : byte { EnemyShutter, RoomScript }

/// <summary>One ordinary push trigger with its actual original layout metatile.</summary>
public readonly record struct FloorBlockTriggerBinding(BlockGatePlacement Placement, byte InitialMetatile,
    FloorBlockTriggerTarget Target = FloorBlockTriggerTarget.EnemyShutter, bool AfterShutters = false);

/// <summary>Bind the native pseudo-enemy's appearance and input lock to the shared floor collection.</summary>
internal sealed class FloorBlockTrigger(FloorBlockTriggerBinding binding, FloorBlockSet blocks, RoomTileState tiles)
{
    private readonly PushBlockTrigger _trigger = new(binding.Placement.ReleaseThreshold);
    public byte EnemyCount => _trigger.EnemyCount;
    public FloorBlockTriggerTarget Target => binding.Target;
    public bool AfterShutters => binding.AfterShutters;

    public void Tick(int? realEnemyCount)
    {
        var tile = binding.Placement.Tile;
        var wasLocked = _trigger.Locked;
        _trigger.Observe(blocks.HasMovedFrom(tile), realEnemyCount ?? 256);
        blocks.LockedBlock = _trigger.Locked ? tile : null;
        if (_trigger.Locked != wasLocked)
            tiles.Replace(tile, _trigger.SourceTile(binding.InitialMetatile), tiles.Collisions[tile]);
    }
}
