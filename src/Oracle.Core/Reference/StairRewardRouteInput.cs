namespace Oracle.Core;

/// <summary>Input fixture used to exercise the connected native stair reward.</summary>
public static class StairRewardRouteInput
{
    private static readonly DPad[] Input = new (DPad Button, int Frames)[]
    {
        (DPad.Down, 113), (DPad.Right, 64), (DPad.Up, 48), (DPad.Right, 20),
        (DPad.None, 224),
        (DPad.Left, 20), (DPad.Down, 48), (DPad.Left, 64), (DPad.Up, 116), (DPad.None, 18),
    }.SelectMany(row => Enumerable.Repeat(row.Button, row.Frames)).ToArray();

    public static ReadOnlySpan<DPad> Frames => Input;
}
