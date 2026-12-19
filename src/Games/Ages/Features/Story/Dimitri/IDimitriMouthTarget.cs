
namespace Oracles;

internal interface IDimitriMouthTarget
{
    int DimitriCollisionMode { get; }
    int DimitriCollisionType { get; }
    bool OverlapsMouth(Rect2 hitbox, int mouthZ);
    void QueueSwallow();
}
