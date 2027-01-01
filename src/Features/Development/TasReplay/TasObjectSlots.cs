using System.Buffers;

namespace Oracles;

// Sample the allocator and the live actor, not the presentation transform or a
// reconstructed identifier. Raw bytes are a separate view of the clone's WRAM mirror.
internal sealed partial record TasObjectSlots(
    Dictionary<string, TasObjectSlot[]> Slots)
{
    // The pregame presentation precedes the gameplay runtime WRAM mirror.
    // Expose its actual logical owners only; leave unmapped pages and raw
    // bytes unavailable, rather than inventing a Game Boy memory image.
    internal static TasObjectSlots CapturePregame(NewGameIntroController intro, OracleGame game, bool includeRaw = true)
    {
        TasObjectSlot[] Pages(int first, int count, int offset) => Enumerable.Range(first, count)
            .Select(page => new TasObjectSlot(0xd000 + page*256 + offset, includeRaw ? string.Empty : null)).ToArray();
        var slots = new Dictionary<string, TasObjectSlot[]>()
        {
            ["special"] = Pages(0,6,0), ["item"] = Pages(6,10,0),
            ["interaction"] = Pages(0,16,0x40), ["enemy"] = Pages(0,16,0x80), ["part"] = Pages(0,16,0xc0)
        };
        var link = slots["special"][0];
        link.occupied = intro.LinkAllocated;
        if (intro.LinkAllocated)
        {
            link.owner = nameof(NewGameIntroController);
            link.fields["enabled"] = 1;
            link.fields["id"] = SpecialObjectId.LinkCutscene;
            link.fields["subid"] = game == OracleGame.Ages ? 0x0b : 0x0a;
            link.fields["state"] = 1;
            link.fields["substate"] = intro.LinkSubstate;
            if (intro.LinkWait is int wait)
            {
                link.fields["counter1"] = wait & 0xff;
                link.fields["counter2"] = wait >> 8;
            }
            link.fields["visible"] = intro.LinkVisible;
            link.fields["visible_flags"] = intro.LinkVisible ? 0x81 : 1;
            link.fields["x_fixed"] = intro.Record.LinkX << 8;
            link.fields["y_fixed"] = intro.Record.LinkY << 8;
            link.fields["z_fixed"] = unchecked((short)(intro.LinkZHigh << 8));
        }
        void Orb(int index, bool allocated, int subid)
        {
            var slot = slots["interaction"][index];
            slot.occupied = allocated;
            if (!allocated) return;
            slot.owner = nameof(NewGameIntroScreen);
            slot.SetAllocatedState(0x81, 0x84, subid, 1);
            slot.fields["visible"] = intro.OrbVisible;
            if (intro.OrbVisible) slot.fields["oam_flags"] = intro.OrbRenderPalette;
            slot.fields["visible_flags"] = (intro.OrbVisible ? 0x80 : 0) | (game == OracleGame.Seasons ? 1 : 0);
            slot.fields["related_obj1"] = 0xd000;
        }
        Orb(2, intro.DescendingOrbAllocated, game == OracleGame.Ages ? 0x0d : 9);
        Orb(3, intro.GlowingOrbAllocated, 6);
        return new(slots);
    }

    internal static TasObjectSlots Capture(GameplaySession session, Player player, bool? linkOccupied,
        TasRawSlotCache? rawCache = null, bool includeRaw = true)
    {
        // Preserve the exact pre-capture WRAM view without allocating and
        // copying unrelated persistent/room bytes and seed-tree state.
        var wram = ArrayPool<byte>.Shared.Rent(0x1000);
        try
        {
            session.Inventory.RuntimeState.CopyWramBytes(0xd000, wram.AsSpan(0, 0x1000));
            return new CaptureContext(session, player, linkOccupied, wram, rawCache, includeRaw: includeRaw).Capture();
        }
        finally { ArrayPool<byte>.Shared.Return(wram); }
    }

    // Focused ROM fixtures only need the declared physical slot. Project it
    // through the same owner/byte observation as the full replay snapshot.
    internal static TasObjectSlot CaptureSlot(GameplaySession session, Player player, bool? linkOccupied,
        string pool, int index) => CaptureContext.CaptureSingle(session, player, linkOccupied, pool, index);

    // A capture owns one immutable byte snapshot and one source-observed
    // parent-slot view. Each category projects its own actual owners in the
    // original physical order; it never consults a different update.
    private sealed partial class CaptureContext
    {
        private const int BaseAddress = 0xd000, PageStride = 0x100, SlotBytes = 0x40;
        private readonly GameplaySession session;
        private readonly Player player;
        private readonly bool? linkOccupied;
        private readonly byte[] wram;
        private readonly int wramBase;
        private readonly TasRawSlotCache? rawCache;
        private readonly bool includeRaw;
        private readonly RoomEntityManager entities;
        [System.Runtime.CompilerServices.InlineArray(4)]
        private struct ParentSlots { private ParentItemSlotState _first; }
        private ParentSlots parents;

        internal CaptureContext(GameplaySession session, Player player, bool? linkOccupied,
            byte[] wram, TasRawSlotCache? rawCache, int wramBase = BaseAddress, bool collectParents = true, bool includeRaw = true)
        {
            this.session = session;
            this.player = player;
            this.linkOccupied = linkOccupied;
            this.wram = wram;
            this.wramBase = wramBase;
            this.rawCache = rawCache;
            this.includeRaw = includeRaw;
            entities = session.Entities;
            if (collectParents) player.CollectLiveParentSlots(parents);
        }

        private enum Category { Special, Item, Interaction, Enemy, Part }

        internal TasObjectSlots Capture() => new(new Dictionary<string, TasObjectSlot[]>()
        {
            ["special"] = Pages(Category.Special),
            ["item"] = Pages(Category.Item),
            ["interaction"] = Pages(Category.Interaction),
            ["enemy"] = Pages(Category.Enemy),
            ["part"] = Pages(Category.Part)
        });

        private string? Raw(int address)
        {
            if (!includeRaw) return null;
            var bytes = wram.AsSpan(address - wramBase, SlotBytes);
            return rawCache is null ? TasRawSlotCache.Encode(bytes) : rawCache.Get(bytes, address);
        }

        private static (int First, int Count, int Offset) Layout(Category category) => category switch
        {
            Category.Special => (0, 6, 0x00),
            Category.Item => (6, 10, 0x00),
            Category.Interaction => (0, 16, 0x40),
            Category.Enemy => (0, 16, 0x80),
            Category.Part => (0, 16, 0xc0),
            _ => throw new ArgumentOutOfRangeException(nameof(category))
        };

        internal static TasObjectSlot CaptureSingle(GameplaySession session, Player player, bool? linkOccupied,
            string pool, int index)
        {
            Category category = pool switch
            {
                "special" => Category.Special,
                "item" => Category.Item,
                "interaction" => Category.Interaction,
                "enemy" => Category.Enemy,
                "part" => Category.Part,
                _ => throw new ArgumentOutOfRangeException(nameof(pool))
            };
            var (first, count, offset) = Layout(category);
            if ((uint)index >= (uint)count) throw new ArgumentOutOfRangeException(nameof(index));
            int page = first + index;
            int address = BaseAddress + page * PageStride + offset;
            // Each projection reads only its own physical record. Parent
            // claims are needed solely by SPECIALOBJECT slots D2-D5.
            var wram = ArrayPool<byte>.Shared.Rent(SlotBytes);
            try
            {
                session.Inventory.RuntimeState.CopyWramBytes(address, wram.AsSpan(0, SlotBytes));
                return new CaptureContext(session, player, linkOccupied, wram, null, address,
                    collectParents: category == Category.Special && page >= 2).Project(page, offset, category);
            }
            finally { ArrayPool<byte>.Shared.Return(wram); }
        }

        private TasObjectSlot[] Pages(Category category)
        {
            var (first, count, offset) = Layout(category);
            var slots = new TasObjectSlot[count];
            for (int i = 0; i < count; i++)
                slots[i] = Project(first + i, offset, category);
            return slots;
        }

        private TasObjectSlot Project(int page, int offset, Category category)
        {
            int address = BaseAddress + page * PageStride + offset;
            var slot = new TasObjectSlot(address, Raw(address)) { occupied = false };
            switch (category)
            {
                case Category.Special: CaptureSpecial(page, slot); break;
                case Category.Item: CaptureItem(page, slot); break;
                case Category.Interaction: CaptureInteraction(page, slot); break;
                case Category.Enemy: CaptureEnemy(page, slot); break;
                case Category.Part: CapturePart(page, slot); break;
            }
            return slot;
        }

        private int Byte(TasObjectSlot s, int offset) => wram[s.address - wramBase + offset];
        private int Word(TasObjectSlot s, int offset) => Byte(s, offset) | Byte(s, offset + 1) << 8;
        private void MirrorFields(TasObjectSlot s)
        {
            foreach (var (name, offset) in CommonBytes)
                s.fields.Add(name, Byte(s, offset));
            s.fields.Add("y_fixed", Word(s, 0x0a));
            s.fields.Add("x_fixed", Word(s, 0x0c));
            s.fields.Add("z_fixed", unchecked((short)Word(s, 0x0e)));
            s.fields.Add("visible", (Byte(s, 0x1a) & 0x80) != 0);
        }
    }

    // The source graphics loaders add the physical 32-tile residency block
    // to the asset-relative index. Relocation changes only the block:
    // loadGraphics.s:updateTileIndexBaseForAllObjects masks $1f before
    // adding the new address. Godot selects the real source sheet and tile
    // independently of the Game Boy's VRAM placement.
    private static void CaptureSpriteTileSelection(TasObjectSlot slot, RoomEntityManager entities,
        IRoomEntity owner, byte header, int tileOffset)
    {
        if (entities.ObjectGraphics.ObjectTileIndexBase(owner, header, tileOffset) is not int tileBase)
            return;
        if (header == 0)
            slot.fields["oam_tile_base"] = tileBase; // fixed common sheet, no dynamic placement.
        else if (tileOffset is >= 0 and < 32)
            slot.fields["sprite_tile_offset"] = tileOffset;
    }

    private static void SetPosition(TasObjectSlot slot, Vector2 position)
    {
        var converted = OracleObjectPosition.FromPixels(position);
        slot.SetFixedXY(converted.XFixed, converted.YFixed);
    }

    private static readonly (string Name, int Offset)[] CommonBytes =
    [
        ("enabled", 0x00), ("id", 0x01), ("subid", 0x02), ("var03", 0x03),
        ("state", 0x04), ("substate", 0x05), ("counter1", 0x06), ("counter2", 0x07),
        ("direction", 0x08), ("angle", 0x09), ("speed", 0x10),
        ("visible_flags", 0x1a), ("anim_counter", 0x20), ("anim_parameter", 0x21),
    ];
}

