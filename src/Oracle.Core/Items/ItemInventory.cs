namespace Oracle.Core;

[Flags]
public enum ItemButtons : byte { None = 0, A = 1, B = 2 }

public enum InventoryItem : byte { None = 0, Shield = 1, Bomb = 3, Sword = 5, Boomerang = 6, SeedShooter = 0x0f, Slingshot = 0x13, Shovel = 0x15, Bracelet = 0x16, Feather = 0x17, SeedSatchel = 0x19 }

/// <summary>Session items, including equipped gear and unequippable stock.</summary>
public sealed class ItemInventory
{
    public const int StorageCapacity = 16;
    private readonly Dictionary<InventoryItem, byte> _levels = [];
    private readonly InventoryItem[] _storage = new InventoryItem[StorageCapacity];

    public InventoryItem A { get; private set; }
    public InventoryItem B { get; private set; }
    public ReadOnlySpan<InventoryItem> Storage => _storage;
    public byte GashaSeeds { get; private set; }

    /// <summary>Add Gasha Seeds up to the original two-digit inventory limit.</summary>
    public void AddGashaSeeds(byte count) => GashaSeeds = (byte)Math.Min(99, GashaSeeds + count);

    internal bool TrySpendGashaSeed()
    {
        if (GashaSeeds == 0)
            return false;
        GashaSeeds--;
        return true;
    }

    public byte Level(InventoryItem item) => _levels.GetValueOrDefault(item);

    internal static bool Supports(InventoryItem item) => item is InventoryItem.Shield or InventoryItem.Sword or
        InventoryItem.Boomerang or InventoryItem.Bracelet or InventoryItem.SeedSatchel or InventoryItem.SeedShooter or
        InventoryItem.Slingshot or InventoryItem.Shovel or InventoryItem.Bomb or InventoryItem.Feather;

    public void Grant(InventoryItem item, byte level)
    {
        if (!Supports(item) || level == 0)
            throw new InvalidDataException("This inventory has no rule for that treasure grant.");

        var previous = Level(item);
        _levels[item] = Math.Max(previous, level);
        if (previous != 0)
            return;
        if (B == InventoryItem.None)
            B = item;
        else if (A == InventoryItem.None)
            A = item;
        else
        {
            var slot = Array.IndexOf(_storage, InventoryItem.None);
            if (slot < 0)
                throw new InvalidOperationException("The inventory is full.");
            _storage[slot] = item;
        }
    }

    /// <summary>Exchange an ordinary storage item with the requested button, including empty slots.</summary>
    internal void Equip(int slot, ItemButtons button)
    {
        if ((uint)slot >= _storage.Length)
            throw new ArgumentOutOfRangeException(nameof(slot));
        if (button == ItemButtons.B)
            (B, _storage[slot]) = (_storage[slot], B);
        else if (button == ItemButtons.A)
            (A, _storage[slot]) = (_storage[slot], A);
        else
            throw new ArgumentOutOfRangeException(nameof(button));
    }

    internal ItemInventoryState Snapshot() => new(A, B, GashaSeeds, [.. _storage],
        _levels.OrderBy(pair => pair.Key).Select(pair => new ItemLevel(pair.Key, pair.Value)).ToArray());

    internal void Restore(ItemInventoryState state)
    {
        if (state.Storage.Length != StorageCapacity || state.GashaSeeds > 99)
            throw new InvalidDataException("Invalid saved equipment inventory.");
        var levels = new Dictionary<InventoryItem, byte>();
        foreach (var entry in state.Levels)
            if (!Supports(entry.Item) || entry.Level == 0 || !levels.TryAdd(entry.Item, entry.Level))
                throw new InvalidDataException("Invalid saved item level.");
        var owned = new HashSet<InventoryItem>();
        foreach (var item in state.Storage.Prepend(state.B).Prepend(state.A))
            if (item != InventoryItem.None && (!levels.ContainsKey(item) || !owned.Add(item)))
                throw new InvalidDataException("Invalid saved button or storage assignment.");
        if (owned.Count != levels.Count)
            throw new InvalidDataException("A saved item has no equipment or storage position.");

        _levels.Clear();
        foreach (var (item, level) in levels)
            _levels.Add(item, level);
        state.Storage.CopyTo(_storage, 0);
        (A, B, GashaSeeds) = (state.A, state.B, state.GashaSeeds);
    }

    public bool IsHeld(InventoryItem item, ItemButtons buttons)
        => item != InventoryItem.None &&
            (A == item && (buttons & ItemButtons.A) != 0 || B == item && (buttons & ItemButtons.B) != 0);
}

internal readonly record struct ItemLevel(InventoryItem Item, byte Level);
internal sealed record ItemInventoryState(InventoryItem A, InventoryItem B, byte GashaSeeds,
    InventoryItem[] Storage, ItemLevel[] Levels);
