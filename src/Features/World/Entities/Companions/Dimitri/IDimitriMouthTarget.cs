namespace Oracles;

/// <summary>Exposes live collision identity and queues a swallow for the next eligible enemy update.</summary>
internal interface IDimitriMouthTarget
{
    int DimitriCollisionMode { get; }
    int DimitriCollisionType { get; }
    bool OverlapsMouth(Rect2 hitbox, int mouthZ);
    void QueueSwallow();
}
