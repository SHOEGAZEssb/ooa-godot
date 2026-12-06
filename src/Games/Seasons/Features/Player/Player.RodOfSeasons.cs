namespace Oracles;

public partial class Player
{
    private SeasonsPlayerWorld? SeasonsItems => _world as SeasonsPlayerWorld;
    internal bool IsUsingRodOfSeasons => SeasonsItems?.RodOfSeasonsActive == true;
    private void ClearRodParent() => SeasonsItems?.ClearRodOfSeasonsParent();
    private void UpdateRodParent() => SeasonsItems?.UpdateRodOfSeasonsParent();

    internal bool AdmitItemOverRod(SeasonsPlayerWorld world, int id)
    {
        if (!IsUsingRodOfSeasons || id is <= 0 or >= 0x20) return true;
        var usage = _parentItemUsage.Item(id);
        if (usage.Selector == 4) return false;
        if (usage.Selector != 3) return true;
        if (usage.Enabled < _inventory.RuntimeState.ReadWramByte(0xd200)) return false;
        world.ClearRodOfSeasonsParent();
        return true;
    }

    internal void StartRodOfSeasonsAction(SeasonsPlayerWorld world, Vector2 input, bool primaryButton)
    {
        if (!_inventory.HasTreasure(TreasureId.RodOfSeasons) ||
            IsUsingHarp || IsCarryingObject) return;
        Span<ParentItemSlotState> slots = stackalloc ParentItemSlotState[4];
        slots.Clear();
        CollectFreeItemParents(slots);
        int current = _inventory.RuntimeState.ReadWramByte(0xd201);
        if (current != 0 && (IsUsingItem || _world.BombParentActive || _world.BraceletParentActive))
            slots[0] = new((byte)(IsUsingRodOfSeasons ? _inventory.RuntimeState.ReadWramByte(0xd200) :
                current is TreasureId.Punch or TreasureId.BiggoronSword ? 0xff : _parentItemUsage.Item(current).Enabled), (byte)current);
        int primary = _inventory.EquippedA;
        if (!primaryButton && primary is > 0 and < 0x20 && Input.IsActionJustPressed("attack"))
        {
            var usage = _parentItemUsage.Item(primary);
            if (usage.Selector == 3 && usage.Enabled > slots[0].Enabled)
                slots[0] = new((byte)usage.Enabled, (byte)primary);
        }
        if (_parentItemUsage.ChooseSlot(TreasureId.RodOfSeasons, slots) != 2) return;
        if (_world.SwordDisabled || _world.SwordJinxed) { _world.PlaySound(SoundId.SndError); return; }
        CancelSwordAttack(); CancelShovelAction(); CancelPunchAction();
        world.ClearRodOfSeasonsParent();
        if (input.LengthSquared() > 0.01f) UpdateFacing(input);
        world.BeginRodOfSeasons(this);
        ParentItemButtons.SetAction(_inventory.RuntimeState, 2, primaryButton ? "attack" : "item");
        _walking = false;
        QueueRedraw();
    }
}
