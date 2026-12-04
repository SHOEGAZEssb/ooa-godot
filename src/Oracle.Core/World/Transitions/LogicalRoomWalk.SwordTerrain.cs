namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    /// <summary>Tile contacted by the previous weapon update, before any replacement.</summary>
    public SwordTerrainHit? SwordTerrainContact { get; private set; }

    private SwordTerrainHit? _lastSwordTerrainContact;

    private void TickSwordTerrain(int previousTapPhase, int previousSpinTick, WalkingPosition position)
    {
        if (Vitality.Knockback != 0 || Pit?.ControlsLocked == true)
            return;

        int? direction = null;
        var duringSpin = false;
        if (_swordSpin is { } spin && previousSpinTick >= 0)
        {
            if (previousSpinTick == spin.SpinTicks - 1 && Sword.SpinningTick == -1)
                direction = SwordTerrainCuts.Center;
            else if (Sword.SpinningTick > 0 &&
                spin.RotationAt(Facing, Sword.SpinningTick) != spin.RotationAt(Facing, previousSpinTick))
            {
                direction = spin.RotationAt(Facing, Sword.SpinningTick);
                duringSpin = true;
            }
        }
        else if (Sword.Active && Sword.Phase == SwordTerrainCuts.StrikePhase && previousTapPhase != Sword.Phase)
            direction = Facing * 2;

        if (direction is int hit && _terrainCuts?.Invoke(Room) is { } terrain)
        {
            SwordTerrainContact = terrain.Probe(_tiles, position, hit, duringSpin,
                _loot.Enabled && _loot.HasRules && (warps.Game == Game.Ages || Room.Address.Group == 0)
                    ? (selector, at) => _loot.RollTerrain(selector, at, _tiles, Room.Terrain) : null, _gashaGrowth.Mature,
                replace: Room.Outdoors || previousSpinTick >= 0);
            // Native interaction logic reads the last probe, including the opening tap
            // until the first rotating probe arrives. Only a live spin can count it.
            _lastSwordTerrainContact = SwordTerrainContact;
        }

    }
}
