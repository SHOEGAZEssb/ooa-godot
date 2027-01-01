
namespace Oracles;

public sealed partial class RoomEntityManager
{
    private EnemySpawnTileDatabase? _enemySpawnTiles;

    // scriptHelper.s calls getFreeEnemySlot, then objectCopyPosition. The child
    // counts until its death puff finishes, without a room-list defeat bit.
    internal bool TrySpawnCountedEnemy(int id, int subId, Vector2 position, string source)
    {
        var room = ActiveRoom;
        var record = new RoomObjectRecord(room.Group, room.Id, 0, RoomObjectKind.FixedEnemy, id, subId,
            Flags: 0, Count: 1, Y: (int)position.Y, X: (int)position.X, PackedPosition: 0, ConditionMask: 0xff)
            { SourceOverride = source };
        return TryAllocateEnemy(slot => _factory.CreatePlacedEnemy(record, room, position, slot, 0,
            EnemyPlacementContext.Unrestricted) ??
            throw new NotSupportedException($"{source}: no counted ENEMY ${id:x2}:${subId:x2}."), nativeEnabled: 1) != null;
    }

    internal IEnumerable<IRoomEntity> PlaceRoomObject(RoomObjectRecord source, OracleRoomData room,
        EnemyPlacementContext placement, EnemyPlacementReservations? reservations=null, Action? onAllocationFailure=null,
        NativePlacementBinding? binding=null)
    {
        if (!RoomObjectConditionMet(source)) yield break;
        reservations ??= new(_runtimeState, room);
        switch (source.Kind)
        {
            case RoomObjectKind.RandomEnemy or RoomObjectKind.FixedEnemy or RoomObjectKind.ParameterEnemy
                when source.Id!=EnemyId.ItemDropProducer:
                foreach (var entity in PlaceEnemies(source,room,placement,reservations,onAllocationFailure,binding)) yield return entity;
                break;
            case RoomObjectKind.ReservingPart or RoomObjectKind.ParameterPart:
                if (!PartSlotAvailable) { onAllocationFailure?.Invoke(); yield break; }
                if (source.Kind==RoomObjectKind.ReservingPart) reservations.Add(source.PackedPosition);
                if (binding?.Create is { } create)
                {
                    var partPosition = source.Kind == RoomObjectKind.ReservingPart
                        ? new Vector2((source.PackedPosition & 15) * 16 + 8, (source.PackedPosition >> 4) * 16 + 8)
                        : new Vector2(source.X, source.Y);
                    using var parts = create(partPosition, 0).GetEnumerator();
                    if (!parts.MoveNext()) yield break;
                    var primary = parts.Current;
                    if (PartSlots.IndexOf(primary) < 0) PartSlots.Bind(primary, PartSlots.FindFree());
                    yield return primary;
                    while (parts.MoveNext()) yield return parts.Current;
                }
                else yield return _factory.CreatePlacedPart(source,room);
                break;
            case RoomObjectKind.ItemDrop:
            case RoomObjectKind.FixedEnemy when source.Id==EnemyId.ItemDropProducer:
                if (source.Id!=EnemyId.ItemDropProducer || source.SubId is <0 or >=16)
                    throw new NotSupportedException($"{source.Source}: expected ENEMY_ITEM_DROP_PRODUCER $59 with a native drop subid $00-$0f.");
                int index=NextKillableEnemyIndex(source.Flags);
                if (WasKilledDuringPlacement(index)) yield break;
                int slot=EnemySlots.FindFree();
                if (slot<0) { onAllocationFailure?.Invoke(); yield break; }
                // enemyCode59 uses enemyDelete without decNumEnemies; counted
                // declarations retain their allocation even after deletion.
                if (source.Kind == RoomObjectKind.FixedEnemy) RetainPlacementCount(source.Flags);
                reservations.Add(source.PackedPosition);
                var producer=new ItemDropProducer { Name=$"ItemDropProducer_{source.Order}_${source.SubId:x2}" };
                Vector2 position=source.Kind==RoomObjectKind.FixedEnemy?new(source.X,source.Y):
                    new((source.PackedPosition&15)*16+8,(source.PackedPosition>>4)*16+8);
                producer.Initialize(source.SubId,position,
                    room,_inventory,_saveData,_random,TryCreatePart);
                var wrapper=new ItemDropProducerRoomEntity(producer,index,_runtimeState);
                EnemySlots.Bind(wrapper,slot);
                yield return wrapper;
                break;
            default:
                throw new NotSupportedException($"{source.Source}: unknown room placement {source.Kind}.");
        }
    }

