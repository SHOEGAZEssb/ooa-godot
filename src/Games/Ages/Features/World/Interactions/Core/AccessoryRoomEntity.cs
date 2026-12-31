namespace Oracles;

// INTERAC_ACCESSORY $63 with var03=1: bowties and carried balls use the
// native parent-animation attachment table in their own physical visit.
internal sealed class AccessoryRoomEntity(RoomEntityManager owner, NpcCharacter actor,
    NpcCharacter parent, Func<bool> finished, Func<int> zFixed,
    Func<int, string> animation, int[] offsets, Action<NpcCharacter>? palette = null)
    : INativeInteractionRoomEntity, IFixedRoomEntity, IRoomEntityLifetime,
    IUpdatesDuringDialogueRoomEntity, IUpdatesDuringRoomEntityFreeze,
    INativeObjectGraphicsInitialization, IScreenTransitionPreloadRoomEntity
{
    private readonly NativeAccessoryAttachment _native = new(owner, parent, actor.Record.SubId, true,
        () => !finished());
    internal int State => _native.Slot?[0x44] ?? 0;
    public Node2D Node => actor;
    public bool Finished => _native.Finished;
    public bool NativeInitializationPending => _native.Pending;
    public bool UpdatesDuringDialogue => NativeInitializationPending;
    public bool UpdatesDuringRoomEntityFreeze => NativeInitializationPending;
    public bool GraphicsOnlyOnRoomArrival => false;
    public byte? PendingGraphicsHeader => _native.PendingGraphicsHeader;

    public void BindNativeInteractionSlot(int slot)
    {
        _native.Bind(slot);
        actor.ClearNativeVisibility();
    }
    public void ReleaseNativeInteractionSlot()
    {
        _native.Release();
        actor.HideNativeSprite();
    }
    public void SetTransitionDrawOffset(Vector2 offset) => actor.SetTransitionDrawOffset(offset);
    public ScreenTransitionPresentation PrepareForScreenTransition(ICollection<RoomEntitySpawn> spawns)
    {
        if (NativeInitializationPending) UpdateFrame(default, spawns);
        return actor.Visible ? ScreenTransitionPresentation.Visible : ScreenTransitionPresentation.Hidden;
    }
    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (!_native.Visit(() => { actor.SetScriptAnimation(actor.Record.UpAnimation); PublishAnimation(); },
            actor.HideNativeSprite)) return;
        var slot = _native.Slot!;
        int index = parent.CurrentAnimationParameter * 4;
        if (index + 3 >= offsets.Length)
            throw new InvalidOperationException($"accessory.s:$63:${actor.Record.SubId:x2} parent animParameter ${parent.CurrentAnimationParameter:x2}.");
        if (slot[0x7c] != offsets[index + 3])
        {
            slot[0x7c] = offsets[index + 3];
            actor.SetScriptAnimation(animation(slot[0x7c]));
            PublishAnimation();
        }
        slot[0x5a] = offsets[index + 2];
        _native.Copy(unchecked((sbyte)offsets[index + 1]), unchecked((sbyte)offsets[index]), zFixed() >> 8);
        actor.SetStatePosition(slot.Position);
        palette?.Invoke(actor);
        actor.SetFixedDrawPriority(ObjectDrawPriority.FromVisible(slot[0x5a]));
        actor.SetScriptDrawOffset(Vector2.Down * (sbyte)slot[0x4f]);
    }

    private void PublishAnimation()
    {
        _native.Slot![0x60] = actor.CurrentAnimationCounter;
        _native.Slot[0x61] = actor.CurrentAnimationParameter;
    }
}
