namespace Oracles;

public partial class Player
{
    private AgesPlayerWorld? AgesItems => _world as AgesPlayerWorld;
    internal bool CanBeginSwitchHook => !IsUsingItem || IsUsingSomaria;
    public bool IsUsingSwitchHook => AgesItems?.SwitchHookActive == true;
    internal bool IsUsingSomaria => AgesItems?.SomariaActive == true;
    private void CancelSomaria() => AgesItems?.CancelSomaria();
    private void InterruptSwitchHook(bool discard) => AgesItems?.InterruptSwitchHook(discard);
    private void UpdateSwitchHookParent() => AgesItems?.UpdateSwitchHookParent(this);
    private void UpdateSomariaParent() => AgesItems?.UpdateSomariaParent();

	internal void StartSomariaAction(AgesPlayerWorld world, Vector2 input, bool primaryInputSuppressed, bool braceletParentAtInput)
	{
		// A playing instrument sets wcc95 bit7 before checkUseItems, which
		// skips both input allocations while continuing existing parents.
		if (!_inventory.HasTreasure(TreasureId.CaneOfSomaria) || IsCarryingObject || IsUsingHarp || IsUsingBiggoron) return;
		int current=IsUsingSwitchHook?TreasureId.SwitchHook:
			IsAttacking?TreasureId.Sword:IsUsingSeedShooter?TreasureId.Shooter:
			_world.BombParentActive?TreasureId.Bombs:IsUsingShovel?TreasureId.Shovel:
			braceletParentAtInput?TreasureId.Bracelet:
			IsUsingPunch?TreasureId.Punch:IsUsingSomaria?TreasureId.CaneOfSomaria:0;
		Span<ParentItemSlotState> slots=stackalloc ParentItemSlotState[4];
		slots.Clear();
		if(current!=0) slots[0]=new((byte)_parentItemUsage.Item(current).Enabled,(byte)current);
		// checkUseItems allocates A and then B before either parent updates.
		// A's higher-priority reservation still rejects B-Cane when A's state0
		// subsequently clears itself (for example, an empty Bomb or Shooter).
		int primary = _inventory.EquippedA;
		if (!primaryInputSuppressed && _inventory.EquippedB == TreasureId.CaneOfSomaria &&
			primary is > 0 and < 0x20)
		{
			var usage = _parentItemUsage.Item(primary);
			bool pressed = usage.JustPressed ? Input.IsActionJustPressed("attack") : Input.IsActionPressed("attack");
			if (pressed && usage.Selector == 3 && usage.Enabled > slots[0].Enabled)
				slots[0] = new((byte)usage.Enabled, (byte)primary);
		}
		if(_parentItemUsage.ChooseSlot(TreasureId.CaneOfSomaria,slots)!=2) return;
		CancelPunchAction();
		if(input.LengthSquared()>0.01f) UpdateFacing(input);
		bool underwater=_world.Underwater || _world.SideScrolling &&
			HasMermaidSuit &&
			(_world.SideScrollActiveTiles.ActiveType&SideScrollTileType.Water)!=0;
		world.BeginSomaria(this,underwater);
		_walking=false;
		QueueRedraw();
	}
}
