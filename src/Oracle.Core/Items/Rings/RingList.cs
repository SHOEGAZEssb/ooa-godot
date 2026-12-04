namespace Oracle.Core;

/// <summary>Shared ring collection screen and box assignment.</summary>
public sealed class RingList(RingCollection collection, RingBox box)
{
    private readonly RingGridCursor _cursor = new(4);
    public bool SelectingRing { get; private set; }
    public bool Closed { get; private set; }
    public int BoxIndex { get; private set; }
    public int Page => _cursor.Page;
    public int Cursor => _cursor.Index;
    public byte BoxLevel => box.Level;
    public byte? Worn => box.Active;
    public ReadOnlySpan<byte> Carried => box.Slots;
    public byte Highlighted => SelectingRing ? (byte)_cursor.AbsoluteIndex : box.Slots[BoxIndex];

    /// <summary>Resolve the original selection, box slot, or page navigation.</summary>
    public void Input(DPad direction, bool accept, bool cancel, bool nextPage)
    {
        if (Closed)
            return;
        if (SelectingRing)
        {
            if (accept)
            {
                var ring = Highlighted;
                box.Put(BoxIndex, collection.Contains(ring) ? ring : (byte)0xff);
                SelectingRing = false;
            }
            else if (cancel)
                SelectingRing = false;
            else if (nextPage)
                _cursor.NextPage();
            else
                _cursor.Move(direction);
        }
        else if (cancel)
        {
            box.RefreshActive();
            Closed = true;
        }
        else if (accept)
            SelectingRing = true;
        else if (direction == DPad.Right && BoxIndex + 1 < box.Capacity)
            BoxIndex++;
        else if (direction == DPad.Left && BoxIndex > 0)
            BoxIndex--;
    }

    public bool Owns(byte ring) => collection.Contains(ring);
}
