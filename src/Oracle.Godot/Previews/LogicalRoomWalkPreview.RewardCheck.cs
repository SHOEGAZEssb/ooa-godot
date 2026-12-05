using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private StairRewardRouteCheck? _rewardRouteCheck;

    internal void SeedStairRewardFixture() => _walk.SeedRoomFlags(0x10);

    internal void EnableRewardRouteCheck(MakuPushCapture proof, bool showcase)
        => _rewardRouteCheck = new(proof, showcase);

    private void ApplyRewardRouteInput(ref DPad buttons, ref ItemButtons items)
        => _rewardRouteCheck?.ApplyInput(_walk, ref buttons, ref items);

    private void ObserveRewardRoute()
    {
        if (_rewardRouteCheck is not { } check)
            return;
        switch (check.Observe(_walk))
        {
            case StairRewardRouteCheck.Outcome.Arrived:
                GD.Print($"LOGICAL_ROOM_STAIR_PREFIX_OK {_walk.Room.Address} frames={check.PushSteps}");
                break;
            case StairRewardRouteCheck.Outcome.ShowingReward:
                GD.Print($"LOGICAL_ROOM_STAIR_REWARD_ON_SCREEN {_walk.Room.Address} wallet={_walk.Rupees}");
                SetPhysicsProcess(false);
                break;
            case StairRewardRouteCheck.Outcome.Complete:
                GD.Print($"LOGICAL_ROOM_STAIR_REWARD_OK {_walk.Room.Address} wallet={_walk.Rupees}");
                SetPhysicsProcess(false);
                GetTree().Quit();
                break;
            case StairRewardRouteCheck.Outcome.Failed:
                GD.PushError(check.Error!);
                SetPhysicsProcess(false);
                GetTree().Quit(1);
                break;
        }
    }
}
