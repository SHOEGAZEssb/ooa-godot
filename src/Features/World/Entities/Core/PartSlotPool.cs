namespace Oracles;

internal sealed class PartSlotPool(OracleRuntimeState? memory = null) : ObjectSlotPool("PART", firstDynamicSlot:0)
{
    private readonly IRoomEntity?[] _enabledOwners = new IRoomEntity?[Capacity];

    internal bool NativeEnabledKnown(int index) => index is >= 0 and < Capacity &&
        _enabledOwners[index] is { } owner && ReferenceEquals(At(index), owner);

    internal override void Bind(IRoomEntity entity, int index)
    {
        base.Bind(entity, index);
        // A retired presenter may outlive its native page. Reallocation is
        // the source boundary that invalidates any preceding owner.
        ClearPublishedEnabled(index);
        if (entity is INativePartSlotRoomEntity part) part.BindPartSlot(index);
        if (memory is not null && entity is (GroundButtonRoomEntity or DungeonSwitchRoomEntity or FallingBoulderRoomEntity or DetectionHelperRoomEntity or OwlStatueRoomEntity or DungeonOrbRoomEntity or MoonlitGrottoCrystalRoomEntity or
            LightableTorchRoomEntity or DarkRoomHandlerRoomEntity or SeedOnTreeRoomEntity or
            RespawnableBushRoomEntity or ItemDropRoomEntity { AllocatedByGetFreePartSlot: true } or
            EnemySwordRoomEntity or EnemyArrowRoomEntity or WallArrowShooterRoomEntity or CannonArrowShooterRoomEntity or
            ZoraFireRoomEntity or StalfosBoneRoomEntity or ShootingGalleryBallRoomEntity or BeamosBeamRoomEntity or
            GoronBombRoomEntity or MovingOrbRoomEntity or ShadowHagShadowRoomEntity or DialogueFixedEffectRoomEntityAdapter<SubterrorDirtEffect> or
            RotatableSeedThingRoomEntity or SeedReflectorChildRoomEntity or MoblinBoomerangRoomEntity or WizzrobeProjectileRoomEntity or
            PostObjectHostileProjectileRoomEntity<OctorokRockProjectile> or BossShadowRoomEntity or CandleFlameRoomEntity or
            KingMoblinBombRoomEntity or GashaTreePart or TriforceStonePlacedRoomEntity or
            BossDeathExplosionRoomEntity { AllocatedByGetFreePartSlot: true } or
            TingleBalloonPartRoomEntity or BurningEnemyRoomEntity or VolcanoRockRoomEntity or
            LightningRoomEntity { AllocatedByGetFreePartSlot: true }))
        {
            // objectDataOp8, ecom_spawnProjectile and the reviewed child
            // producers call getFreePartSlot. These handlers retain $01 until the
            // common outgoing mark or partDelete.
            PublishNativeEnabled(entity, 1);
        }
        else if (memory is not null && entity is DeathPuffRoomEntity { AllocatedEnabled: byte copied })
            PublishNativeEnabled(entity, copied);
    }

    internal void PublishNativeEnabled(IRoomEntity entity, byte enabled)
    {
        int index = RequireIndex(entity);
        if (memory is null) throw new InvalidOperationException("Native PART enabled requires runtime memory.");
        EnabledBytes(index).Write(0, enabled);
        _enabledOwners[index] = entity;
    }

    internal byte? ReadPublishedEnabled(IRoomEntity entity)
    {
        int index = IndexOf(entity);
        return NativeEnabledKnown(index) ? (byte)EnabledBytes(index).Read(0) : null;
    }

    private NativeObjectSlotBytes EnabledBytes(int index) => NativeObjectSlotBytes.ForPool(memory!, NativeObjectPool.Part, index);

    internal override int Release(IRoomEntity entity)
    {
        int index = base.Release(entity);
        if (index >= 0 && ReferenceEquals(_enabledOwners[index], entity))
            ClearPublishedEnabled(index);
        return index;
    }

    internal override void Clear()
    {
        for (int index = 0; index < Capacity; index++)
            ClearPublishedEnabled(index);
        base.Clear();
    }

    private void ClearPublishedEnabled(int index)
    {
        if (_enabledOwners[index] is null) return;
        _enabledOwners[index] = null;
        EnabledBytes(index).Write(0, 0);
    }

    internal bool CanAllocate(int count)
    {
        if (Enumerable.Range(0,Capacity).Count(index => Resolve(index) is null) >= count) return true;
        // checkBPartSlotsAvailable increments H past $df when capacity is
        // insufficient and the last page is free; this is an explicit source limit.
        if (Resolve(15) is null)
            throw new NotSupportedException("bank0.s:checkBPartSlotsAvailable would scan beyond the PART pool at $e0c0; this overflowing source capacity check is not represented.");
        return false;
    }
}
