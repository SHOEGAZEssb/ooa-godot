namespace Oracles;

public partial class Player
{
    // link.s:linkState09, warpTransition6 and bounceLinkOffTrampolineAfterFalling.
    private enum TrampolinePhase { None, Requested, Initialize, Launch, Ceiling, Stunned, Falling, Arrival, Rebound }
    private TrampolinePhase _trampolinePhase;
    private const int LaunchSpeedZ = -0x400, LaunchGravity = 0x0c, ReboundSpeedZ = -0x300,
        ArrivalGravity = 0x18, CeilingSpeedZ = -0x100, CeilingShakeFrames = 8;
    private int _reboundAngle;
    internal bool TrampolineActive => _trampolinePhase != TrampolinePhase.None;

    internal void LaunchFromTrampoline(Vector2 center, byte mode)
    {
        // scriptHelp.trampoline_bounce queues state $09 and copies only the
        // coordinate high bytes. The next normal Link visit accepts the force
        // state; state09 substate0 then initializes on the following visit.
        CopyNativeObjectPositionHighBytes(center);
        _inventory.RuntimeState.SetField("wcc50", mode);
        _inventory.RuntimeState.SetField("wLinkForceState", 9);
        _trampolinePhase = TrampolinePhase.Requested;
    }

    internal void AdvanceTrampoline(int screenY, Action warp, Action<int> shake)
    {
        var memory = _inventory.RuntimeState;
        var animations = LinkNativeAnimationDatabase.For(AssetRoot);
        if (_trampolinePhase == TrampolinePhase.Requested)
        {
            if (_world.RoomPaletteThreadActive || (memory.ReadField("wScrollMode") & 0x0e) != 0) return;
            memory.SetField("wLinkForceState", 0);
            NativeLinkSubstate = 0;
            _trampolinePhase = TrampolinePhase.Initialize;
            return;
        }
        if (_world.NativeTextActive) return;
        switch (_trampolinePhase)
        {
            case TrampolinePhase.Initialize:
                int z = ObjectZFixed;
                var facing = FacingVector;
                ClearNativeItemParents();
                ClearTopDownAirState(resetAnimation: false);
                BeginRoomWarpFall(0);
                Face(facing);
                _roomWarpFallZFixed = z;
                _roomWarpFallSpeedZ = LaunchSpeedZ;
                NativeLinkCounter = 10;
                NativeLinkSubstate = (byte)((memory.ReadField("wcc50") & 1) != 0 ? 2 : 1);
                _trampolinePhase = NativeLinkSubstate == 2 ? TrampolinePhase.Ceiling : TrampolinePhase.Launch;
                memory.SetField("wScrollMode", 0);
                memory.SetField("wUsingShield", 0);
                memory.SetField("wLinkInAir", 0x81);
                break;
            case TrampolinePhase.Launch:
            case TrampolinePhase.Ceiling:
                bool wrapped = OracleObjectMath.UpdateSpeedZ(ref _roomWarpFallZFixed, ref _roomWarpFallSpeedZ, LaunchGravity);
                animations.Animate(memory);
                if (NativeLinkCounter != 0 && --NativeLinkCounter == 0)
                    animations.Set(memory, 0x04);
                if (!wrapped && RoomWarpFallZ > RoomWarpFallInitialZ(screenY)) break;
                if (_trampolinePhase == TrampolinePhase.Launch)
                {
                    // linkState09 leaves Link above the screen throughout fade-out.
                    // WarpTo clears the source height when the destination loads.
                    warp();
                    return;
                }
                _trampolinePhase = TrampolinePhase.Stunned;
                NativeLinkSubstate = 3;
                memory.SetField("wScrollMode", 1);
                animations.Set(memory, 0x02);
                _roomWarpFallCollapsed = true;
                NativeLinkCounter = RoomWarpFallCollapsedFrames;
                shake(CeilingShakeFrames);
                break;
            case TrampolinePhase.Stunned:
                if (--NativeLinkCounter != 0) break;
                // the collapsed pose lasts through the descent. Substate 6
                // selects the fall animation again on contact with the trampoline.
                _roomWarpFallSpeedZ = CeilingSpeedZ;
                _trampolinePhase = TrampolinePhase.Falling;
                NativeLinkSubstate = 4;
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

    internal bool ResumeTrampolineFromArrival()
    {
        var memory = _inventory.RuntimeState;
        int mode = memory.ReadField("wcc50");
        if ((mode & 0x80) == 0) return false;
        // warpTransition6_00 selects state $09 directly, not the
        // ordinary landing/fall handler. Its next visit initializes.
        memory.SetField("wcc50", (byte)((mode >> 1) & 0x0f));
        NativeLinkSubstate = 0;
        _trampolinePhase = TrampolinePhase.Initialize;
        return true;
    }

    internal bool AdvanceTrampolineArrival(bool initializing)
    {
        var memory = _inventory.RuntimeState;
        var animations = LinkNativeAnimationDatabase.For(AssetRoot);
        if (initializing)
        {
            // warpTransition6_00 subtracts four from yh, selects FALL, then
            // falls through to the same steerable motion on its first visit.
            var facing = FacingVector;
            SetScriptedPosition(PrecisePosition + Vector2.Up * 4);
            BeginRoomWarpFall(0, nativeWarpArrival: true, initialSpeedZ: ReboundSpeedZ);
            Face(facing);
            _trampolinePhase = TrampolinePhase.Arrival;
            NativeLinkSubstate = 1;
            NativeLinkCounter = 120;
            animations.Set(memory, 0x04);
        }
        if (_trampolinePhase == TrampolinePhase.Rebound) return AdvanceTrampolineRebound();
        if (OracleObjectMath.UpdateSpeedZ(ref _roomWarpFallZFixed, ref _roomWarpFallSpeedZ, ArrivalGravity))
        {
            if (_world.GetTerrainAtPosition(_precisePosition).Tile == _linkItems.FallTrampolineTile)
                return BeginTrampolineRebound();
            EndRoomWarpFall();
            memory.SetField("wLinkInAir", 0);
            NativeLinkSubstate = 0;
            ResetLinkWalkAnimation();
            return true;
        }
        animations.Animate(memory);
        NativeAdjacentWalls = _world.GetAdjacentWallsBitset(_precisePosition);
        var input = Input.GetVector("move_left", "move_right", "move_up", "move_down");
        int angle = memory.ReadField("wLinkAngle");
        if (angle < 32)
        {
            UpdateFacing(input);
            AdvanceInteractionVelocity(ObjectSpeed.Speed80, angle);
        }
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
            NativeLinkSubstate = 6;
            LinkNativeAnimationDatabase.For(AssetRoot).Set(_inventory.RuntimeState, 0x04);
            return false;
        }
        throw new InvalidOperationException($"bounceLinkOffTrampolineAfterFalling at {Position} has no open neighbor.");
    }

    private bool AdvanceTrampolineRebound()
    {
        LinkNativeAnimationDatabase.For(AssetRoot).Animate(_inventory.RuntimeState);
        NativeAdjacentWalls = _world.GetAdjacentWallsBitset(_precisePosition);
        if (!OracleObjectMath.UpdateSpeedZ(ref _roomWarpFallZFixed, ref _roomWarpFallSpeedZ, RoomWarpFallGravity))
        {
            AdvanceInteractionVelocity(ObjectSpeed.Speed80, _reboundAngle);
            return false;
        }
        EndRoomWarpFall();
        NativeLinkSubstate = 0;
        ResetLinkWalkAnimation();
        SetLocalRespawnPosition(_precisePosition);
        _inventory.RuntimeState.SetField("wLinkInAir", 0);
        return true;
    }
}
