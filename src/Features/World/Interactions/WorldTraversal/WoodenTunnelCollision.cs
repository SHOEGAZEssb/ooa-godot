namespace Oracles;

// object_code/common/interactions/woodenTunnel.s, interactionCode98@state1.
internal static class WoodenTunnelCollision
{
    internal static byte ForLink(int subId, Player link, RoomEntityManager entities)
    {
        var memory = entities.RuntimeState;
        // Reserved ITEM C outlives the grab while the thrown tile or entity is in flight.
        return Resolve(subId, link.GrabStateActive || memory.ReadField("wLinkGrabState") != 0,
            memory.ReadField("wLinkObjectIndex"),
            entities.Bracelet?.LiftedObject != null || entities.ReservedBraceletChildActive);
    }

    internal static byte Resolve(int subId, bool grabbing, int linkObjectIndex, bool reservedItemCEnabled)
    {
        const int companionBit = 1, horizontalStart = 2;
        const byte solid = 0x0f, verticalBridge = 0x11, horizontalBridge = 0x19;
        if (grabbing || (linkObjectIndex & companionBit) != 0 || reservedItemCEnabled) return solid;
        return subId < horizontalStart ? verticalBridge : horizontalBridge;
    }
}
