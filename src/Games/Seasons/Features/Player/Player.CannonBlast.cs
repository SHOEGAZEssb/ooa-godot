namespace Oracles;

public partial class Player
{
    // kingMoblinBomb_checkCollisionWithLink ignores Z and writes w1Link directly.
    // the next Link pass consumes the damage. No collisionEffect sound is requested.
    internal bool TryApplyCannonBlast(Vector2 origin, int radius, int damageQuarters)
    {
        const int invincibilityUpdates = 20, recoilUpdates = 0x10;
        Vector2 extent = Vector2.One * radius;
        if (!NativeObjectVulnerable || !EnemyCollisionOverlaps(EnemyContactPosition, new(origin - extent, extent * 2)))
            return false;
        _nativeContactSignal = true;
        _enemyInvincibilityFrames = invincibilityUpdates;
        _enemyKnockbackFrames = recoilUpdates;
        _enemyKnockbackAngle = OracleObjectMovement.Shared.RelativeAngle(origin, EnemyContactPosition);
        _pendingContactDamageRaw = RingEffects.ContactDamageRaw(_inventory, damageQuarters, RingDamageSource.Generic);
        return true;
    }
}
