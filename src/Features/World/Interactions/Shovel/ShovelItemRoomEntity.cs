namespace Oracles;

// ITEM $15 is invisible but occupies a normal dynamic item page. Its
// state-zero tile attempt and four eligible visits are independent of
// the parent animation, including after parent cancellation.
internal sealed class ShovelItemRoomEntity(OracleRuntimeState memory, NativeItemAttributes attributes,
    NativeItemChildPose pose, ShovelController shovel)
    : INativeItemRoomEntity, IFixedRoomEntity, IRoomEntityLifetime
{
    private NativeObjectSlotBytes? _slot;
    private bool _finished;
    public Node2D? PresentationNode => null;
    public int NativeItemId => ItemId.Shovel;
    public bool Finished
    {
        get
        {
            if (!_finished && _slot.HasValue && Read(0) == 0) _finished = true;
            return _finished;
        }
    }
    public bool NativeInitializationPending => !Finished && (!_slot.HasValue || Read(4) == 0);
    internal int Counter => Finished ? 0 : Read(6);
    internal Vector2 Position => pose.Position;

    public void BindNativeItemSlot(int page)
    {
        if (_slot.HasValue || page is < 0xd7 or > 0xdb)
            throw new InvalidOperationException($"ITEM $15 cannot bind page${page:x2}.");
        _slot = new NativeObjectSlotBytes(memory, page << 8);
        _slot.Value.Clear();
        Write(0, 1);
        Write(1, NativeItemId);
        pose.WriteTo(memory, _slot.Value.Address);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished) return;
        if (Read(4) == 0)
        {
            Write(0x24, attributes.CollisionType);
            Write(0x26, attributes.RadiusY);
            Write(0x27, attributes.RadiusX);
            Write(0x28, attributes.Damage);
            Write(0x29, attributes.Health);
            Write(0x3a, attributes.Damage);
            Write(0x3c, 0xff);
            Write(4, 1);
            Write(6, 4);
            shovel.TryDig(Position, pose.Facing);
            return;
        }
        Write(6, Read(6) - 1);
        if (Read(6) == 0) ReleaseNativeItemSlot();
    }

    public void ReleaseNativeItemSlot()
    {
        if (_slot.HasValue && !_finished)
            _slot.Value.Clear();
        _finished = true;
    }

    public void UpdateItemPost() { }
    public void SetTransitionDrawOffset(Vector2 offset) { }
    private int Read(int offset) => _slot!.Value.Read(offset);
    private void Write(int offset, int value) => _slot!.Value.WriteChecked(offset, value);
}
