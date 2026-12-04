namespace Oracle.Core;

[Flags]
public enum ItemButtons : byte { None = 0, A = 1, B = 2 }

public enum InventoryItem : byte { None = 0, Bomb = 3, Sword = 5, Boomerang = 6, SeedShooter = 0x0f, Slingshot = 0x13, Shovel = 0x15, Bracelet = 0x16, Feather = 0x17, SeedSatchel = 0x19 }

/// <summary>Session equipment, using the native B, A, then storage order for an item grant.</summary>
public sealed class ItemInventory
{
    private readonly Dictionary<InventoryItem, byte> _levels = [];

    public InventoryItem A { get; private set; }
    public InventoryItem B { get; private set; }

    public byte Level(InventoryItem item) => _levels.GetValueOrDefault(item);

    public void Grant(InventoryItem item, byte level)
    {
        if (item is not (InventoryItem.Sword or InventoryItem.Boomerang or InventoryItem.Bracelet or InventoryItem.SeedSatchel or InventoryItem.SeedShooter or InventoryItem.Slingshot or InventoryItem.Shovel or InventoryItem.Bomb or InventoryItem.Feather) || level == 0)
            throw new InvalidDataException("This inventory has no rule for that treasure grant.");

        var previous = Level(item);
        _levels[item] = Math.Max(previous, level);
        if (previous != 0)
            return;
        if (B == InventoryItem.None)
            B = item;
        else if (A == InventoryItem.None)
            A = item;
    }

    public bool IsHeld(InventoryItem item, ItemButtons buttons)
        => item != InventoryItem.None &&
            (A == item && (buttons & ItemButtons.A) != 0 || B == item && (buttons & ItemButtons.B) != 0);
}
