
namespace Oracles;

// native residency, distinct from Godot's texture cache. A missing header
// suspends interactionInitGraphics while VBlank transfers its tiles.
internal sealed class ObjectGraphicsLoadState(OracleRuntimeState memory)
{
    // include/wram.s: Seasons has one fewer preceding variable.
    private int Cursor => memory.Game == OracleGame.Ages ? 0xcc06 : 0xcc05;
    private int Headers => Cursor + 2;
    private readonly Dictionary<IRoomEntity,byte> _roomOwners = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<IRoomEntity,byte> _declaredHeaders = new(ReferenceEqualityComparer.Instance);

    /// <summary>Diagnostic residency bytes in native slot order, independent of gameplay comparison.</summary>
    internal object CaptureResidency() => new
    {
        cursor = (int)memory.ReadWramByte(Cursor),
        slots = Enumerable.Range(0, 8).Select(slot => new[]
        {
            (int)memory.ReadWramByte(Headers + slot * 2),
            (int)memory.ReadWramByte(Headers + slot * 2 + 1)
        }).ToArray()
    };

    internal void ClearResidentHeaders()
    {
        for (int i = 0; i < 16; i++) memory.SetWramByte(Headers + i, 0);
        _roomOwners.Clear();
    }

    internal bool RequireForRoomObject(IRoomEntity owner, byte header)
    {
        bool queued = Require(header);
        if (header != 0) _roomOwners[owner] = header;
        return queued;
    }

    // Activation and residency are different. refreshObjectGfx scans the
    // declared identity even for invisible controllers that never load graphics.
    internal void DeclareRoomObject(IRoomEntity owner, byte header)
    {
        if (header != 0) _declaredHeaders[owner] = header;
    }

    internal void RefreshRoomOwners(IEnumerable<IRoomEntity> liveObjects, bool scanDeclared = false)
    {
        if (_roomOwners.Count == 0 && _declaredHeaders.Count == 0) return;
        // refreshObjectGfx clears leases then marks the graphics of surviving
        // objects. Retired objects leave their bytes resident for reuse.
        var live = liveObjects.ToHashSet(ReferenceEqualityComparer.Instance);
        var retired = _roomOwners.Keys.Where(owner => !live.Contains(owner) ||
            owner is IRoomEntityLifetime { Finished: true }).ToArray();
        foreach (var owner in _declaredHeaders.Keys.Where(owner => !live.Contains(owner) ||
            owner is IRoomEntityLifetime { Finished: true }).ToArray()) _declaredHeaders.Remove(owner);
        var retiredHeaders = new HashSet<byte>();
        foreach (var owner in retired)
        {
            retiredHeaders.Add(_roomOwners[owner]);
            _roomOwners.Remove(owner);
        }
        retiredHeaders.ExceptWith(_roomOwners.Values);
        for (int slot = 0; slot < 8; slot++)
        {
            int address = Headers + slot * 2;
            if (retiredHeaders.Contains(memory.ReadWramByte(address)))
                memory.SetWramByte(address + 1, 0);
        }
        if (!scanDeclared) return;
        foreach (var (owner, header) in _declaredHeaders)
        {
            if (_roomOwners.ContainsKey(owner)) continue;
            for (int slot = 0; slot < 8; slot++)
            {
                int address = Headers + slot * 2;
                if (memory.ReadWramByte(address) != header) continue;
                // markLoadedObjectGfxUsed never inserts a missing header.
                memory.SetWramByte(address + 1, 1);
                _roomOwners[owner] = header;
                break;
            }
        }
    }

    internal bool Require(byte header)
    {
        if (header == 0) return false;
        for (int slot = 0; slot < 8; slot++)
        {
            int address = Headers + slot * 2;
            if (memory.ReadWramByte(address) != header) continue;
            memory.SetWramByte(address + 1, 1);
            return false;
        }
        // findUnusedIndexInLoadedObjectGfx searches cyclically from $cc06,
        // retaining the successful slot as its cursor.
        for (int attempt = 0; attempt < 8; attempt++)
        {
            byte slot = memory.ReadWramByte(Cursor);
            if (slot >= 8) throw new InvalidOperationException($"Invalid wLoadedObjectGfxIndex at ${Cursor:x4}.");
            int address = Headers + slot * 2;
            if (memory.ReadWramByte(address + 1) == 0)
            {
                memory.SetWramByte(address, header);
                memory.SetWramByte(address + 1, 1);
                return true;
            }
            memory.SetWramByte(Cursor, (byte)((slot + 1) & 7));
        }
        throw new InvalidOperationException(
            $"loadGraphics.s:addIndexToLoadedObjectGfx has no unused slot for header ${header:x2}; " +
            "this object graphics residency path needs an explicit refresh.");
    }
}
