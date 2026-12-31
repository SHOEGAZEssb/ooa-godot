
namespace Oracles;

public partial class Player
{
    private bool InstrumentParentActive => _inventory is not null && _inventory.RuntimeState.ReadWramByte(0xd500) != 0 &&
        _inventory.RuntimeState.ReadWramByte(0xd501) is TreasureId.Harp or TreasureId.Flute;
    internal int ShieldParentButton => ShieldParentActive ? ParentItemButtons.Read(_inventory.RuntimeState, 5) : 0;
    internal bool ShieldParentInitialized
    {
        get => _inventory.RuntimeState.ReadWramByte(0xd504) != 0;
        private set => _inventory.RuntimeState.SetWramByte(0xd504, value ? (byte)1 : (byte)0);
    }
    private bool ShieldParentActive => _inventory.RuntimeState.ReadWramByte(0xd500) != 0 &&
        _inventory.RuntimeState.ReadWramByte(0xd501) == TreasureId.Shield;

    private void AdmitParentItem5(bool primarySuppressed)
    {
        if (_itemAllocationBlockedThisUpdate || _world.ItemUsageDisabled || _activeTransformation != 0 ||
            TopDownSwimming || IsUsingHarp) return;
        if (!primarySuppressed) CheckButton(_inventory.EquippedA, 1, "attack");
        if (!SecondaryItemAllocationSuppressed) CheckButton(_inventory.EquippedB, 2, "item");

        void CheckButton(int id, int button, string action)
        {
            if (id is <= 0 or >= 0x20) return;
            var usage = _parentItemUsage.Item(id);
            if (usage.Selector == 5 && (usage.JustPressed ? Input.IsActionJustPressed(action) : Input.IsActionPressed(action)))
                TryAllocateParentItem5(id, button);
        }
    }

    private bool TryAllocateParentItem5(int id, int button)
    {
        var memory = _inventory.RuntimeState;
        if (memory.ReadWramByte(0xd500) != 0 || _parentItemUsage.Item(id).Selector != 5) return false;
        memory.SetWramByte(0xd500, (byte)_parentItemUsage.Item(id).Enabled);
        memory.SetWramByte(0xd501, (byte)id);
        ParentItemButtons.Set(memory, 5, button);
        return true;
    }

    private void ClearParentItem5(int id)
    {
        var memory = _inventory.RuntimeState;
        if (memory.ReadWramByte(0xd501) != id) return;
        for (int offset = 0; offset < 0x40; offset++) memory.SetWramByte(0xd500 + offset, 0);
    }

    private void ClearCapeParents()
    {
        for (int index = 0; index < _capeParents.Length; index++)
            if (_capeParents[index].HasValue) ParentItemButtons.Set(_inventory.RuntimeState, index + 3, 0);
        Array.Clear(_capeParents);
    }

    // Existing managed parent owners supplement the animation/WRAM claims.
    // Share this allocation view with button reassignment and diagnostics.
    internal void CollectLiveParentSlots(Span<ParentItemSlotState> parents)
    {
        CollectFreeItemParents(parents);
        var memory = _inventory.RuntimeState;
        bool fixedParent = IsAttacking || _forcedSwordParentInitializing || IsUsingShovel || IsUsingPunch ||
            IsUsingSeedShooter || IsUsingSwitchHook || IsUsingSomaria || IsUsingBiggoron || IsUsingRodOfSeasons ||
            _world.BombParentActive || _world.BraceletParentActive;
        int id = memory.ReadWramByte(0xd201);
        if (fixedParent && id != 0)
        {
            // The common bomb/bracelet handlers retain the original table
            // priority in the enabled byte throughout their parent lifetime.
            byte enabled = id switch
            {
                TreasureId.Bombs or TreasureId.Bracelet or TreasureId.Shovel or TreasureId.Shooter or TreasureId.CaneOfSomaria => (byte)_parentItemUsage.Item(id).Enabled,
                // switchHookParent state0 raises the priority to $ff.
                TreasureId.SwitchHook or TreasureId.Punch => 0xff,
                TreasureId.Sword => (byte)(NativeSwordParentEnabled ?? 1),
                _ => 1
            };
            parents[0] = new(enabled, (byte)id);
        }
        parents[3] = new(memory.ReadWramByte(0xd500), memory.ReadWramByte(0xd501));
    }

    internal int? NativeSeedParentState(int slot, int id)
    {
        if (_seedParentId == id && _seedSatchelParentSlot == slot) return 1;
        if (id == TreasureId.SeedSatchel && _pendingSeedSatchelSlot == slot) return 0;
        return null;
    }

    internal void ReassignNativeParentButtons()
    {
        Span<ParentItemSlotState> parents = stackalloc ParentItemSlotState[4];
        CollectLiveParentSlots(parents);
        ParentItemButtons.Reassign(_inventory.RuntimeState, parents, _inventory.EquippedA, _inventory.EquippedB);
    }
}
