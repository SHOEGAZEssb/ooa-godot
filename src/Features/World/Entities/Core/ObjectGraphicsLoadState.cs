
namespace Oracles;

// native residency, distinct from Godot's texture cache. A missing header
// suspends interactionInitGraphics while VBlank transfers its tiles.
internal sealed class ObjectGraphicsLoadState(OracleRuntimeState memory)
{
    // include/wram.s: Seasons has one fewer preceding variable.
    private int Cursor => memory.Game == OracleGame.Ages ? 0xcc06 : 0xcc05;
    private int Headers => Cursor + 2;
    private readonly Dictionary<IRoomEntity,byte> _roomOwners = new(ReferenceEqualityComparer.Instance);

    // One source declaration contains identity and graphics. The weak view
    // preserves the declaration when an actor unbinds, while the lease scan
    // considers only live actors with a nonzero header.
    private sealed record SourceDeclaration(int Id, int Subid, byte Header);
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IRoomEntity, SourceDeclaration> _declarations = new();
    private readonly Dictionary<IRoomEntity, SourceDeclaration> _declaredHeaders = new(ReferenceEqualityComparer.Instance);

    /// <summary>Diagnostic residency bytes in native slot order, independent of gameplay comparison.</summary>
    internal object CaptureResidency() => new
    {
        cursor = (int)memory.ReadWramByte(Cursor),
        scroll_mode = (int)memory.ReadField("wScrollMode"),
        extra_enemy = (int)memory.ReadField("wEnemyIDToLoadExtraGfx"),
        extra_interaction = (int)memory.ReadField("wInteractionIDToLoadExtraGfx"),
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

    // findIndexInLoadedObjectGfx returns the resident slot offset in OAM tiles.
    internal int ResidentTileBase(byte header)
    {
        if (header == 0) return 0;
        for (int slot = 0; slot < 8; slot++)
            if (memory.ReadWramByte(Headers + slot * 2) == header) return slot * 0x20;
        throw new InvalidOperationException($"Object graphics header ${header:x2} has not been loaded.");
    }

    // The existing graphics residency model owns actual load/relocation
    // timing and the original OAM base. A tile offset comes from the same
    // imported data the Godot renderer consumes, not a byte-only proxy.
    internal int? ObjectTileIndexBase(IRoomEntity owner, byte header, int tileOffset)
    {
        if (header == 0) return tileOffset;
        if (!_roomOwners.TryGetValue(owner, out byte residentHeader) || residentHeader != header)
            return null;
        for (int slot = 0; slot < 8; slot++)
            if (memory.ReadWramByte(Headers + slot * 2) == header)
                return (slot * 0x20 + tileOffset) & 0xff;
        return null;
    }

    internal bool RequireForRoomObject(IRoomEntity owner, byte header)
    {
        bool queued = Require(header);
        if (header != 0) _roomOwners[owner] = header;
        return queued;
    }

    // Activation and residency are different. refreshObjectGfx scans the
    // declared identity even for invisible controllers that never load graphics.
    internal void DeclareRoomObject(IRoomEntity owner, int id, int subid, byte header)
    {
        var declaration = new SourceDeclaration(id, subid, header);
        _declarations.AddOrUpdate(owner, declaration);
        if (header != 0) _declaredHeaders[owner] = declaration;
    }

