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
