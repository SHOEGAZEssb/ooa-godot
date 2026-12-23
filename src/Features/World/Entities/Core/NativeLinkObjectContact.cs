namespace Oracles;

// bank0.objectCheckCollidedWithLink_notDeadAndNotGrabbing: the active Link
// object supplies its own high XY, height and collision radii.
internal static class NativeLinkObjectContact
{
    internal static bool TouchingNotDeadOrGrabbing(OracleRuntimeState memory, Player player, Rect2 bounds, int objectZ)
    {
        const int blockedGrabMask = 0xbe, heightRadius = 7;
        if (player.IsDying || memory.ReadField("wLinkDeathTrigger") != 0 ||
            (memory.ReadField("wLinkGrabState") & blockedGrabMask) != 0) return false;
        if (memory.ReadField("wLinkObjectIndex") != 0xd1)
            return RoomEntityManager.ObjectCollisionZOverlaps(player.ObjectZHigh, objectZ, heightRadius) &&
                Player.EnemyCollisionOverlaps(player.Position, bounds);
        var position = new Vector2(memory.ReadWramByte(0xd10d), memory.ReadWramByte(0xd10b));
        var radius = new Vector2(memory.ReadWramByte(0xd127), memory.ReadWramByte(0xd126));
        return RoomEntityManager.ObjectCollisionZOverlaps(memory.ReadWramByte(0xd10f), objectZ, heightRadius) &&
            RoomEntityManager.ObjectCollisionXYOverlaps(bounds, new(position - radius, radius * 2));
    }
}
