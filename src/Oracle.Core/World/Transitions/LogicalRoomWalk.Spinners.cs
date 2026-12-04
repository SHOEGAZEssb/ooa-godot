namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private Func<LayoutAddress, IEnumerable<DungeonSpinnerPlacement>>? _findSpinners;
    private DungeonSpinnerRules? _spinnerRules;
    private DungeonSpinner[] _dungeonSpinners = [];
    private DungeonSpinner? _activeSpinner;
    private byte _spinnerDungeon = 0xff;
    private byte _spinnerColors;

    public IReadOnlyList<DungeonSpinner> DungeonSpinners => _dungeonSpinners;

    public void EnableDungeonSpinners(DungeonSpinnerRules rules, Func<LayoutAddress, IEnumerable<DungeonSpinnerPlacement>> find)
    {
        (_spinnerRules, _findSpinners) = (rules, find);
        EnterDungeonSpinners();
    }

    private void EnterDungeonSpinners()
    {
        _activeSpinner = null;
        if (_spinnerRules is not { } rules || _findSpinners is not { } find)
            return;
        if (_spinnerDungeon != Room.DungeonIndex)
        {
            _spinnerDungeon = Room.DungeonIndex;
            _spinnerColors = rules.InitialMask(_spinnerDungeon);
        }
        _dungeonSpinners = _spinnerDungeon == 0xff ? [] : find(Room.Address)
            .Select(placement => new DungeonSpinner(placement, rules, (_spinnerColors & placement.Mask) != 0)).ToArray();
    }

    private void ObserveDungeonSpinners()
    {
        var eligible = _activeSpinner is null && Vitality.Health > 0 && Vitality.Knockback == 0 &&
            Pit?.ControlsLocked != true && _bracelet?.OwnsAction != true &&
            Room.Terrain.At(RoomTerrain.TileUnder(Position)) == LinkTerrain.Normal;
        foreach (var spinner in _dungeonSpinners)
        {
            spinner.Observe(Position, eligible);
            if (spinner.Active)
            {
                _activeSpinner = spinner;
                eligible = false;
            }
        }
    }

    private bool TickDungeonSpinner()
    {
        if (_activeSpinner is not { } spinner)
            return false;
        ControlsLocked = true;
        foreach (var other in _dungeonSpinners)
            if (other != spinner)
                other.Observe(Position, eligible: false);
        Sword.Tick(false, available: false);
        var facing = Facing;
        Position = spinner.Advance(Position, ref facing, out var movement);
        Facing = facing;
        PoseAngle = movement;
        if (!spinner.Active)
        {
            _spinnerColors ^= spinner.Placement.Mask;
            _activeSpinner = null;
        }
        return true;
    }
}
