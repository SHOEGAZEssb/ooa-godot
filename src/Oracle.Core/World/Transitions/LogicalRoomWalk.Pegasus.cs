namespace Oracle.Core;

public enum SatchelSeed : byte { Ember = 0, Pegasus = 2, Gale = 3, Mystery = 4 }

public sealed partial class LogicalRoomWalk
{
    private PegasusMotion? _pegasus;
    public SatchelSeed SelectedSatchelSeed { get; private set; }
    public int PegasusSeeds { get; private set; }
    public int PegasusTime { get; private set; }

    /// <summary>Bind the native speed tables for the awarded Pegasus boost.</summary>
    public void EnablePegasusMotion(PegasusMotion motion) => _pegasus = motion;

    /// <summary>Set the seed used by the Satchel, independently of ranged equipment.</summary>
    public void SelectSatchelSeed(SatchelSeed selection)
    {
        if (selection is not (SatchelSeed.Ember or SatchelSeed.Pegasus or SatchelSeed.Gale or SatchelSeed.Mystery))
            throw new ArgumentOutOfRangeException(nameof(selection));
        SelectedSatchelSeed = selection;
    }

    /// <summary>Load the number of Pegasus Seeds carried by Link.</summary>
    public void SetPegasusSeeds(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        PegasusSeeds = count;
    }

    private void TickPegasus(ItemButtons pressed)
    {
        if (_transition is not null || DoorwayActive || Room.SideView)
            return;
        // The native normal update decrements the same 16-bit counter twice without a ring.
        PegasusTime = Math.Max(0, PegasusTime - 2);
        if (PegasusTime != 0 || _pegasus is not { } motion || PegasusSeeds == 0 ||
            SelectedSatchelSeed != SatchelSeed.Pegasus || !Inventory.IsHeld(InventoryItem.SeedSatchel, pressed) ||
            ControlsLocked || Sword.LocksMovement || Vitality.Health == 0 || Vitality.Knockback != 0 ||
            Swimming != FlipperStage.Dry || _featherJump is not null || _bracelet?.OwnsAction == true || BombOwnsAction)
            return;
        PegasusTime = motion.Duration;
        PegasusSeeds--;
    }

    private ReadOnlySpan<byte> GroundBoost(WalkingPosition position)
        => PegasusTime > 0 && _pegasus is { } motion
            ? motion.Velocity(Room.Terrain.At(RoomTerrain.TileUnder(position))) : [];
}