internal sealed record TasPatrolTrace(int command, int active_counter, int patrol_counter, int native_counter1);

internal sealed record TasObjectSlot(int address,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? raw)
{
    public bool? occupied { get; set; }
    public string? owner { get; set; }
    // Bounded diagnostics for a source wait discrepancy; never part of the coverage schema.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public TasPatrolTrace? patrol_trace { get; set; }
    private Dictionary<string, object>? _fields;
    public Dictionary<string, object> fields => _fields ??= new();

    // These projection groups publish only fields the caller has admitted.
    // object arguments retain the exact boxed value type used by snapshot equality.
    internal void SetIdentity(object id, object subid)
    {
        fields["id"] = id;
        fields["subid"] = subid;
    }

    internal void SetIdentityAndState(object id, object subid, object state)
    {
        SetIdentity(id, subid);
        fields["state"] = state;
    }

    internal void SetAllocatedIdentity(object enabled, object id, object subid)
    {
        fields["enabled"] = enabled;
        SetIdentity(id, subid);
    }

    internal void SetAllocatedState(object enabled, object id, object subid, object state)
    {
        SetAllocatedIdentity(enabled, id, subid);
        fields["state"] = state;
    }

    internal void SetAnimation(object counter, object parameter)
    {
        fields["anim_counter"] = counter;
        fields["anim_parameter"] = parameter;
    }

