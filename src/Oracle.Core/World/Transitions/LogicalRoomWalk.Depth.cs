namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private const byte DeepWaterMetatile = 0xfc;
    private const byte WaterPollutionCleared = 0x30;
    private UnderwaterSurfaceRules? _underwaterSurfaces;
    private readonly MermaidSwim _mermaidMotion = new();
    private (LogicalRoomGround Room, DirectRoomLanding Landing, DirectRoomFade Fade)? _depthWarp;

    public bool HasMermaidSuit { get; private set; }
    public bool Underwater => warps.Game == Game.Ages && (Room.Tileset.Flags & 0x40) != 0;
    public int DepthFade => _depthWarp?.Fade.WhiteAmount ?? 0;
    public bool DepthTransition => _depthWarp is not null;

    /// <summary>Install the pinned Ages surfacing masks for the ordinary overworld.</summary>
    public void EnableUnderwaterSurfaceRules(UnderwaterSurfaceRules rules) => _underwaterSurfaces = rules;

    /// <summary>Grant the passive swimming upgrade without occupying an item button.</summary>
    public void GrantMermaidSuit()
    {
        if (warps.Game != Game.Ages)
            throw new InvalidOperationException("Only Ages has the Mermaid Suit.");
        HasMermaidSuit = HasFlippers = true;
    }

    private bool TryStartDepthWarp(WalkingPosition position, bool pressedB)
    {
        if (warps.Game != Game.Ages || !Room.Outdoors || Room.DungeonIndex != 0xff ||
            _underwaterSurfaces is not { } rules || EncounterTransitionsLocked ||
            ControlsLocked || Vitality.Knockback != 0 || _warpGround?.Invoke(Room) is not { } ground)
            return false;
        var tile = (byte)RoomTerrain.TileUnder(position);
        if ((tile & 15) >= ground.Layout.Width || tile >> 4 >= ground.Layout.Height)
            return false;
        var kind = _tiles.EffectiveTerrain(Room.Terrain)!.At(tile);
        var group = Room.Address.Group;
        if (Underwater)
        {
            if (!pressedB || group is not (2 or 3) || kind is LinkTerrain.Whirlpool or LinkTerrain.WarpPit ||
                !rules.CanSurface(Room.Address, tile, HasStoryFlag(WaterPollutionCleared)))
                return false;
        }
        else if (!HasMermaidSuit || !Submerged || group is not (0 or 1) ||
            _tiles.MetatileOr(tile, ground.Layout.TileAt(tile & 15, tile >> 4)) != DeepWaterMetatile)
            return false;
        var target = new LayoutAddress((byte)(Underwater ? group - 2 : group + 2), Room.Address.Index);
        if (admit(target) is not { Outdoors: true, DungeonIndex: 0xff } destination ||
            ((destination.Tileset.Flags & 0x40) != 0) == Underwater ||
            _warpGround(destination) is not { } below ||
            (tile & 15) >= below.Layout.Width || tile >> 4 >= below.Layout.Height)
            return false;
        var direction = _warpSurfaces?.ArrivalFacing(below.CollisionIndex, below.Layout.TileAt(tile & 15, tile >> 4)) ?? ScreenEdge.Down;
        _depthWarp = (destination, new(tile, (byte)direction), new DirectRoomFade(stepsPerShade: 1));
        ControlsLocked = true;
        PoseAngle = 0xff;
        return true;
    }

    private bool TickDepthWarp()
    {
        if (_depthWarp is not { } depth)
            return false;
        ControlsLocked = true;
        PoseAngle = 0xff;
        var wasLanded = depth.Fade.Landed;
        depth.Fade.Tick();
        if (!wasLanded && depth.Fade.Landed)
        {
            Position = depth.Landing.Position;
            Facing = depth.Landing.Facing;
            AdjacentWalls = 0;
            Enter(depth.Room, null, warpArrivalTile: depth.Landing.Tile);
            _enteredWarpTile = depth.Landing.Tile;
            _weaponContact.Clear();
            RememberFloorEntrance();
        }
        if (depth.Fade.Complete)
            _depthWarp = null;
        return true;
    }
}
