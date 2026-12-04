namespace Oracle.Core;

/// <summary>The native standing shovel animation and its one delayed dig request.</summary>
internal sealed class ShovelAction
{
    internal const int Frames = 23;
    private const int DigFrame = 4;
    internal int? Frame { get; private set; }

    internal bool Advance(bool pressed, bool canStart, bool interrupted)
    {
        if (interrupted)
            Frame = null;
        if (Frame is int frame)
        {
            Frame = frame + 1 < Frames ? frame + 1 : null;
            return Frame == DigFrame;
        }
        if (pressed && canStart)
            Frame = 0;
        return false;
    }

    internal void Reset() => Frame = null;
}
