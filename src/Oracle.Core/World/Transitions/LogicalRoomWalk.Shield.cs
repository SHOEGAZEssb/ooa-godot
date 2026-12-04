namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    /// <summary>Projected guard when Link holds the equipped ordinary wooden shield on the ground.</summary>
    public ShieldGuard? RaisedShield { get; private set; }

    private void UpdateShield(ItemButtons items)
    {
        var usable = !ControlsLocked && !InSideView && (Room.Tileset.Flags & 0x40) == 0 &&
            Swimming == FlipperStage.Dry && _featherJump is null && Vitality.Health > 0 &&
            Vitality.Knockback == 0 && !Sword.LocksMovement && _bracelet?.OwnsAction != true &&
            !BombOwnsAction && Boomerang is null && !_rangedStance.OwnsMovement && ShovelFrame is null;
        RaisedShield = ShieldGuard.FromInput(Inventory, items, Position, Facing, usable);
    }
}
