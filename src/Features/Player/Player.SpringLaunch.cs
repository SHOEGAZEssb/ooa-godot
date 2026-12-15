namespace Oracles;

public partial class Player
{
    internal const byte SpringLaunchState = 0x06;
    private const byte SpringRiseUpdates = 8, SpringAirFlags = 0x81;
    private const int SpringSpeedZ = -0x200, SpringGravity = 0x18;
    private const int SpringFallAnimation = 0x04, SpringJumpAnimation = 0x18;
    internal bool SpringLaunchActive { get; private set; }

    // link.s:linkState06. The final counter tick also probes the tile and
    // either advances through it or performs the first airborne update.
    private void AdvanceSpringLaunch()
    {
        var memory = _inventory.RuntimeState;
        if (NativeLinkSubstate == 0)
        {
            NativeLinkSubstate = 1;
            NativeLinkCounter = SpringRiseUpdates;
            _topDownMovementSpeedRaw = ObjectSpeed.Speed200;
            _topDownMovementAngle = ObjectAngle.Up;
            memory.SetWramByte(0xd009, ObjectAngle.Up);
            memory.SetField("wLinkInAir", SpringAirFlags);
            _topDownAirborne = true;
            _world.PlaySound(SoundId.SndJump);
        }
        if (NativeLinkSubstate == 1)
        {
            Rise();
            if (--NativeLinkCounter != 0) return;
            NativeLinkSubstate = 2;
            Face(Vector2I.Up);
            SetScriptedLinkAnimationMode(SpringFallAnimation);
        }
        var animations = LinkNativeAnimationDatabase.For(AssetRoot);
        if (NativeLinkSubstate == 2)
        {
            animations.Animate(memory);
            if ((memory.ReadField("wScrollMode") & 1) == 0) return;
            if (_world.IsSolidAtPosition(_precisePosition))
            {
                Rise();
                return;
            }
            _topDownAirSpeedZ = SpringSpeedZ;
            NativeLinkSubstate = 3;
            _topDownMovementSpeedRaw = ObjectSpeed.Speed40;
            SetScriptedLinkAnimationMode(SpringJumpAnimation);
        }
        animations.Animate(memory);
        NativeAdjacentWalls = _world.GetAdjacentWallsBitset(_precisePosition);
        AdvanceInteractionVelocity(_topDownMovementSpeedRaw, _topDownMovementAngle);
        if (!OracleObjectMath.UpdateSpeedZ(ref _topDownAirZFixed, ref _topDownAirSpeedZ, SpringGravity)) return;

        EndSpringLaunch();
        NativeLinkSubstate = 0;
        memory.SetWramByte(0xd035, 0);
        Visible = true;
        ResetLinkWalkAnimation();

        void Rise() => SetScriptedPosition(_world.ApplyNativeUnblockedMovement(
            _precisePosition, _topDownMovementSpeedRaw, _topDownMovementAngle));
    }

    private void EndSpringLaunch()
    {
        SpringLaunchActive = false;
        _topDownAirborne = false;
        var memory = _inventory.RuntimeState;
        if (memory.ReadField("wLinkForceState") == SpringLaunchState) memory.SetField("wLinkForceState", 0);
        memory.SetField("wLinkInAir", 0);
        _world.SetNativeWarpsDisabled(false);
    }
}
