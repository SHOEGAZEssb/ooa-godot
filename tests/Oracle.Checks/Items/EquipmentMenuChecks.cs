using System.Security.Cryptography;
using Oracle.Core;

internal static class EquipmentMenuChecks
{
    internal static void Verify(string directory)
    {
        const string expected = "8da465269a4c227f537ce842c18cd18077c34d5ea4607eb0c0390dcd64ab9429";
        ReadOnlySpan<byte> commands = [0x20, 0x10, 0x80, 2, 0x40, 0x10, 1, 0x10, 3, 0x10, 2, 0x20, 0x10, 0x21, 0x20, 0x12];
        foreach (var game in new[] { Game.Ages, Game.Seasons })
        {
            var name = game.ToString().ToLowerInvariant();
            using var rules = File.OpenRead(Path.Combine(directory, name + ".orem"));
            var inventory = new ItemInventory();
            foreach (var item in new[] { InventoryItem.Sword, InventoryItem.Feather, InventoryItem.Boomerang,
                         InventoryItem.Shovel, InventoryItem.Bracelet, InventoryItem.Bomb })
                inventory.Grant(item, 1);
            var menu = new EquipmentMenu(inventory, EquipmentMenuRules.Read(rules, game));
            menu.Open();
            using var output = new MemoryStream();
            foreach (var input in commands)
            {
                menu.Tick((DPad)(input & 0xf0), (ItemButtons)(input & 3));
                output.WriteByte((byte)menu.Cursor);
                output.WriteByte((byte)inventory.B);
                output.WriteByte((byte)inventory.A);
                foreach (var item in inventory.Storage)
                    output.WriteByte((byte)item);
            }
            var hash = Convert.ToHexString(SHA256.HashData(output.ToArray())).ToLowerInvariant();
            if (hash != expected)
                throw new InvalidDataException($"{game} native equipment sequence differs: {hash}.");
            var cursor = menu.Cursor;
            var equipped = inventory.A;
            menu.Close();
            menu.Tick(DPad.Left, ItemButtons.A);
            menu.Open();
            if (cursor != menu.Cursor || equipped != inventory.A)
                throw new InvalidDataException("A closed menu accepted input or lost its native cursor.");
            if (!inventory.IsHeld(inventory.B, ItemButtons.B) && inventory.B != InventoryItem.None)
                throw new InvalidDataException("The selected item was not available on the gameplay button.");
        }
    }
}
