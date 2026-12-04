namespace Oracle.Core;

/// <summary>Advance a room reward and its textbox in the same fixed tick order.</summary>
public sealed class RoomRewardSession(SideRoomRewardWalk walk, NativeTextbox text)
{
    public SideRoomRewardWalk Walk { get; } = walk;
    public NativeTextbox Text { get; } = text;
    public int TextTicks { get; private set; }

    public void Tick(DPad input, bool confirm, bool directionPressed, int tick)
        => Tick(input, confirm, directionPressed, tick, null);

    internal void Tick(DPad input, bool confirm, bool directionPressed, int tick, LinkVitality? vitality)
    {
        var wasOpen = Text.IsOpen;
        Walk.Tick(input, vitality);
        if (!wasOpen && Walk.Reward.TextRequested)
        {
            TextTicks = 0;
            Text.Open();
        }
        else if (wasOpen)
        {
            TextTicks++;
            Text.Tick(confirm, directionPressed, tick);
            if (!Text.IsOpen)
                Walk.Reward.CloseText();
        }
    }
}
