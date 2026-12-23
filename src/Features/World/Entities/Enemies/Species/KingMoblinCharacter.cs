namespace Oracles;

internal abstract partial class KingMoblinCharacter : EnemyCharacter
{
    private const byte JustHit = 0x80;
    private const int BombInvincibilityUpdates = 30;
    private int BombCollision => ObjectCollisionDatabase.For(AssetRoot).ItemType(ItemId.Bomb);

    // Enemy.var2a retains the collision type after updateEnemies clears bit 7.
    internal byte HitStatus { get; private set; }
    internal override bool NativeHitPending => (HitStatus & JustHit) != 0;
    internal override void DeferNativeHitStatus() => HitStatus = JustHit;
    private protected override void ClearNativeHitStatus() => HitStatus = (byte)(HitStatus & ~JustHit);

    // kingMoblinBomb_checkCollisionWithKingMoblin runs in the later PART $3f pass.
    internal void HitByBlast(Rect2 bounds)
    {
        if (!CollisionEnabled || InvincibilityCounter != 0 ||
            !RoomEntityManager.ObjectCollisionXYOverlaps(bounds, CollisionBounds)) return;
        HitStatus = (byte)(JustHit | BombCollision);
        InvincibilityCounter = BombInvincibilityUpdates;
        Health = unchecked((byte)(Health - 1));
    }

    private protected bool ConsumeBombHit()
    {
        if (!NativeHitPending) return false;
        ClearNativeHitStatus();
        return HitStatus == BombCollision;
    }
}
