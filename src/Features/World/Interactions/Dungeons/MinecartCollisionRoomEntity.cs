
namespace Oracles;

// common/items/minecartCollision.s: an invisible, independent ITEM $1d.
internal sealed class MinecartCollisionRoomEntity(OracleRuntimeState memory, MinecartData data, int? restoredSlot = null)
    : INativeItemRoomEntity, IFixedRoomEntity, IRoomEntityLifetime, IScrollPersistentRoomEntity
{
    private NativeObjectSlotBytes? _slot;
    private bool _finished;
    public Node2D? PresentationNode => null;
    public int NativeItemId => ItemId.MinecartCollision;
    public int? NativeReconstructionSlot => restoredSlot;
    public bool PersistsAcrossScroll => !Finished && (Read(0) & 3) == 3;
    public void EnterRoom(OracleRoomData room) { }
    public bool Finished
    {
        get
        {
            if (!_finished && _slot.HasValue && Read(0) == 0) _finished = true;
            return _finished;
        }
    }
    public bool NativeInitializationPending => !Finished && (!_slot.HasValue || Read(4) == 0);
    internal int Address => _slot?.Address ?? 0;
    internal bool CollisionEnabled => !Finished && (Read(0x24) & 0x80) != 0;
    internal int CollisionType => Read(0x24) & 0x7f;
    internal int Damage => -unchecked((sbyte)Read(0x28));
    internal int Z => unchecked((sbyte)Read(0x0f));
    internal Vector2 Position => new(Read(0x0d), Read(0x0b));
    internal Rect2 Bounds => new(Position - new Vector2(Read(0x27), Read(0x26)),
        new(Read(0x27) * 2, Read(0x26) * 2));
    internal void NotifyTargetFlags(int flags) => Write(0x2a, Read(0x2a) | flags);

    public void BindNativeItemSlot(int page)
    {
        if (_slot.HasValue || page is < 0xd7 or > 0xdb)
            throw new InvalidOperationException($"ITEM $1d cannot bind page${page:x2}.");
        _slot = new NativeObjectSlotBytes(memory, page << 8);
        if (restoredSlot is { } saved)
        {
            if (page != saved || !CanReconstruct(memory, page, data))
                throw new NotSupportedException($"ITEM $1d slot${page:x2}: unsupported saved state.");
            return;
        }
        // minecartCreateCollisionItem writes only the header at birth.
        Write(0, 1); Write(1, NativeItemId);
    }

    public void UpdateFrame(RoomEntityFrame frame, ICollection<RoomEntitySpawn> spawns)
    {
        if (Finished || Read(4) != 0) return;
        Write(0x24, data.Constant("collision-type"));
        int radii = data.Constant("collision-radii");
        Write(0x26, radii >> 4); Write(0x27, radii & 15);
        Write(0x28, data.Constant("collision-damage")); Write(0x3a, Read(0x28));
        Write(0x29, data.Constant("collision-health")); Write(0x3c, 0xff);
        // itemData[$1d] has no graphics, tile offset or OAM flags.
        Write(0x1b, 0); Write(0x1c, 0); Write(0x1d, 0);
        Write(4, 1); Write(0, Read(0) | 2);
    }

    public void UpdateItemPost()
    {
        if (Finished) return;
        // the original tests the ID alone, including disabled D1 headers.
        if (memory.ReadWramByte(0xd101) != SpecialObjectId.Minecart)
        { ReleaseNativeItemSlot(); return; }
        _slot!.Value.CopyPositionHighBytesFrom(new NativeObjectSlotBytes(memory, 0xd100));
    }

    public void ReleaseNativeItemSlot()
    {
        if (_slot.HasValue && !_finished)
            _slot.Value.Clear();
        _finished = true;
    }
    public void SetTransitionDrawOffset(Vector2 offset) { }
    internal static bool CanReconstruct(OracleRuntimeState memory, int page, MinecartData data)
    {
        int at = page << 8;
        if (page is < 0xd7 or > 0xdb || memory.ReadWramByte(at) == 0 || memory.ReadWramByte(at + 1) != ItemId.MinecartCollision)
            return false;
        int state = memory.ReadWramByte(at + 4);
        if (state == 0) return true;
        return state == 1 && memory.ReadWramByte(at + 0x24) == data.Constant("collision-type") &&
            memory.ReadWramByte(at + 0x26) == data.Constant("collision-radii") >> 4 &&
            memory.ReadWramByte(at + 0x27) == (data.Constant("collision-radii") & 15) &&
            memory.ReadWramByte(at + 0x28) == data.Constant("collision-damage");
    }
    private int Read(int offset) => _slot!.Value.Read(offset);
    private void Write(int offset, int value) => _slot!.Value.WriteChecked(offset, value);
}
