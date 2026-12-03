namespace Oracle.Core;

/// <summary>A floor-block trigger holds an enemy gate until its block has moved for 30 updates.</summary>
internal sealed class PushBlockTrigger
{
    private const int ReleaseAt = 30;
    private int _roomUpdates;

    public int SincePush { get; private set; } = -1;
    public byte EnemyCount => _roomUpdates > 0 && SincePush < ReleaseAt ? (byte)1 : (byte)0;
    public byte SourceTile(byte original) => _roomUpdates == 1 ? (byte)0x1d : original;

    public void Observe(bool hasMoved)
    {
        _roomUpdates++;
        if (hasMoved)
            SincePush++;
    }
}
