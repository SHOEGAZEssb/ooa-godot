namespace Oracles;

/// <summary>Native rider byte consumed by Link before the next object pass.</summary>
internal sealed class MovingPlatformRidingState(OracleRuntimeState memory, Func<IRoomEntity, byte> pageOf)
{
    internal bool HasRiderOrInstrument => memory.ReadField("wLinkRidingObject") != 0;

    internal void BeginUpdate(int instrument) =>
        memory.SetField("wLinkRidingObject", checked((byte)instrument));

    // The ROM stores D (the high WRAM byte), not a typed object identity.
    // Enemy, interaction and part occupants of the same page can alias.
    internal bool IsOwner(IRoomEntity platform)
    {
        byte page = pageOf(platform);
        return page != 0 && memory.ReadField("wLinkRidingObject") == page;
    }

    // sidescrollPlatform_checkLinkOnPlatform changes its local var34 on
    // dismount but deliberately leaves the shared rider byte alone.
    internal void PublishSideScroll(IRoomEntity platform, bool riding)
    {
        if (riding) memory.SetField("wLinkRidingObject", pageOf(platform));
    }

    // thwomp_updateLinkRidingSelf explicitly clears its own page on failure.
    internal void PublishThwomp(IRoomEntity platform, bool riding)
    {
        if (riding) PublishSideScroll(platform, true);
        else if (IsOwner(platform)) memory.SetField("wLinkRidingObject", 0);
    }

    internal void CheckContact(MovingPlatformRoomEntity platform, bool touching)
    {
        if (IsOwner(platform))
        {
            if (!touching) memory.SetField("wLinkRidingObject", 0);
        }
        else if (!HasRiderOrInstrument && touching)
            PublishSideScroll(platform, true);
    }
}
