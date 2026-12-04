namespace Oracle.Core;

/// <summary>Ordinary overworld cursor and visited-room visibility, with each game's native grid size.</summary>
public sealed class OverworldMapView(Game game, byte current, Func<LayoutAddress, byte> roomFlags)
{
    public int Width { get; } = game == Game.Ages ? 14 : 16;
    public byte Current { get; } = current;
    public byte Cursor { get; private set; } = current;

    public bool IsVisible(byte index)
    {
        if ((index >> 4) >= Width || (index & 15) >= Width)
            return false;
        // the original Seasons sword-upgrade icon reads the Subrosian room's visit bit
        var source = game == Game.Seasons && index == 0xc9 ? new LayoutAddress(1, 0x0b) : new(0, index);
        return (roomFlags(source) & DungeonMapRules.VisitedFlag) != 0;
    }

    public bool Move(DPad direction)
    {
        var (dx, dy) = direction switch
        {
            DPad.Up => (0, -1), DPad.Down => (0, 1), DPad.Left => (-1, 0), DPad.Right => (1, 0), _ => (0, 0),
        };
        if (dx == 0 && dy == 0)
            return false;
        var x = ((Cursor & 15) + dx + Width) % Width;
        var y = ((Cursor >> 4) + dy + Width) % Width;
        Cursor = (byte)((y << 4) | x);
        return true;
    }
}
