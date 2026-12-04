namespace Oracle.Core;

/// <summary>Two rows of eight native ring slots, with horizontal page wrap.</summary>
internal sealed class RingGridCursor(int pages)
{
    internal const int PageSize = 16;
    internal int Pages { get; } = pages;
    internal int Page { get; private set; }
    internal int Index { get; private set; }
    internal int AbsoluteIndex => Page * PageSize + Index;

    internal void Move(DPad direction)
    {
        var offset = direction switch { DPad.Right => 1, DPad.Left => -1, DPad.Up => -8, DPad.Down => 8, _ => 0 };
        var next = Index + offset;
        Index = next & (PageSize - 1);
        if ((offset is 1 or -1) && (next < 0 || next >= PageSize))
            Page = (Page + offset + Pages) % Pages;
    }

    internal void NextPage() => (Page, Index) = ((Page + 1) % Pages, 0);
}
