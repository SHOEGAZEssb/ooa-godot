namespace Oracles;

// Physical ENEMY-slot admission is separate from contributing to wNumEnemies.
internal interface INativeEnemyRoomEntity : IRoomEntity
{
    NativeObjectPool IRoomEntity.NativePool => NativeObjectPool.Enemy;
}
