namespace Oracles;

// bank0.s:getFreeEnemySlot[_uncounted], enemyDelete; bank1.s:clearEnemiesWithEnabled2.
// Occupancy is independent of wNumEnemies and includes declarations without a presenter.
internal sealed class EnemySlotPool(OracleRuntimeState? memory = null)
{
	internal const int Capacity = NativeSlotRegistry.Capacity;
	private readonly NativeSlotRegistry _owners = new();
	private readonly Reservation[] _reservations = new Reservation[Capacity];

	internal int ReservedCount => _reservations.Count(slot => slot.Reserved);
	internal bool IsReserved(int index) => index is >= 0 and < Capacity && _reservations[index].Reserved;
	internal bool NativeEnabledKnown(int index) => index is >= 0 and < Capacity && _reservations[index].NativeEnabledKnown;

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
		EnabledBytes(index).Write(0, enabled);
		_reservations[index].NativeEnabledKnown = true;
	}

	internal byte? ReadPublishedEnabled(IRoomEntity entity)
	{
		int index = IndexOf(entity);
		return NativeEnabledKnown(index) ? (byte)EnabledBytes(index).Read(0) : null;
	}
	private NativeObjectSlotBytes EnabledBytes(int index) => NativeObjectSlotBytes.ForPool(memory!, NativeObjectPool.Enemy, index);

	// Only the still-bound source may transfer its published enabled byte.
	internal byte? ReadPublishedEnabled(EnemyCharacter source)
	{
		for (int index = 0; index < Capacity; index++)
			if (ReferenceEquals(_owners.At(index)?.PresentationNode, source))
				return NativeEnabledKnown(index) ? (byte)EnabledBytes(index).Read(0) : null;
		return null;
	}

	internal IRoomEntity? At(int index) => _owners.At(index);
	internal IRoomEntity? Resolve(int index) => _owners.Resolve(index);
	internal int IndexOf(IRoomEntity entity) => _owners.IndexOf(entity);

	internal int FindFree(int first = 0)
	{
		if (first is < 0 or > Capacity) throw new ArgumentOutOfRangeException(nameof(first));
		for (int index = first; index < Capacity; index++)
			if (!_reservations[index].Reserved) return index;
		return -1;
	}

	internal bool Reserve(int index)
	{
		if (index is < 0 or >= Capacity) throw new ArgumentOutOfRangeException(nameof(index));
		if (_reservations[index].Reserved) return false;
		_reservations[index].Reserved = true;
		return true;
	}

	internal void Bind(IRoomEntity? entity, int index)
	{
		if (index is < 0 or >= Capacity || IsReserved(index))
			throw new InvalidOperationException($"getFreeEnemySlot: duplicate or invalid enemy slot ${index:x2}.");
		if (entity is not null && IndexOf(entity) >= 0)
			throw new InvalidOperationException($"getFreeEnemySlot: {entity.GetType().Name} already owns an ENEMY slot.");
		ref Reservation slot = ref _reservations[index];
		if (slot.Counter1 != 0)
		{
			if (entity is not INativeEnemyCounter1RoomEntity counter)
				throw new NotSupportedException($"ENEMY slot ${index:x2} retains counter1=${slot.Counter1:x2} " +
					$"from fireballShooter_state9 after enemyDelete; {entity?.GetType().Name ?? "unsupported enemy"} does not represent that initial byte.");
			counter.Counter1 = slot.Counter1;
			slot.Counter1 = 0;
		}
		Reserve(index);
		_owners.Set(index, entity);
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
		if (_reservations[index].NativeEnabledKnown)
		{
			// enemyDelete clears enabled before a later slot may reuse it.
			EnabledBytes(index).Write(0, 0);
			_reservations[index].NativeEnabledKnown = false;
		}
		_owners.Set(index, null);
		_reservations[index].Reserved = _reservations[index].Outgoing = false;
	}

	internal void Retire(IRoomEntity entity)
	{
		int index = IndexOf(entity);
		if (index < 0) return;
		_owners.Set(index, null);
		if (entity is INativeEnemySlotRoomEntity native) native.ReleaseEnemySlot();
		if (entity is INativeEnemyCounter1RoomEntity { RetainsCounter1AfterDeletion: true } counter)
			_reservations[index].Counter1 = checked((byte)counter.Counter1);
		Release(index);
	}

	internal void ClearRetainedCounter(int index) => _reservations[index].Counter1 = 0;

	internal void BeginScroll()
	{
		ClearOutgoingReservations();
		for (int index = 0; index < Capacity; index++)
			_reservations[index].Outgoing = _reservations[index].Reserved && _owners.At(index) is null;
	}

	internal void ClearOutgoingReservations()
	{
		for (int index = 0; index < Capacity; index++)
			if (_reservations[index].Outgoing) Release(index);
	}

	internal IEnumerable<ObjectSlot> OccupiedSlots() => _owners.OccupiedSlots();

	internal IEnumerable<int> ReservedSlots()
	{
		for (int index = 0; index < Capacity; index++)
			if (_reservations[index].Reserved) yield return index;
	}

	internal void Clear()
	{
		for (int index = 0; index < Capacity; index++)
			if (_reservations[index].NativeEnabledKnown) Release(index);
		Array.Clear(_reservations);
		_owners.Clear();
	}

	private struct Reservation
	{
		internal bool Reserved, Outgoing, NativeEnabledKnown;
		internal byte Counter1;
	}
}
