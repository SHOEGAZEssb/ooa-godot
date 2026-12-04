using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private static readonly StringName EquipmentAction = "logical_equipment";
    private EquipmentMenu? _equipmentMenu;
    private Texture2D? _equipmentField;
    private readonly Dictionary<InventoryItem, Texture2D> _equipmentIcons = [];

    internal void EnableImportedEquipment(EquipmentMenuRules rules, Stream artwork)
    {
        using var reader = new BinaryReader(artwork, System.Text.Encoding.UTF8, leaveOpen: true);
        if (!reader.ReadBytes(5).AsSpan().SequenceEqual("OREV\x02"u8) || reader.ReadByte() != (byte)_game)
            throw new InvalidDataException("Invalid equipment artwork header.");
        var count = reader.ReadByte();
        _equipmentField = ReadRgbTexture(reader, 160, 104);
        for (var index = 0; index < count; index++)
            _equipmentIcons.Add((InventoryItem)reader.ReadByte(), ReadRgbTexture(reader, 24, 16));
        if (reader.BaseStream.ReadByte() >= 0)
            throw new InvalidDataException("Unexpected bytes after the equipment art.");
        _equipmentMenu = new(_walk.Inventory, rules);
        Bind(EquipmentAction, Key.Enter, JoyButton.Start);
    }

    internal void SeedEquipmentFixture()
    {
        foreach (var item in new[] { InventoryItem.Sword, InventoryItem.Feather, InventoryItem.Boomerang,
                     InventoryItem.Shovel, InventoryItem.Bracelet, InventoryItem.Bomb })
            _walk.Inventory.Grant(item, 1);
    }

    private bool TickEquipment()
    {
        if (_equipmentMenu is not { } menu)
            return false;
        if (Input.IsActionJustPressed(EquipmentAction))
        {
            if (!OpeningMenusAvailable)
            {
                GD.Print($"ORACLE_PLAY_MENU_LOCKED {_game} {_walk.Room.Address} Equipment");
                return false;
            }
            if (menu.IsOpen)
            {
                menu.Close();
                _ringEquipment?.Close();
                GD.Print($"LOGICAL_ROOM_EQUIPMENT_CLOSED {_game} {_walk.Room.Address} B={_walk.Inventory.B} A={_walk.Inventory.A}");
            }
            else if (!_walk.ControlsLocked && _walk.Scrolling is null && _walk.ActiveMinecart is null && _activeItemText is null)
            {
                menu.Open();
                GD.Print($"LOGICAL_ROOM_EQUIPMENT_OPEN {_game} {_walk.Room.Address}");
            }
            QueueRedraw();
            return true;
        }
        if (!menu.IsOpen)
            return false;
        if (_ringEquipment is { } ringPage && Input.IsActionJustPressed(MapAction))
        {
            if (ringPage.IsOpen)
                ringPage.Close();
            else
                ringPage.Open();
            GD.Print($"LOGICAL_ROOM_RING_PAGE {_game} {_walk.Room.Address} opened={ringPage.IsOpen} box={ringPage.Level}");
            QueueRedraw();
            return true;
        }
        var directions = DPad.None;
        foreach (var (action, mask) in Directions)
            if (Input.IsActionJustPressed(action))
                directions |= mask;
        var items = (Input.IsActionJustPressed(ItemA) ? ItemButtons.A : ItemButtons.None)
            | (Input.IsActionJustPressed(ItemB) ? ItemButtons.B : ItemButtons.None);
        if (_ringEquipment is { IsOpen: true } activeRingPage)
        {
            TickRingEquipment(activeRingPage, directions, items);
            QueueRedraw();
            return true;
        }
        menu.Tick(directions, items);
        if (items != ItemButtons.None)
            GD.Print($"LOGICAL_ROOM_EQUIPMENT_SWAP {_game} slot={menu.Cursor} B={_walk.Inventory.B} A={_walk.Inventory.A}");
        QueueRedraw();
        return true;
    }

    private bool DrawEquipment()
    {
        if (_equipmentMenu is not { IsOpen: true } menu || _equipmentField is not { } field)
            return false;
        if (_ringEquipment is { IsOpen: true } rings)
            return DrawRingEquipment(rings);
        DrawTexture(field, new Vector2(0, 16));
        DrawStartupPresentation(Vector2.Zero);
        for (var index = 0; index < _walk.Inventory.Storage.Length; index++)
        {
            var position = Slot(index);
            if (_equipmentIcons.TryGetValue(_walk.Inventory.Storage[index], out var icon))
                DrawTexture(icon, position);
            if (index == menu.Cursor)
                DrawRect(new Rect2(position - Vector2.One * 2, new Vector2(28, 20)), new Color(0.13f, 0.41f, 0.75f), false);
        }
        DrawString(ThemeDB.FallbackFont, new Vector2(0, -8), $"{_game} • equipment", fontSize: 12);
        DrawString(ThemeDB.FallbackFont, new Vector2(0, 142), $"B: {_walk.Inventory.B}   A: {_walk.Inventory.A}", fontSize: 10);
        DrawString(ThemeDB.FallbackFont, new Vector2(0, 154), _ringEquipment is null ? "X / Z: equip • Enter: back" : "X / Z: equip • M: Ring Box • Enter: back", fontSize: 10);
        return true;

        static Vector2 Slot(int index) => new(24 + (index & 3) * 32, 24 + (index >> 2) * 24);
    }
}
