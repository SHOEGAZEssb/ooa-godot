namespace Oracles;

// accessory.s: both var03 branches share state-zero graphics, related
// object admission, native position copy and physical retirement.
internal sealed class NativeAccessoryAttachment(RoomEntityManager owner, NpcCharacter parent,
    int subid, bool animated, Func<bool> retained)
{
    internal NativeInteractionState? Slot { get; private set; }
    internal bool Finished { get; private set; }
    internal bool Pending => !Finished && (Slot?[0x44] ?? 0) == 0;
    internal byte? PendingGraphicsHeader => Pending
        ? InteractionGraphicsHeaders.For(owner.AssetRoot).Get(AgesInteractionId.Accessory, subid) : null;

    internal void Bind(int slot)
    {
        Slot = new(owner.RuntimeState, slot);
        Slot.Clear();
        Slot.InitializeHeader(AgesInteractionId.Accessory, subid); Slot[0x43] = animated ? 1 : 0;
        Slot.SetWord(0x56, NativeObjectSlotBytes.AddressForPool(NativeObjectPool.Interaction, owner.InteractionSlot(parent)));
    }

    internal void Release()
    {
        Slot?.Clear();
        Finished = true;
    }

    internal bool Visit(Action initialize, Action hide)
    {
        if (Finished) return false;
        var slot = Slot!;
        if (Pending)
        {
            slot[0x44] = 1;
            int flags = InteractionGraphicsHeaders.For(owner.AssetRoot).GetInitialOamFlags(AgesInteractionId.Accessory, subid);
            slot[0x5b] = slot[0x5c] = flags;
            initialize();
        }
        int relatedSlot = (slot.Word(0x56) >> 8) - 0xd0;
        if (!GodotObject.IsInstanceValid(parent) || !parent.Active ||
            !ReferenceEquals(owner.InteractionSlots.At(relatedSlot)?.PresentationNode, parent) ||
            !retained() || parent.NativeState is { } native && (native[0x40] == 0 || native[0x7b] != 0))
        {
            Release();
            hide();
            return false;
        }
        if (parent.NativeState is { } source ? (source[0x5a] & 0x80) == 0 : !parent.Visible)
        {
            slot[0x5a] &= 0x7f;
            hide();
            return false;
        }
        slot[0x5a] = 0x80;
        return true;
    }

    internal void Copy(int x, int y, int z)
    {
        Slot!.SetPositionHighBytes(parent.Position.Floor() + new Vector2(x, y), z);
    }
}
