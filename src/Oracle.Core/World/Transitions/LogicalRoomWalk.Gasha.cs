namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private const byte PlantedSoil = 0xf5;
    private RoomObjectCatalog? _gashaObjects;
    private Func<LogicalRoomGround, RoomFloorMap?>? _gashaFloor;
    private byte _gashaMode;
    private ushort _plantedGashaSpots;
    private GashaSpot[] _roomGashaSpots = [];
    private GashaSpot? _gashaUnderChoice;
    private NativeChoicePrompt? _gashaChoice;
    private NativeTextbox? _gashaNoSeeds;

    private readonly record struct GashaSpot(byte Id, byte X, byte Y)
    {
        internal byte Tile => (byte)((Y & 0xf0) | X >> 4);
        internal int Mask => 1 << Id;
        internal bool CanReach(WalkingPosition position, byte facing) => AButtonReach.Contains(position, facing, X, Y, 10, 10);
    }

    public NativeTextbox? GashaText => _gashaUnderChoice is not null ? _gashaChoice?.Introduction
        : _gashaNoSeeds?.IsOpen == true ? _gashaNoSeeds : null;
    public NativeChoicePrompt? GashaPrompt => _gashaUnderChoice is not null ? _gashaChoice : null;
    private bool GashaTextActive => _gashaUnderChoice is not null || _gashaNoSeeds?.IsOpen == true;

    /// <summary>Admit original soft-soil spots by object subtype and live metatile.</summary>
    public void EnableGashaPlanting(RoomObjectCatalog objects, byte mode, Func<LogicalRoomGround, RoomFloorMap?> floor,
        NativeChoicePrompt choice, NativeTextbox noSeeds)
    {
        (_gashaObjects, _gashaMode, _gashaFloor, _gashaChoice, _gashaNoSeeds) = (objects, mode, floor, choice, noSeeds);
        EnterGashaSoil();
    }

    private void EnterGashaSoil()
    {
        _gashaUnderChoice = null;
        _roomGashaSpots = !Room.Outdoors || _gashaObjects is null ? [] :
            _gashaObjects.Select(Room.Address.Group, Room.Address.Index, _gashaMode)
                .Where(o => o is { Kind: RoomObjectKind.PositionedInteraction, Id: 0xb6, Subtype: < 16 })
                .Select(o => new GashaSpot(o.Subtype, o.X, o.Y)).ToArray();
        RestorePlantedGashaSoil(_tiles);
    }

    internal void RestorePlantedGashaSoil(RoomTileState tiles)
    {
        foreach (var spot in _roomGashaSpots)
            if ((_plantedGashaSpots & spot.Mask) != 0 && IsExposedSoil(spot, tiles))
                tiles.Replace(spot.Tile, PlantedSoil, 0);
    }

    private bool IsExposedSoil(GashaSpot spot, RoomTileState tiles)
    {
        var emptySoil = warps.Game == Game.Ages ? 0xd2 : 0xe0;
        return _gashaFloor?.Invoke(Room) is { } floor &&
            (spot.Tile & 15) < floor.Layout.Width && (spot.Tile >> 4) < floor.Layout.Height &&
            tiles.MetatileOr(spot.Tile, floor.Layout.TileAt(spot.Tile & 15, spot.Tile >> 4)) == emptySoil;
    }

    private bool TryStartGashaPlanting()
    {
        if (ControlsLocked || _bracelet?.OwnsAction == true || Bomb?.Held == true)
            return false;
        foreach (var spot in _roomGashaSpots)
        {
            if ((_plantedGashaSpots & spot.Mask) != 0 || !spot.CanReach(Position, (byte)Facing) || !IsExposedSoil(spot, _tiles))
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
                if (yes && IsExposedSoil(spot, _tiles) && Inventory.TrySpendGashaSeed())
                {
                    _plantedGashaSpots |= (ushort)spot.Mask;
                    _tiles.Replace(spot.Tile, PlantedSoil, 0);
                }
            }
        }
        else
            _gashaNoSeeds!.Tick((pressed & 3) != 0, (pressed & 0xf0) != 0, frame);
        return true;
    }
}
