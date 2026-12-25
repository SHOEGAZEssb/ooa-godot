namespace Oracles;

// JUST_HIT takes priority over NO_HEALTH on the next admitted native visit.
internal struct NativeEnemyHitLatch
{
    internal bool Pending { get; private set; }
    internal void Publish() => Pending = true;
    internal void Clear() => Pending = false;
    internal bool Consume()
    {
        bool pending = Pending;
        Clear();
        return pending;
    }
}
