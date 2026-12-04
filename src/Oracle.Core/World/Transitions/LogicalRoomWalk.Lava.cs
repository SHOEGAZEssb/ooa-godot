namespace Oracle.Core;

public sealed partial class LogicalRoomWalk
{
    private LavaFall? _lavaFall;
    public LavaFallPhase LavaPhase => _lavaFall?.Phase ?? LavaFallPhase.None;
    public int LavaVisualFrame => _lavaFall?.Frame ?? 0;

    /// <summary>Enable the shared top-down recovery over a ROM-classified lava tile.</summary>
    public void EnableLavaFall(LavaFallTiming timing) => _lavaFall = timing.CreateFall();

    private bool TickLavaFall(bool airborne)
    {
        if (_lavaFall is not { } lava || Room.SideView)
            return false;
        if (lava.Phase == LavaFallPhase.None)
        {
            if (airborne || ControlsLocked || Pit?.ControlsLocked == true || Vitality.Health == 0 ||
                Room.Terrain.At(RoomTerrain.TileUnder(Position)) != LinkTerrain.Lava)
                return false;
            lava.Begin(Vitality);
        }
        else
        {
            Position = lava.Advance(Position, _checkpoint, Vitality);
            if (lava.Phase == LavaFallPhase.Recovering)
                Facing = _floorEntranceFacing;
        }
        PoseAngle = 0xff;
        ControlsLocked = true;
        return true;
    }
}