    // The presenter owns both visibility and the optional native draw bucket.
    internal void SetNpcVisibility(NpcCharacter npc)
    {
        fields["visible"] = npc.Visible;
        if (npc.NativeDrawFlags is int flags) fields["visible_flags"] = flags;
    }

    internal void SetVisibility(bool visible, object flags)
    {
        fields["visible"] = visible;
        fields["visible_flags"] = flags;
    }

    // Only publish admitted source draw flags; keep color flags separate from visibility.
    internal void SetRenderFlags(object visibility, object oam)
    {
        fields["visible_flags"] = visibility;
        fields["oam_flags"] = oam;
    }

    internal void SetFixedXY(object x, object y)
    {
        fields["x_fixed"] = x;
        fields["y_fixed"] = y;
    }

    // Fallback for an allocated but unentered source handler; never overwrite
    // a stronger owner observation published earlier in this capture.
    internal void TryAddUninitializedAllocation(object enabled, object id, object subid)
    {
        fields.TryAdd("enabled", enabled);
        fields.TryAdd("id", id);
        fields.TryAdd("subid", subid);
        fields.TryAdd("state", 0);
    }

    internal void SetPlanarMotion(object angle, object speed)
    {
        fields["angle"] = angle;
        fields["speed"] = speed;
    }

