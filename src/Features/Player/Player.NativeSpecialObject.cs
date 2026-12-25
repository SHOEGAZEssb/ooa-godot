namespace Oracles;

public partial class Player
{
    private const byte CutsceneLinkId = SpecialObjectId.LinkCutscene, OverrideBit = 0x80;
    private const int LinkIdAddress = 0xd001, LinkSubIdAddress = 0xd002, LinkStateAddress = 0xd004;

    // setLinkIDOverride clears the requested object's state immediately; the
    // special-object dispatcher consumes the ID on its following visit.
    internal void RequestNativeLinkId(int id)
    {
        var memory = _inventory.RuntimeState;
        memory.SetField("wLinkIDOverride", (byte)(OverrideBit | id));
        for (int offset = 2; offset <= 5; offset++) memory.SetWramByte(0xd000 + offset, 0);
    }
}