    internal bool RoomObjectConditionMet(RoomObjectRecord source)
    {
        if (source.ConditionMask == 0xff) return true;
        int modifier = _runtimeState.ReadField("wRoomStateModifier");
        if (modifier >= 8)
            throw new NotSupportedException($"{source.Source}: objectDataOp0 uses unsupported wRoomStateModifier ${modifier:x2}; bitTable supports $00-$07.");
        return (source.ConditionMask & (1 << modifier)) != 0;
    }

    // native opcodes $06/$07/$09 share allocation and placement state. The
    // Stream callers select pointer/event branches; conditions use live room state.
    internal IEnumerable<IRoomEntity> PlaceEnemies(RoomObjectRecord source, OracleRoomData room,
        EnemyPlacementContext placement, EnemyPlacementReservations? reservations = null, Action? onAllocationFailure = null,
        NativePlacementBinding? binding = null)
    {
        if (source.Kind is not (RoomObjectKind.RandomEnemy or RoomObjectKind.FixedEnemy or RoomObjectKind.ParameterEnemy))
            throw new InvalidOperationException($"{source.Source}: expected an enemy placement opcode.");
        if (!RoomObjectConditionMet(source)) yield break;
        reservations ??= new(_runtimeState, room);
        int count = source.Kind == RoomObjectKind.RandomEnemy ? source.Count : 1;
        if (count == 0) count = 256; // op$06 decrements its byte after the first allocation.
        for (int instance = 0; instance < count; instance++)
        {
            int index = source.Kind == RoomObjectKind.ParameterEnemy ? 0 : NextKillableEnemyIndex(source.Flags);
            if (WasKilledDuringPlacement(index)) continue;
            int slot = EnemySlots.FindFree();
            if (slot < 0) { onAllocationFailure?.Invoke(); yield break; }
            Vector2 position = new(source.X,source.Y);
            if (source.Kind == RoomObjectKind.RandomEnemy)
            {
                if (!TryChooseRandomEnemyPosition(room,source.Flags,reservations,placement,out position))
                {
                    // the clean US allocator clears enabled on failure but
                    // retains its counted allocation in wNumEnemies.
                    RetainPlacementCount(source.Flags);
                    continue;
                }
            }
            else if (source.Kind == RoomObjectKind.FixedEnemy)
                reservations.Add(room.GetPackedPosition(position));
            // op$09 never checks recent defeats or reserves a position.
            using var actors = binding?.Create?.Invoke(position, index).GetEnumerator();
            if (actors is not null && !actors.MoveNext()) continue;
            var entity = actors is null ? _factory.CreatePlacedEnemy(source,room,position,instance,index,placement) : actors.Current;
            // op$09 calls getFreeEnemySlot_uncounted without changing raw
            // object flags; its later death can still decrement a live count.
            if (source.Kind == RoomObjectKind.ParameterEnemy && entity is IRoomEnemyCounterEntity { CountsAsEnemy:true })
                _enemyCountOffset--;
            EnemySlots.Bind(entity,slot);
            // These ordinary native handlers retain the placed enabled byte
            // until the common scroll/deletion lifecycle changes it.
            if (entity is INativeEnemySlotIdentity { Source: { } identity } && identity.Id == source.Id &&
                (source.Id is (EnemyId.Keese or EnemyId.Stalfos or EnemyId.ArrowMoblin or
                    EnemyId.MaskedMoblin or EnemyId.ArrowShroudedStalfos or EnemyId.Tektite or
                    EnemyId.WaterTektite or EnemyId.GopongaFlower or EnemyId.Rope or EnemyId.Octorok or
                    EnemyId.Peahat or EnemyId.Wizzrobe or EnemyId.Whisp or EnemyId.ArmMimic or
                    EnemyId.Zol or EnemyId.Gel or EnemyId.Moldorm or EnemyId.RiverZora or
                    EnemyId.LikeLike or EnemyId.SpinyBeetle or EnemyId.Buzzblob or
                    EnemyId.SwordMoblin or EnemyId.SwordShroudedStalfos or EnemyId.SwordMaskedMoblin or
                    EnemyId.Leever or EnemyId.Crow or EnemyId.BlueCrow or EnemyId.BladeTrap or
                    EnemyId.SpikedBeetle or EnemyId.HardhatBeetle or EnemyId.PolsVoice or
                    EnemyId.BoomerangMoblin or EnemyId.SandCrab or EnemyId.Gibdo or EnemyId.Bubble or
                    EnemyId.ArrowDarknut or EnemyId.CheepCheep or EnemyId.Spark or EnemyId.Wallmaster or EnemyId.Ghini or EnemyId.Thwomp or EnemyId.Thwimp or EnemyId.PodobooTower) || entity is IronMaskRoomEntity or FireKeeseRoomEntity or CandleRoomEntity))
                EnemySlots.PublishPlacedEnabled(slot,index);
            else if (entity is FireballShooterRoomEntity or KingMoblinRoomEntity or SwoopBossRoomEntity or FlyingTileSpawnerRoomEntity
                or ShadowHagBossRoomEntity or VireRoomEntity { Node: VireCharacter { MainForm: true } }
                or FloormasterRoomEntity or SeedTreeControllerRoomEntity or ArmosWarriorRoomEntity { Node: ArmosWarriorActor { SubId: 0 } }
                or VineSproutRoomEntity
                or BeamosRoomEntity
                or CuccoRoomEntity or BabyCuccoRoomEntity
                or AmbiGuardRoomEntity or SubterrorBossRoomEntity
                or TargetCartCrystalRoomEntity or BariRoomEntity or GiantGhiniBossRoomEntity or MultipartBossSpawner
                or OctogonRoomEntity { Node: OctogonCharacter { ShellForm: false } })
                EnemySlots.PublishPlacedEnabled(slot,index);
            if (entity is not null) yield return entity;
            if (actors is not null)
                while (actors.MoveNext()) yield return actors.Current;
        }
    }

