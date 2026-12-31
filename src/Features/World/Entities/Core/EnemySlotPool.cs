namespace Oracles;

// bank0.s:getFreeEnemySlot[_uncounted], enemyDelete; bank1.s:clearEnemiesWithEnabled2.
// Occupancy is independent of wNumEnemies and includes declarations without a presenter.
internal sealed class EnemySlotPool(OracleRuntimeState? memory = null)
{
	internal const int Capacity = 16;
	private readonly Slot[] _slots = new Slot[Capacity];

	internal int ReservedCount => _slots.Count(slot => slot.Reserved);
	internal bool IsReserved(int index) => index is >= 0 and < Capacity && _slots[index].Reserved;
	internal bool NativeEnabledKnown(int index) => index is >= 0 and < Capacity && _slots[index].NativeEnabledKnown;

	// objectDataOp6/7 publish the checked placement index after allocation;
	// op9's getFreeEnemySlot_uncounted leaves the same known index-zero byte.
	internal void PublishPlacedEnabled(int index, int killableIndex)
	{
		if (killableIndex is < 0 or > 7)
			throw new ArgumentOutOfRangeException(nameof(killableIndex));
		PublishNativeEnabled(index, (byte)(1 | (killableIndex << 4)));
	}

	// Other proven allocation producers may copy the whole enabled byte,
	// including the outgoing/always-update flags, rather than a new index.
	internal void PublishNativeEnabled(int index, byte enabled)
	{
		if (!IsReserved(index) || memory is null || enabled == 0)
			throw new InvalidOperationException("Native enabled requires a live physical allocation.");
		memory.SetWramByte(0xd080 + index * 0x100, enabled);
		_slots[index].NativeEnabledKnown = true;
	}

	internal byte? ReadPublishedEnabled(IRoomEntity entity)
	{
		int index = IndexOf(entity);
		return NativeEnabledKnown(index) ? memory!.ReadWramByte(0xd080 + index * 0x100) : null;
	}
	// Only the still-bound source may transfer its published enabled byte.
	internal byte? ReadPublishedEnabled(EnemyCharacter source)
	{
		for (int index = 0; index < Capacity; index++)
			if (ReferenceEquals(_slots[index].Entity?.PresentationNode, source))
				return NativeEnabledKnown(index) ? memory!.ReadWramByte(0xd080 + index * 0x100) : null;
		return null;
	}

	internal IRoomEntity? At(int index) => index is >= 0 and < Capacity ? _slots[index].Entity : null;
	internal IRoomEntity? Resolve(int index) => At(index) is { } entity &&
		entity is not IRoomEntityLifetime { Finished: true } ? entity : null;

	internal int IndexOf(IRoomEntity entity)
	{
		for (int index = 0; index < Capacity; index++)
			if (ReferenceEquals(_slots[index].Entity, entity)) return index;
		return -1;
	}

	internal int FindFree(int first = 0)
	{
		if (first is < 0 or > Capacity) throw new ArgumentOutOfRangeException(nameof(first));
		for (int index = first; index < Capacity; index++)
			if (!_slots[index].Reserved) return index;
		return -1;
	}

	internal bool Reserve(int index)
	{
		if (index is < 0 or >= Capacity) throw new ArgumentOutOfRangeException(nameof(index));
		if (_slots[index].Reserved) return false;
		_slots[index].Reserved = true;
		return true;
	}

	internal void Bind(IRoomEntity? entity, int index)
	{
		if (index is < 0 or >= Capacity || IsReserved(index))
			throw new InvalidOperationException($"getFreeEnemySlot: duplicate or invalid enemy slot ${index:x2}.");
		if (entity is not null && IndexOf(entity) >= 0)
			throw new InvalidOperationException($"getFreeEnemySlot: {entity.GetType().Name} already owns an ENEMY slot.");
		ref Slot slot = ref _slots[index];
		if (slot.Counter1 != 0)
		{
			if (entity is not INativeEnemyCounter1RoomEntity counter)
				throw new NotSupportedException($"ENEMY slot ${index:x2} retains counter1=${slot.Counter1:x2} " +
					$"from fireballShooter_state9 after enemyDelete; {entity?.GetType().Name ?? "unsupported enemy"} does not represent that initial byte.");
			counter.Counter1 = slot.Counter1;
			slot.Counter1 = 0;
		}
		Reserve(index);
		slot.Entity = entity;
		if (entity is INativeEnemySlotRoomEntity native) native.BindEnemySlot(index, Resolve);
		// kingMoblin_state0 and vire_mainForm_stateF spawn children through getFreeEnemySlot_uncounted.
		if (memory is not null && (entity is KingMoblinMinionRoomEntity or SeedTreeControllerRoomEntity ||
			entity is VireRoomEntity { Node: VireCharacter { MainForm: false } }))
			PublishNativeEnabled(index, 1);

	}

	// releasing enabled/slot ownership and retiring an actor are separate source boundaries.
	internal int Release(IRoomEntity entity)
	{
		int index = IndexOf(entity);
		if (index >= 0) Release(index);
		return index;
	}

	internal void Release(int index)
	{
		if (index is < 0 or >= Capacity) throw new ArgumentOutOfRangeException(nameof(index));
		if (_slots[index].NativeEnabledKnown)
		{
			// enemyDelete clears enabled before a later slot may reuse it.
			memory!.SetWramByte(0xd080 + index * 0x100, 0);
			_slots[index].NativeEnabledKnown = false;
		}
		_slots[index].Entity = null;
		_slots[index].Reserved = _slots[index].Outgoing = false;
	}

	internal void Retire(IRoomEntity entity)
	{
		int index = IndexOf(entity);
		if (index < 0) return;
		_slots[index].Entity = null;
		if (entity is INativeEnemySlotRoomEntity native) native.ReleaseEnemySlot();
		if (entity is INativeEnemyCounter1RoomEntity { RetainsCounter1AfterDeletion: true } counter)
			_slots[index].Counter1 = checked((byte)counter.Counter1);
		Release(index);
	}

	internal void ClearRetainedCounter(int index) => _slots[index].Counter1 = 0;

	internal void BeginScroll()
	{
		ClearOutgoingReservations();
		for (int index = 0; index < Capacity; index++)
			_slots[index].Outgoing = _slots[index].Reserved && _slots[index].Entity is null;
	}

	internal void ClearOutgoingReservations()
	{
		for (int index = 0; index < Capacity; index++)
			if (_slots[index].Outgoing) Release(index);
	}

	internal IEnumerable<ObjectSlot> OccupiedSlots()
	{
		// read each physical slot when reached: later births run now, earlier reuse waits.
		for (int index = 0; index < Capacity; index++)
			if (_slots[index].Entity is { } entity) yield return new(entity, index);
	}

	internal IEnumerable<int> ReservedSlots()
	{
		for (int index = 0; index < Capacity; index++)
			if (_slots[index].Reserved) yield return index;
	}

	internal void Clear()
	{
		for (int index = 0; index < Capacity; index++)
			if (_slots[index].NativeEnabledKnown) Release(index);
		Array.Clear(_slots);
	}

	private struct Slot
	{
		internal IRoomEntity? Entity;
		internal bool Reserved, Outgoing, NativeEnabledKnown;
		internal byte Counter1;
	}
}
