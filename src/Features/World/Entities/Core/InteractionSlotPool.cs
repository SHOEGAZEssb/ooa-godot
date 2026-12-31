namespace Oracles;

internal sealed class InteractionSlotPool(Func<int> frameCounter, Action<IRoomEntity>? retireFinishedOwner = null) : ObjectSlotPool("INTERACTION", firstDynamicSlot:2)
{
    // interactionDelete clears $47, but a subsequent ENEMY alias write can
    // repopulate the inactive byte before getFreeInteractionSlot reuses it.
    // getFreeInteractionSlot only sets enabled; inactive counter2 alias writes survive allocation.
    private readonly byte[] _inactiveCounter2 = new byte[Capacity];
    internal void WriteCounter2(int index, int value)
    {
        if (index is < 0 or >= Capacity)
            throw new ArgumentOutOfRangeException(nameof(index), $"Invalid INTERACTION slot ${index:x2} for counter2 ($47).");
        if (Resolve(index) is not { } target)
            _inactiveCounter2[index] = unchecked((byte)value);
        else if (target is INativeInteractionCounter2RoomEntity counter)
            counter.WriteCounter2Alias(value);
        else
            throw new NotSupportedException($"Counter2 write ${value:x2} to INTERACTION page${0xd0 + index:x2} ($47): {target.GetType().Name} does not represent that alias.");
    }

    // a room-pack reload or event-owned role transfer keeps the existing page bytes.
    internal void RestoreOwner(IRoomEntity entity, int index) => base.Bind(entity, index);

    internal override void Bind(IRoomEntity entity, int index)
    {
        var previous = At(index);
        // A handler may allocate directly after deleting an interaction.
        // Retire that owner before handing the physical page to its successor.
        if (previous is IRoomEntityLifetime { Finished: true } && retireFinishedOwner is not null)
        {
            retireFinishedOwner(previous);
            previous = At(index);
        }
        base.Bind(entity, index);
        try
        {
            if (_inactiveCounter2[index] != 0) WriteCounter2(index, _inactiveCounter2[index]);
            if (entity is INativeInteractionSlotBinding native) native.BindNativeInteractionSlot(index);
            if (entity.PresentationNode is INativeInteractionTiming timing) timing.BindNativeTiming(index, frameCounter);
            _inactiveCounter2[index] = 0;
        }
        catch
        {
            Release(entity);
            if (previous is not null) RestoreOwner(previous, index);
            throw;
        }
    }

    internal override void Clear()
    {
        base.Clear();
        Array.Clear(_inactiveCounter2);
    }
}