    internal bool WasKilledDuringPlacement(int index) => index != 0 &&
        (_runtimeState.ReadWramByte(EnemyPlacementMemory.KilledEnemies) & (1 << index)) != 0;

    internal int NextKillableEnemyIndex(int flags)
    {
        // flags bit $01 bypasses checkEnemyKilled. Only seven checked objects
        // receive an index in Enemy.enabled, even when later allocation fails.
        int count = _runtimeState.ReadWramByte(EnemyPlacementMemory.KillableCount);
        if ((flags & 1) != 0 || count >= 7) return 0;
        _runtimeState.SetWramByte(EnemyPlacementMemory.KillableCount,(byte)(count+1));
        return count+1;
    }

    internal bool TryChooseRandomEnemyPosition(OracleRoomData room, int flags,
        EnemyPlacementReservations reservations, EnemyPlacementContext placement, out Vector2 position)
    {
        _runtimeState.SetWramByte(EnemyPlacementMemory.AttemptsRemaining,0x40);
        while (true)
        {
            // boundary/reservation retries consume cursor bytes inside one
            // attempt; entry and terrain rejection consume another attempt.
            byte attempts = unchecked((byte)(_runtimeState.ReadWramByte(EnemyPlacementMemory.AttemptsRemaining)-1));
            _runtimeState.SetWramByte(EnemyPlacementMemory.AttemptsRemaining,attempts);
            if (attempts == 0) break;
            int packed,tileY,tileX;
            while (true)
            {
                packed = _random.NextPlacementValue(); tileY=packed>>4; tileX=packed&15;
                bool boundary = room.Group < 4
                    ? tileY < OracleRoomData.ViewportHeight/OracleRoomData.MetatileSize &&
                        tileX < OracleRoomData.ViewportWidth/OracleRoomData.MetatileSize
                    : tileY > 0 && tileY < room.HeightInTiles-1 && tileX > 0 && tileX < room.WidthInTiles-1;
                if (boundary && !reservations.Contains(packed)) break;
            }
            _runtimeState.SetWramByte(EnemyPlacementMemory.Position,(byte)packed);
            if (!placement.Allows(room,packed)) continue;
            position = new(tileX*OracleRoomData.MetatileSize+8,tileY*OracleRoomData.MetatileSize+8);
            if ((flags & 4) == 0 && !(_enemySpawnTiles ??= new(AssetRoot)).IsValid(
                room.ActiveCollisions,room.GetTerrainInfo(position))) continue;
            reservations.Add(packed);
            return true;
        }
        position=Vector2.Zero;
        return false;
    }
}
