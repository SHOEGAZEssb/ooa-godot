namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private GaleTravelCatalog? _galeDestinations;
    private EmberSeedRules? _galeSeedRules;
    private (LogicalRoomGround Room, byte Tile)? _galeDestination;
    private int _galeFadeOut;
    private int _galeFadeIn;
    private FallingRoomLanding? _galeLanding;

    public SatchelGale? GaleSeed { get; private set; }
    public GaleTravelMenu? GaleMenu { get; private set; }
    public int GaleSeeds { get; private set; }
    public short? GaleElevation => _galeLanding?.Z ?? (GaleSeed?.CarriesLink == true ? GaleSeed.Z : null);
    public bool GaleCollapsed => _galeLanding?.Phase == 2;
    public bool GaleDeparting => _galeDestination is not null;
    public int GaleFade => _galeDestination is not null ? 32 - _galeFadeOut : _galeFadeIn;

    public void EnableGaleTravel(GaleTravelCatalog destinations, EmberSeedRules seedRules)
    {
        (_galeDestinations, _galeSeedRules) = (destinations, seedRules);
        EnableOverworldMap();
    }

    public void SetGaleSeeds(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        GaleSeeds = count;
    }

    public bool ConfirmGaleDestination()
    {
        if (GaleMenu?.Selected is not { } site || admit(site.Room) is not { } target ||
            target.SideView || target.Terrain.At(site.LandingTile) is LinkTerrain.Water or LinkTerrain.Lava or LinkTerrain.Pit or LinkTerrain.WarpPit)
            return false;
        (GaleMenu, GaleSeed) = (null, null);
        _galeDestination = (target, site.LandingTile);
        _galeFadeOut = 32;
        return true;
    }

    public void CancelGaleTravel()
    {
        if (GaleMenu is null)
            return;
        (GaleMenu, GaleSeed) = (null, null);
        _galeLanding = new(Position with { Y = (ushort)(Position.Y + 0x400) }, 0);
    }

    private bool TickGaleTransition()
    {
        if (_galeDestination is not { } && _galeLanding is null)
            return false;
        ControlsLocked = true;
        PoseAngle = 0xff;
        if (_galeDestination is { } destination && --_galeFadeOut == 0)
        {
            _galeDestination = null;
            Position = RoomTileState.CellCenter(destination.Tile);
            Facing = 2;
            AdjacentWalls = 0;
            Enter(destination.Room, null, warpArrivalTile: destination.Tile);
            _enteredWarpTile = destination.Tile;
            _weaponContact.Clear();
            RememberFloorEntrance();
            _galeLanding = new(Position, 0);
            _galeFadeIn = 31;
            return true;
        }
        if (_galeLanding is { } landing)
        {
            landing.Tick();
            Facing = 2;
            Position = landing.Position;
            _galeFadeIn = Math.Max(0, _galeFadeIn - 1);
            if (landing.Complete)
                _galeLanding = null;
        }
        return true;
    }

    private void TickGaleSeed(ItemButtons pressed)
    {
        if (GaleSeed is { } seed)
        {
            seed.Tick(Position, seed.Phase == GaleSeedPhase.Tornado && !ControlsLocked && Swimming == FlipperStage.Dry && _featherJump is null &&
                _bracelet?.OwnsAction != true && Vitality.Health > 0 && Vitality.Knockback == 0 &&
                _galeDestinations?.Open(Room.Address.Group, RoomFlagsAt) is not null);
            if (seed.Phase == GaleSeedPhase.Inactive)
                GaleSeed = null;
            if (seed.CarriesLink)
            {
                Position = seed.Position;
                PoseAngle = 0xff;
                ControlsLocked = true;
                if (seed.Phase == GaleSeedPhase.ChoosingDestination)
                    GaleMenu ??= _galeDestinations!.Open(Room.Address.Group, RoomFlagsAt);
            }
        }
        else if (_galeSeedRules is { } rules && SelectedSatchelSeed == SatchelSeed.Gale && GaleSeeds > 0 &&
            Inventory.IsHeld(InventoryItem.SeedSatchel, pressed) && !ControlsLocked && !Sword.Active &&
            Vitality.Health > 0 && Vitality.Knockback == 0 && Swimming == FlipperStage.Dry &&
            _featherJump is null && _bracelet?.OwnsAction != true && !BombOwnsAction &&
            Room.Terrain.At(RoomTerrain.TileUnder(Position)) == LinkTerrain.Normal &&
            Room.Address.Group == 0 && (warps.Game == Game.Ages ? Room.Outdoors : Room.Tileset.Flags == 1))
        {
            GaleSeeds--;
            GaleSeed = new(Position, rules);
        }
    }
}
