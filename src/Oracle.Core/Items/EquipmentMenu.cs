namespace Oracle.Core;

/// <summary>Shared selection and button reassignment on the ordinary equipment screen.</summary>
public sealed class EquipmentMenu(ItemInventory inventory, EquipmentMenuRules rules)
{
    public int Cursor { get; private set; }
    public bool IsOpen { get; private set; }

    public void Open() => IsOpen = true;
    public void Close() => IsOpen = false;

    /// <summary>Apply a menu input edge. Native B has priority over A and either beats cursor movement.</summary>
    public void Tick(DPad directions, ItemButtons buttons)
    {
        if (!IsOpen)
            return;
        var equip = (buttons & ItemButtons.B) != 0 ? ItemButtons.B
            : (buttons & ItemButtons.A) != 0 ? ItemButtons.A : ItemButtons.None;
        if (equip != ItemButtons.None)
        {
            inventory.Equip(Cursor, equip);
            return;
        }
        var input = (byte)directions >> 4;
        for (var index = 0; index < 4; index++)
            if ((input & (1 << index)) != 0)
            {
                Cursor = (Cursor + rules.Offset(index)) & (rules.Capacity - 1);
                break;
            }
    }
}
