using Godot;
using Oracle.Core;

namespace Oracle.Desktop;

public partial class LogicalRoomWalkPreview
{
    private MakuPushCapture? _rewardRouteProof;
    private int _rewardRouteProofStep;
    private int _rewardRouteVisitStep = -1;
    private bool _showRewardRoute;
    private RoomRewardSession? _checkedSideReward;

    internal void SeedStairRewardFixture() => _walk.SeedRoomFlags(0x10);

    internal void EnableRewardRouteCheck(MakuPushCapture proof, bool showcase)
        => (_rewardRouteProof, _showRewardRoute) = (proof, showcase);

    private bool TickRewardRoutePrefix()
    {
        if (_rewardRouteProof is not { } proof)
            return false;
        if (_rewardRouteVisitStep >= 0)
        {
            var buttons = StairRewardRouteInput.Frames[_rewardRouteVisitStep++];
            var confirm = _walk.SideViewReward?.Text.AwaitsInput == true;
            _walk.Tick(buttons, confirm ? ItemButtons.A : ItemButtons.None);
            if (_rewardRouteVisitStep == 245 && (_walk.SideViewReward?.Text.IsOpen != true ||
                _walk.RoomFlags != 0x20 || _walk.Position != new WalkingPosition(0x7c00, 0x4900)))
            {
                FailRewardRoute("The side reward did not start native dialogue.");
                return true;
            }

            _checkedSideReward ??= _walk.SideViewReward;
            if (_showRewardRoute && _walk.SideViewReward?.Text.AwaitsInput == true &&
                _admit(_walk.Room.Address) is { } room)
            {
                _camera = RoomCamera.CenterAt(_walk.Position, room.Background.GetWidth(), room.Background.GetHeight());
                _pose.SetFacing(_walk.Facing);
                QueueRedraw();
                SetPhysicsProcess(false);
                GD.Print($"LOGICAL_ROOM_STAIR_REWARD_ON_SCREEN {_walk.Room.Address} wallet={_walk.Rupees}");
                return true;
            }
            if (_rewardRouteVisitStep == StairRewardRouteInput.Frames.Length)
            {
                if (_walk.Room.Address != new LayoutAddress(4, 9) ||
                    _walk.Position != new WalkingPosition(0xa800, 0x1800) || _walk.Rupees != 30 ||
                    !_walk.ChangedTiles.Values.Contains((byte)0x45) || _checkedSideReward?.TextTicks != 224)
                    FailRewardRoute("The reward route did not return to its open stairs with 30 Rupees and the original dialogue timing.");
                else
                {
                    GD.Print($"LOGICAL_ROOM_STAIR_REWARD_OK {_walk.Room.Address} wallet={_walk.Rupees}");
                    SetPhysicsProcess(false);
                    GetTree().Quit();
                }
            }
            return true;
        }

        var samples = proof.Traces[0];
        if (_rewardRouteProofStep < samples.Length)
        {
            var sample = samples[_rewardRouteProofStep++];
            _walk.Tick(sample.Keys);
            if (_walk.Position != sample.Link || _walk.MovingBlock?.Position != sample.Block ||
                _walk.RoomFlags != sample.RoomFlags ||
                _walk.EnteringSideView != sample.DescentRequested)
            {
                GD.PushError($"Shared stair update {_rewardRouteProofStep}: Link {_walk.Position}/{sample.Link}, " +
                    $"block {_walk.MovingBlock?.Position}/{sample.Block}, flags {_walk.RoomFlags:x2}/{sample.RoomFlags:x2}, " +
                    $"stair {_walk.EnteringSideView}/{sample.DescentRequested}, actors {_walk.RoomEnemyCount}.");
                SetPhysicsProcess(false);
                GetTree().Quit(1);
            }
            return true;
        }

        _walk.Tick(DPad.None);
        if (_walk.EnteringSideView)
            return true;
        var address = _walk.Room.Address;
        if (((address.Group << 8) | address.Index) != proof.ArrivalRoom ||
            _walk.Position != proof.ArrivalPosition || _walk.Facing != proof.ArrivalFacing)
        {
            GD.PushError($"Shared stairs landed at {address} {_walk.Position} facing {_walk.Facing}.");
            GetTree().Quit(1);
        }
        else
        {
            GD.Print($"LOGICAL_ROOM_STAIR_PREFIX_OK {address} frames={_rewardRouteProofStep}");
            _rewardRouteVisitStep = 0;
            return true;
        }
        SetPhysicsProcess(false);
        return true;
    }

    private void FailRewardRoute(string message)
    {
        GD.PushError($"Shared reward update {_rewardRouteVisitStep}: {message} " +
            $"Room {_walk.Room.Address}, position {_walk.Position}, flags {_walk.RoomFlags:x2}, wallet {_walk.Rupees}, text ticks {_checkedSideReward?.TextTicks}.");
        SetPhysicsProcess(false);
        GetTree().Quit(1);
    }
}