    internal (int Id, int SubId)? DeclaredIdentityOf(IRoomEntity owner) =>
        _declarations.TryGetValue(owner, out var declaration) ? (declaration.Id, declaration.Subid) : null;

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
        foreach (var (owner, declaration) in _declaredHeaders)
        {
            if (_roomOwners.ContainsKey(owner)) continue;
            byte header = declaration.Header;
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

    // bank0.interactionLoadExtraGraphics publishes the same identity to the
    // extra-chain request and the foreground refresh latch.
    internal void RequestInteractionExtraGraphics(byte interactionId)
    {
        memory.SetField("wInteractionIDToLoadExtraGfx", interactionId);
        memory.SetField("wLoadedTreeGfxIndex", interactionId);
    }

    // refreshObjectGfx loads the requested base and consecutive native headers.
    // Inserting a header at its mandated following slot preserves any displaced
    // live header by admitting it through the ordinary cyclic allocator.
    private byte PendingExtraGraphicsHeader()
    {
        byte enemy = memory.ReadField("wEnemyIDToLoadExtraGfx");
        byte interaction = memory.ReadField("wInteractionIDToLoadExtraGfx");
        if (enemy == 0 && interaction == 0) return 0;
        string root = OracleAssetPack.ForGame(memory.Game);
        byte header = enemy != 0 ? EnemyDefinitionDatabase.For(root).GraphicsHeader(enemy) :
            InteractionGraphicsHeaders.For(root).Get(interaction,
                memory.ReadWramByte(memory.FieldAddress("wInteractionIDToLoadExtraGfx") + 1));
        if (header == 0) throw new InvalidOperationException("Extra graphics request has no native base header.");
        return header;
    }

    private byte[] ExtraGraphicsEnds() => OracleAssetCache.ReadBytes(
        OracleAssetPack.ForGame(memory.Game) + "metadata/object_graphics_header_ends.bin");

    // refreshObjectGfx_body waits after its base header, then calls
    // updateTileIndexBaseForAllObjects for each extra header, each of
    // which redraws all sprites and yields to another VBlank if LCD is on.
    internal int PendingExtraGraphicsWaits()
    {
        int header = PendingExtraGraphicsHeader();
        if (header == 0) return 0;
        var ends = ExtraGraphicsEnds();
        int waits = 1;
        do
        {
            if (++header >= ends.Length) throw new InvalidOperationException("Unterminated native extra graphics chain.");
            waits++;
        } while (ends[header] == 0);
        return waits;
    }

    internal IEnumerable<byte> RunPendingExtraGraphics()
    {
        byte header = PendingExtraGraphicsHeader();
        if (header == 0) yield break;
        // the interaction subtype is consumed before loading the base header.
        if (memory.ReadField("wEnemyIDToLoadExtraGfx") == 0)
            memory.SetWramByte(memory.FieldAddress("wInteractionIDToLoadExtraGfx") + 1, 0);
        Require(header);
        yield return header;
        int slot = Enumerable.Range(0, 8).Single(index => memory.ReadWramByte(Headers + index * 2) == header);
        foreach (byte extra in InsertFollowingHeaders(header, slot)) yield return extra;
        memory.SetField("wEnemyIDToLoadExtraGfx", 0);
        memory.SetField("wInteractionIDToLoadExtraGfx", 0);
        memory.SetField("wLoadedTreeGfxIndex", 0);
    }

    // loadObjectGfxHeaderToSlot4 runs during tile substitutions, before object parsing.
    internal void LoadRoomGraphicsAtSlotFour(byte firstHeader)
    {
        const int precedingSlot = 3;
        RefreshNativeUsage();
        foreach (byte _ in InsertFollowingHeaders(checked((byte)(firstHeader - 1)), precedingSlot)) { }
    }

    private IEnumerable<byte> InsertFollowingHeaders(byte header, int slot)
    {
        var ends = ExtraGraphicsEnds();
        do
        {
            slot = (slot + 1) & 7;
            if (++header >= ends.Length) throw new InvalidOperationException("Unterminated native extra graphics chain.");
            int address = Headers + slot * 2;
            byte displaced = memory.ReadWramByte(address);
            bool used = memory.ReadWramByte(address + 1) != 0;
            for (int index = 0; index < 8; index++)
            {
                int duplicate = Headers + index * 2;
                if (memory.ReadWramByte(duplicate) != header) continue;
                memory.SetWramByte(duplicate, 0);
                memory.SetWramByte(duplicate + 1, 0);
            }
            memory.SetWramByte(address, header);
            memory.SetWramByte(address + 1, 1);
            if (used && displaced != 0) Require(displaced);
            // tile base lookups now see relocated live headers on this VBlank.
            yield return header;
        } while (ends[header] == 0);
        memory.SetWramByte(Cursor, (byte)((slot + 1) & 7));
    }

    // The following native refresh marks only resident live identities. Extra
    // headers remain resident but are available to evict after this boundary.
    internal void RefreshNativeUsage()
    {
        var used = _roomOwners.Values.ToHashSet();
        for (int slot = 0; slot < 8; slot++)
        {
            int address = Headers + slot * 2;
            byte header = memory.ReadWramByte(address);
            memory.SetWramByte(address + 1, header != 0 && used.Contains(header) ? (byte)1 : (byte)0);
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
