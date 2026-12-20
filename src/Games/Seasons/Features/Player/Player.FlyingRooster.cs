namespace Oracles;

public partial class Player
{
    // bombsBraceletParent.s state 2 publishes the current lift row (four directions).
    internal const byte RoosterFullyLifted = 8;
    internal byte RoosterLiftRow => _braceletActionPose switch
    {
        BraceletActionPose.PullStrain => 0,
        BraceletActionPose.Pull => 4,
        _ => RoosterFullyLifted
    };

    internal void ReleaseFlyingRooster()
    {
        _topDownMovementAngle = 0xff;
        EndCarriedObjectPose();
        _inventory.RuntimeState.SetField("wLinkGrabState", 0);
        _inventory.RuntimeState.SetField("wLinkGrabState2", 0);
    }
}
