
namespace Oracles;

internal sealed class ZolRoomEntity
    : CombatEnemyRoomEntityAdapter<ZolCharacter>, IFixedRoomEntity,
        IScreenTransitionPreloadRoomEntity, IPostObjectMeleeCollisionRoomEntity, ISomariaBlockCollisionRoomEntity,
        IBoomerangCollisionRoomEntity
{
    private readonly RoomEntityManager _owner;
    protected override bool Stunned => Entity.StunCounter != 0;
    protected override bool BoomerangHitPending => Entity.DamageHitPending || base.BoomerangHitPending;
    public bool MeleeReportsContact => true;

    public ZolRoomEntity(
        ZolCharacter zol,
        EnemyCombatSourceDescriptor combatSource,
        Action<int> soundRequested, RoomEntityManager owner)
        : base(
            zol,
            zol.SetTransitionDrawOffset,
            EnemyCombatDescriptor.WithContactDamage(
                combatSource,
                zol,
                zol.Record.DamageQuarters,
                zol.TakeSwordHit,
                zol.TakeBurnHit,
                zol.ApplySwordNoKnockback,
                soundRequested,
                completedOutcome: () => zol.DiedInHazard
                    ? RoomEnemyOutcome.HazardDeletion(
                        combatSource.CountsAsEnemy)
                    : zol.State == ZolState.RedSplitDelay
                        ? RoomEnemyOutcome.ReplacementDeletion(
                            combatSource.CountsAsEnemy)
                        : RoomEnemyOutcome.EnemyDie(
                            combatSource.KillableEnemyIndex),
                deathPuffZHigh: () => zol.ZFixed >> 8,
                acceptedLinkContact: zol.DeferNativeHitStatus, nativeContactMask: 1), // common ENEMYDMG_1c body contact
            collisionZ: () => zol.ZFixed >> 8)
    { _owner = owner; }

    public bool ApplySomariaBlockCollision(SomariaBlock block, ICollection<RoomEntitySpawn> spawns) =>
        ApplySomariaBlockCollision(block, Entity.Record.RawDamage, Entity.DamageHitPending, spawns, deferNativeStatus: false);

    protected override void ApplySomariaEnemyDamage(SomariaBlock block, ICollection<RoomEntitySpawn> spawns)
    {
        if (!Entity.TakeSomariaHit(block.Position, -block.Damage))
            throw new InvalidOperationException("ENEMY$34 rejected an eligible Somaria effect$2f collision.");
        CombatDescriptor.RequestSound(SoundId.SndDamageEnemy);
    }

    protected override bool TryApplySwitchHookEffect(int effect, SwitchHookItem hook, Vector2 linkPosition)
    {
        if (effect != CollisionEffect.SwordNoKnockback || !Entity.TakeSwitchHookHit(linkPosition, hook.HitDamage)) return false;
        hook.NotifyObjectCollision();
        CombatDescriptor.RequestSound(SoundId.SndDamageEnemy);
        return true;
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        switch (Entity.UpdateFrame(frame.Player.Position, frame.Counter, frame.LinkTarget ?? frame.Player.EnemyContactPosition))
        {
            case UpdateEvent.BeginSplit:
                spawns.Add(new KillEnemyPuffSpawn(Entity.Position));
                break;
            case UpdateEvent.SpawnGels:
                // zol_spawnGel transfers the whole parent enabled byte before
                // enemyDelete releases the original page. Preserve that actual
                // register only when its allocation producer is modeled.
                byte? enabled = _owner.EnemySlots.ReadPublishedEnabled(this);
                spawns.Add(new GelSpawn(
                    OracleObjectMath.CopyPositionWithOffset(Entity.Position, Vector2I.Right * 4),
                    "SplitGelRight", KillableEnemyIndex, enabled));
                spawns.Add(new GelSpawn(
                    OracleObjectMath.CopyPositionWithOffset(Entity.Position, Vector2I.Left * 4),
                    "SplitGelLeft", KillableEnemyIndex, enabled));
                break;
        }
    }

    public ScreenTransitionPresentation PrepareForScreenTransition(
        ICollection<RoomEntitySpawn> spawns)
    {
        Entity.InitializeState();
        return Entity.Visible
            ? ScreenTransitionPresentation.Visible
            : ScreenTransitionPresentation.Hidden;
    }
}


internal sealed record GelSpawn(
    Vector2 Position,
    string Name = "Gel",
    int KillableEnemyIndex = 0,
    byte? NativeEnabled = null)
    : RoomEntitySpawn;
