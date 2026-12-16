namespace Oracles;

internal static class SeasonsRingReward
{
    // giveRingToLink uses a checked $60:$2d allocation. The child owns collection and text.
    internal static void Spawn(SeasonsGameplaySession session, int ring, string source)
    {
        if (!session.Entities.InteractionSlotAvailable) return;
        var item = session.Entities.Treasures.GetObject(TreasureId.Ring, 0);
        session.Entities.SpawnGroundTreasure(new(session.Rooms.ActiveGroup, session.RoomId, 0,
            (int)session.Link.Position.Y, (int)session.Link.Position.X, item.Name, source)
        {
            GrabMode = item.NativeFlags & 7,
            RoomFlagTiming = GroundTreasureRoomFlagTiming.Never,
            InventoryWrite = GroundTreasureInventoryWrite.UnappraisedRing,
            InventoryParameter = ring
        });
    }
}
