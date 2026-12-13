namespace Oracles;

public partial class Player
{
    // link.s:linkState09, warpTransition6 and bounceLinkOffTrampolineAfterFalling.
    private enum TrampolinePhase { None, Launch, Ceiling, Stunned, Falling, Rebound }
    private TrampolinePhase _trampolinePhase;
    private const int LaunchSpeedZ = -0x400, LaunchGravity = 0x0c, ReboundSpeedZ = -0x300,
        ArrivalGravity = 0x18, CeilingSpeedZ = -0x100, CeilingShakeFrames = 8;
    private int _reboundAngle;
    internal bool TrampolineActive => _trampolinePhase != TrampolinePhase.None;

    internal void LaunchFromTrampoline(Vector2 center, bool blocked)
    {
        ClearNativeItemParents();
        ClearTopDownAirState();
        SetScriptedPosition(center);
        BeginRoomWarpFall(0);
        _roomWarpFallSpeedZ = LaunchSpeedZ;
        _trampolinePhase = blocked ? TrampolinePhase.Ceiling : TrampolinePhase.Launch;
        _inventory.RuntimeState.SetField("wLinkInAir", 0x81);
    }

    internal void AdvanceTrampoline(int screenY, Action warp, Action<int> shake)
    {
        switch (_trampolinePhase)
        {
            case TrampolinePhase.Launch:
            case TrampolinePhase.Ceiling:
                AdvanceRoomWarpFallAnimation();
                bool wrapped = OracleObjectMath.UpdateSpeedZ(ref _roomWarpFallZFixed, ref _roomWarpFallSpeedZ, LaunchGravity);
                if (!wrapped && RoomWarpFallZ > RoomWarpFallInitialZ(screenY)) break;
                if (_trampolinePhase == TrampolinePhase.Launch)
                {
                    // linkState09 leaves Link above the screen throughout fade-out.
                    // WarpTo clears the source height when the destination loads.
                    warp();
                    return;
                }
                _trampolinePhase = TrampolinePhase.Stunned;
                _roomWarpFallCollapsed = true;
                _roomWarpFallCollapsedCounter = RoomWarpFallCollapsedFrames;
                shake(CeilingShakeFrames);
                break;
            case TrampolinePhase.Stunned:
                if (--_roomWarpFallCollapsedCounter != 0) break;
                // the collapsed pose lasts through the descent. Substate 6
                // selects the fall animation again on contact with the trampoline.
                _roomWarpFallSpeedZ = CeilingSpeedZ;
                _trampolinePhase = TrampolinePhase.Falling;
                break;
            case TrampolinePhase.Falling:
                if (OracleObjectMath.UpdateSpeedZ(ref _roomWarpFallZFixed, ref _roomWarpFallSpeedZ, RoomWarpFallGravity))
                    BeginTrampolineRebound();
                break;
            case TrampolinePhase.Rebound:
                AdvanceTrampolineRebound();
                break;
        }
        QueueRedraw();
    }

    internal bool AdvanceTrampolineArrival(bool initializing)
    {
        if (initializing)
        {
            SetScriptedPosition(PrecisePosition + Vector2.Up * 4);
            BeginRoomWarpFall(0);
            _roomWarpFallSpeedZ = ReboundSpeedZ;
        }
        if (_trampolinePhase == TrampolinePhase.Rebound) return AdvanceTrampolineRebound();
        if (OracleObjectMath.UpdateSpeedZ(ref _roomWarpFallZFixed, ref _roomWarpFallSpeedZ, ArrivalGravity))
        {
            if (_world.GetTerrainAtPosition(_precisePosition).Tile == _linkItems.FallTrampolineTile)
                return BeginTrampolineRebound();
            EndRoomWarpFall();
            _inventory.RuntimeState.SetField("wLinkInAir", 0);
            return true;
        }
        AdvanceRoomWarpFallAnimation();
        NativeAdjacentWalls = _world.GetAdjacentWallsBitset(_precisePosition);
        int angle = AngleForVector(Input.GetVector("move_left", "move_right", "move_up", "move_down"));
        if (angle < 32) AdvanceInteractionVelocity(ObjectSpeed.Speed80, angle);
        QueueRedraw();
        return false;
    }

    private bool BeginTrampolineRebound()
    {
        ReadOnlySpan<Vector2I> offsets = [Vector2I.Down, Vector2I.Left, Vector2I.Up, Vector2I.Right];
        foreach (var direction in offsets)
        {
            if (_world.GetTerrainAtPosition(_precisePosition + (Vector2)direction * OracleRoomData.MetatileSize).Collision != 0) continue;
            Face(direction);
            _reboundAngle = AngleForVector(direction);
            _roomWarpFallZFixed = -0x100;
            _roomWarpFallSpeedZ = ReboundSpeedZ;
            _roomWarpFallCollapsed = false;
            _trampolinePhase = TrampolinePhase.Rebound;
            return false;
        }
        throw new InvalidOperationException($"bounceLinkOffTrampolineAfterFalling at {Position} has no open neighbor.");
    }

    private bool AdvanceTrampolineRebound()
    {
        AdvanceRoomWarpFallAnimation();
        NativeAdjacentWalls = _world.GetAdjacentWallsBitset(_precisePosition);
        if (!OracleObjectMath.UpdateSpeedZ(ref _roomWarpFallZFixed, ref _roomWarpFallSpeedZ, RoomWarpFallGravity))
        {
            AdvanceInteractionVelocity(ObjectSpeed.Speed80, _reboundAngle);
            return false;
        }
        EndRoomWarpFall();
        SetLocalRespawnPosition(_precisePosition);
        _inventory.RuntimeState.SetField("wLinkInAir", 0);
        return true;
    }
}
