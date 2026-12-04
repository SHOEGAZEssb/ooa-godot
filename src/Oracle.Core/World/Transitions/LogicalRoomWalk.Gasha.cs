namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private const byte PlantedSoil = 0xf5;
    private RoomObjectCatalog? _gashaObjects;
    private Func<LogicalRoomGround, RoomFloorMap?>? _gashaFloor;
    private byte _gashaMode;
    private readonly GashaGrowth _gashaGrowth = new();
    private GashaGrowthRules? _gashaGrowthRules;
    private GashaSpot[] _roomGashaSpots = [];
    private readonly List<GashaNut> _gashaNuts = [];
    public IReadOnlyList<GashaNut> GashaNuts => _gashaNuts;
    private GashaSpot? _gashaUnderChoice;
    private NativeChoicePrompt? _gashaChoice;
    private NativeTextbox? _gashaNoSeeds;

    private readonly record struct GashaSpot(byte Id, byte X, byte Y)
    {
        internal byte Tile => (byte)((Y & 0xf0) | X >> 4);
        internal bool CanReach(WalkingPosition position, byte facing) => AButtonReach.Contains(position, facing, X, Y, 10, 10);
    }

    public NativeTextbox? GashaText => _gashaUnderChoice is not null ? _gashaChoice?.Introduction
        : _gashaNoSeeds?.IsOpen == true ? _gashaNoSeeds : null;
    public NativeChoicePrompt? GashaPrompt => _gashaUnderChoice is not null ? _gashaChoice : null;
    private bool GashaTextActive => _gashaUnderChoice is not null || _gashaNoSeeds?.IsOpen == true;

    /// <summary>Admit original soft-soil spots by object subtype and live metatile.</summary>
    public void EnableGashaPlanting(RoomObjectCatalog objects, byte mode, Func<LogicalRoomGround, RoomFloorMap?> floor,
        NativeChoicePrompt choice, NativeTextbox noSeeds, GashaGrowthRules? growth = null)
    {
        (_gashaObjects, _gashaMode, _gashaFloor, _gashaChoice, _gashaNoSeeds) = (objects, mode, floor, choice, noSeeds);
        _gashaGrowthRules = growth;
        EnterGashaSoil();
    }

    private void EnterGashaSoil()
    {
        _gashaUnderChoice = null;
        _roomGashaSpots = GashaSpotsIn(Room).ToArray();
        RestorePlantedGashaSoil(_tiles);
        ReleaseGashaNuts();
        if (_gashaGrowthRules?.Nut is not { } nut)
            return;
        foreach (var spot in _roomGashaSpots)
        {
            if (!_gashaGrowth.ReachedThreshold(spot.Id, nut.RequiredKills))
                continue;
            var slot = _loot.PartSlots.Reserve();
            if (slot < 0)
                break;
            _gashaNuts.Add(new(spot.Id, new(unchecked((ushort)((spot.X + nut.OffsetX) << 8)),
                unchecked((ushort)((spot.Y + nut.OffsetY) << 8)))) { PartSlot = slot });
        }
    }

    private void ReleaseGashaNuts()
    {
        foreach (var nut in _gashaNuts)
            _loot.PartSlots.Release(nut.PartSlot);
        _gashaNuts.Clear();
    }

    private IEnumerable<GashaSpot> GashaSpotsIn(LogicalRoomGround room) => !room.Outdoors || _gashaObjects is null ? [] :
        _gashaObjects.Select(room.Address.Group, room.Address.Index, _gashaMode)
            .Where(o => o is { Kind: RoomObjectKind.PositionedInteraction, Id: 0xb6, Subtype: < GashaGrowth.SpotCount })
            .Select(o => new GashaSpot(o.Subtype, o.X, o.Y));

    internal void RestorePlantedGashaSoil(RoomTileState tiles) => RestorePlantedGashaSoil(Room, tiles, _roomGashaSpots);

    private void RestorePlantedGashaSoil(LogicalRoomGround room, RoomTileState tiles, IEnumerable<GashaSpot> spots)
    {
        foreach (var spot in spots)
        {
            if (!_gashaGrowth.IsPlanted(spot.Id) || !IsExposedSoil(spot, tiles, room))
                continue;
            if (_gashaGrowthRules is { } growth && _gashaGrowth.ReachedThreshold(spot.Id, growth.RequiredKills) &&
                (spot.Tile >> 4) > 0 && (spot.Tile & 15) < 9)
                growth.PlaceTree(tiles, spot.Tile);
            else
                tiles.Replace(spot.Tile, PlantedSoil, 0);
        }
    }

    private bool IsExposedSoil(GashaSpot spot, RoomTileState tiles, LogicalRoomGround room)
    {
        var emptySoil = _gashaGrowthRules?.EmptySoil ?? (warps.Game == Game.Ages ? 0xd2 : 0xe0);
        return _gashaFloor?.Invoke(room) is { } floor &&
            (spot.Tile & 15) < floor.Layout.Width && (spot.Tile >> 4) < floor.Layout.Height &&
            tiles.MetatileOr(spot.Tile, floor.Layout.TileAt(spot.Tile & 15, spot.Tile >> 4)) == emptySoil;
    }

    /// <summary>Restore plot progress before the first gameplay update.</summary>
    public void RestoreGashaPlots(ushort planted, ReadOnlySpan<byte> killCounters)
    {
        if (_frame != 0)
            throw new InvalidOperationException("Gasha progress must be restored before gameplay.");
        _gashaGrowth.Restore(planted, killCounters);
        EnterGashaSoil();
    }

    private bool TryStartGashaPlanting()
    {
        if (ControlsLocked || _bracelet?.OwnsAction == true || Bomb?.Held == true)
            return false;
        foreach (var spot in _roomGashaSpots)
        {
            if (_gashaGrowth.IsPlanted(spot.Id) || !spot.CanReach(Position, (byte)Facing) || !IsExposedSoil(spot, _tiles, Room))
                continue;
            if (Inventory.GashaSeeds == 0)
                _gashaNoSeeds!.Open();
            else
            {
                _gashaChoice!.Open();
                _gashaUnderChoice = spot;
            }
            ControlsLocked = true;
            PoseAngle = 0xff;
            return true;
        }
        return false;
    }

    private bool TickGashaText(byte pressed, int frame)
    {
        if (!GashaTextActive)
            return false;
        PoseAngle = 0xff;
        if (_gashaUnderChoice is { } spot)
        {
            if (_gashaChoice!.Tick(pressed, frame) is bool yes)
            {
                _gashaUnderChoice = null;
                if (yes && IsExposedSoil(spot, _tiles, Room) && Inventory.TrySpendGashaSeed())
                {
                    _gashaGrowth.Plant(spot.Id);
                    _tiles.Replace(spot.Tile, PlantedSoil, 0);
                }
            }
        }
        else
            _gashaNoSeeds!.Tick((pressed & 3) != 0, (pressed & 0xf0) != 0, frame);
        return true;
    }
}
