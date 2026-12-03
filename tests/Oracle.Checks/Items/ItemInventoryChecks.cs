using Oracle.Core;

internal static class ItemInventoryChecks
{
    internal static void Verify()
    {
        var inventory = new ItemInventory();
        if (inventory.IsHeld(InventoryItem.Sword, ItemButtons.A | ItemButtons.B))
            throw new InvalidDataException("An empty slot cannot use a sword.");

        inventory.Grant(InventoryItem.Sword, 1);
        if (inventory.B != InventoryItem.Sword || inventory.A != InventoryItem.None ||
            inventory.Level(InventoryItem.Sword) != 1 || inventory.IsHeld(InventoryItem.Sword, ItemButtons.A) ||
            !inventory.IsHeld(InventoryItem.Sword, ItemButtons.B))
            throw new InvalidDataException("The first native inventory slot or its physical button changed.");

        inventory.Grant(InventoryItem.Sword, 2);
        inventory.Grant(InventoryItem.Sword, 1);
        if (inventory.Level(InventoryItem.Sword) != 2 || inventory.B != InventoryItem.Sword || inventory.A != InventoryItem.None)
            throw new InvalidDataException("An existing item cannot fill another slot or lose its upgrade.");
    }
}