    internal void SetCollisionRadii(object y, object x)
    {
        fields["collision_radius_y"] = y;
        fields["collision_radius_x"] = x;
    }

    internal void SetCounters(object counter1, object counter2)
    {
        fields["counter1"] = counter1;
        fields["counter2"] = counter2;
    }

    internal bool SameSnapshot(TasObjectSlot other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (address != other.address || raw != other.raw || occupied != other.occupied || owner != other.owner || patrol_trace != other.patrol_trace)
            return false;
        int count = _fields?.Count ?? 0;
        if (count != (other._fields?.Count ?? 0)) return false;
        if (count == 0) return true;
        foreach (var (key, value) in _fields!)
            if (!other._fields!.TryGetValue(key, out var previous) || !Equals(value, previous)) return false;
        return true;
    }
}


/// <summary>Reuses immutable raw-slot strings only for byte-identical consecutive snapshots.</summary>
internal sealed class TasRawSlotCache
{
    private const int BaseAddress = 0xd000, SlotBytes = 0x40, SlotCount = 64;
    private static readonly string EmptyRawSlot = new('0', SlotBytes * 2);
    private readonly byte[] _previous = new byte[SlotCount * SlotBytes];
    private readonly string?[] _raw = new string?[SlotCount];

    internal static string Encode(ReadOnlySpan<byte> bytes) =>
        bytes.IndexOfAnyExcept((byte)0) < 0 ? EmptyRawSlot : Convert.ToHexStringLower(bytes);

    internal string Get(ReadOnlySpan<byte> bytes, int address)
    {
        int offset = address - BaseAddress;
        int slot = offset / SlotBytes;
        var previous = _previous.AsSpan(offset, SlotBytes);
        var prior = _raw[slot];
        if (prior is not null && bytes.SequenceEqual(previous)) return prior;
        var raw = Encode(bytes);
        bytes.CopyTo(previous);
        return _raw[slot] = raw;
    }
}
