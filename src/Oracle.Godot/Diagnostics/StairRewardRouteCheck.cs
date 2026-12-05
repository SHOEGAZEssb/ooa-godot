using Oracle.Core;

namespace Oracle.Desktop;

/// <summary>Feeds and observes a native stair reward replay without ticking the room itself.</summary>
internal sealed class StairRewardRouteCheck(MakuPushCapture proof, bool showcase)
{
    internal enum Outcome { Running, Arrived, ShowingReward, Complete, Failed }

    private enum Phase { Push, Descend, Visit }

    private Phase _phase;
    private MakuPushSample _sample;
    private int _pushStep;
    private int _visitStep;
    private RoomRewardSession? _reward;

    internal int PushSteps => _pushStep;
    internal string? Error { get; private set; }

    internal void ApplyInput(LogicalRoomWalk walk, ref DPad buttons, ref ItemButtons items)
    {
        buttons = DPad.None;
        items = ItemButtons.None;
        switch (_phase)
        {
            case Phase.Push:
                _sample = proof.Traces[0][_pushStep++];
                buttons = _sample.Keys;
                break;
            case Phase.Visit:
                buttons = StairRewardRouteInput.Frames[_visitStep++];
                if (walk.SideViewReward?.Text.AwaitsInput == true)
                    items = ItemButtons.A;
                break;
        }
    }

    internal Outcome Observe(LogicalRoomWalk walk)
    {
        switch (_phase)
        {
            case Phase.Push:
                if (walk.Position != _sample.Link || walk.MovingBlock?.Position != _sample.Block ||
                    walk.RoomFlags != _sample.RoomFlags || walk.EnteringSideView != _sample.DescentRequested)
                    return Fail(walk, $"Stair prefix update {_pushStep} differs from the native sample.");
                if (_pushStep == proof.Traces[0].Length)
                    _phase = Phase.Descend;
                return Outcome.Running;
            case Phase.Descend:
                if (walk.EnteringSideView)
                    return Outcome.Running;
                if ((walk.Room.Address.Group << 8 | walk.Room.Address.Index) != proof.ArrivalRoom ||
                    walk.Position != proof.ArrivalPosition || walk.Facing != proof.ArrivalFacing)
                    return Fail(walk, $"Stairs did not reach the native landing {proof.ArrivalPosition} / facing {proof.ArrivalFacing}.");
                _phase = Phase.Visit;
                return Outcome.Arrived;
            case Phase.Visit:
                _reward ??= walk.SideViewReward;
                if (_visitStep == 245 && (walk.SideViewReward?.Text.IsOpen != true ||
                    walk.RoomFlags != 0x20 || walk.Position != new WalkingPosition(0x7c00, 0x4900)))
                    return Fail(walk, "The side reward did not start native dialogue.");
                if (showcase && walk.SideViewReward?.Text.AwaitsInput == true)
                    return Outcome.ShowingReward;
                if (_visitStep < StairRewardRouteInput.Frames.Length)
                    return Outcome.Running;
                return walk.Room.Address == new LayoutAddress(4, 9) &&
                       walk.Position == new WalkingPosition(0xa800, 0x1800) && walk.Rupees == 30 &&
                       walk.ChangedTiles.Values.Contains((byte)0x45) && _reward?.TextTicks == 224
                    ? Outcome.Complete
                    : Fail(walk, "The reward route did not return to open stairs with 30 Rupees and the original dialogue timing.");
            default:
                throw new InvalidOperationException("Unknown stair reward check phase.");
        }
    }

    private Outcome Fail(LogicalRoomWalk walk, string message)
    {
        Error = $"{message} Room {walk.Room.Address}, position {walk.Position}, flags {walk.RoomFlags:x2}, wallet {walk.Rupees}, text ticks {_reward?.TextTicks}.";
        return Outcome.Failed;
    }
}
